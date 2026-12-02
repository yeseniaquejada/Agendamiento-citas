# Cómo evitamos citas dobles

> Resumen: `booking.usp_CreateAppointment` revisa el cruce de horarios y crea la cita **dentro de la misma transacción**, con bloqueos `UPDLOCK, HOLDLOCK` sobre el índice `IX_Appointment_BusinessId_ProfessionalId_StartsAt`. Una prueba de integración lanza 20 reservas simultáneas al mismo horario y verifica que solo se cree 1.

## El problema

Dos clientes ven libre a *Carlos* el martes a las 10:00 y oprimen “Reservar” al mismo tiempo. Si la aplicación hace “1) consulto si hay cruce, 2) si no hay, inserto”, las dos peticiones pueden pasar el paso 1 antes de que alguna llegue al paso 2. Resultado: dos citas a la misma hora.

Revisarlo en C# no basta: hay varias peticiones (y en Azure, varias instancias) en paralelo. SQL Server no tiene restricciones de exclusión de rangos (PostgreSQL sí, con `EXCLUDE USING gist`), y un índice único tampoco sirve, porque dos citas se pueden cruzar sin empezar a la misma hora (10:00–10:45 y 10:30–11:00).

## La solución

Fragmento real del procedimiento (`src/Agendamiento.Infrastructure/Persistence/Sql/SqlScripts.cs`):

```sql
SET XACT_ABORT ON;
BEGIN TRANSACTION;

  -- validaciones: negocio activo, profesional activo, servicio activo y ofrecido por el profesional

  IF EXISTS (
      SELECT 1
      FROM booking.Appointment AS a WITH (UPDLOCK, HOLDLOCK, INDEX (IX_Appointment_BusinessId_ProfessionalId_StartsAt))
      WHERE a.BusinessId     = @BusinessId
        AND a.ProfessionalId = @ProfessionalId
        AND a.StartsAt      >= DATEADD(MINUTE, -720, @StartsAt)   -- acota el rango bloqueado
        AND a.StartsAt       < @BlockedUntil                      -- cruce de intervalos:
        AND a.BlockedUntil   > @StartsAt                          -- A.inicio < B.fin y A.fin > B.inicio
        AND a.Status IN (0, 1))                                   -- solo citas activas
      THROW 50001, N'El horario ya no está disponible.', 1;

  -- buscar o crear el cliente por celular (también con UPDLOCK, HOLDLOCK)
  INSERT booking.Appointment (...) VALUES (...);
  INSERT audit.AppointmentAudit (...) VALUES (...);   -- acción "Creada", con JSON

COMMIT TRANSACTION;
```

`EndsAt` y `BlockedUntil` los calcula el SP con la duración del servicio y el margen del negocio. El precio también lo lee el SP. Nada de eso se recibe del cliente.

## Por qué funciona

1. **`HOLDLOCK`** es nivel `SERIALIZABLE` solo para esa lectura. SQL Server bloquea **el rango de llaves del índice que recorrió**, incluyendo los huecos donde todavía no hay filas (*key-range locks*), hasta el `COMMIT`. Nadie puede insertar una cita “fantasma” en ese rango mientras la transacción vive.
2. **`UPDLOCK`** hace que esos bloqueos sean de tipo *Update* (U). Dos bloqueos compartidos (S) son compatibles; dos U no.
   - Sin `UPDLOCK`, las dos transacciones leen el rango a la vez, las dos ven “libre” y las dos intentan insertar. Cada inserción choca con el bloqueo de la otra y SQL Server mata a una con un **deadlock (1205)**. No hay cita doble, pero sí un error aleatorio.
   - Con `UPDLOCK`, la segunda transacción **espera** en el `SELECT` hasta que la primera hace `COMMIT`. Al continuar ya ve la cita nueva y responde 50001. La aplicación lo traduce a `BookingErrors.SlotTaken` (“Ese horario acaba de ser tomado”).
3. **Sin `HOLDLOCK`** (en `READ COMMITTED`, el nivel por defecto) los bloqueos de lectura se sueltan al terminar el `SELECT` y no protegen los huecos: se crea la cita doble.
4. **El índice `(BusinessId, ProfessionalId, StartsAt) INCLUDE (BlockedUntil, Status)` es indispensable.** Los bloqueos se toman sobre el índice que se recorre. Con él, solo se bloquea la franja de *ese* profesional cerca de *esa* hora; las reservas de otros profesionales no esperan. La pista `INDEX(...)` garantiza que el optimizador no elija un recorrido de la tabla completa (que bloquearía todo) cuando la tabla es pequeña.
5. **El límite inferior `StartsAt >= @StartsAt − 720 min`** es seguro porque la restricción `CK_Appointment_MaxBlockedMinutes` impide que una cita bloquee más de 12 horas. Sin ese límite, el rango bloqueado iría desde la primera cita histórica del profesional.
6. **Reprogramar** (`booking.usp_RescheduleAppointment`) usa la misma estrategia, excluye la propia cita del chequeo y primero bloquea la fila de la cita (`UPDLOCK, ROWLOCK`) para que dos reprogramaciones de la misma cita vayan una tras otra.
7. **“Cualquier profesional”** (fase 2): la aplicación elige un candidato y llama al SP; si responde 50001, prueba con el siguiente. Cada llamada bloquea un solo profesional, así que no hay deadlocks cruzados.

### Cambio frente a la propuesta v1

La propuesta indexaba `(ProfessionalId, StartsAt)`. El índice final empieza por `BusinessId`: el SP siempre conoce el negocio, el filtro multi-negocio de EF lo agrega a toda consulta, y así el mismo índice sirve también a la llave foránea compuesta `(BusinessId, ProfessionalId)` (un índice menos en la tabla más escrita).

## La prueba automática

`tests/Agendamiento.IntegrationTests/ConcurrencyTests.cs`, contra SQL Server real:

| Prueba | Qué demuestra |
|---|---|
| 20 reservas simultáneas al mismo slot | Exactamente 1 éxito, 19 `SlotTaken`, 1 fila activa. Sin deadlocks. |
| 20 reservas simultáneas a las 10:00, 10:01 … 10:19 | Todas se cruzan pero ninguna empieza igual: un índice único no las detectaría; el bloqueo por rango sí. Queda 1. |
| Reservas simultáneas a 4 profesionales distintos | No se bloquean entre sí: se crean las 4. |

Cada reserva corre en su propia conexión ya abierta y todas arrancan al mismo tiempo con una compuerta (`TaskCompletionSource`). Un deadlock aparecería como excepción y haría fallar la prueba.

## Probarlo a mano (SSMS o Azure Data Studio)

Abre **dos ventanas de consulta** sobre la base `Agendamiento` (con el seed cargado).

**Ventana 1**: deja una transacción abierta con la cita creada.

```sql
DECLARE @BusinessId int     = (SELECT Id FROM tenancy.Business WHERE Slug = 'barberia-el-poblado');
DECLARE @ProfessionalId int = (SELECT TOP (1) Id FROM catalog.Professional WHERE BusinessId = @BusinessId ORDER BY Id);
DECLARE @ServiceId int      = (SELECT TOP (1) ServiceId FROM catalog.ProfessionalService
                               WHERE BusinessId = @BusinessId AND ProfessionalId = @ProfessionalId ORDER BY ServiceId);
DECLARE @StartsAt datetimeoffset(0) = TODATETIMEOFFSET(DATEADD(MINUTE, 600, CONVERT(datetime2(0), DATEADD(DAY, 60, CONVERT(date, SYSDATETIME())))), '-05:00');  -- 10:00 dentro de 60 días
DECLARE @Id bigint;

BEGIN TRANSACTION;   -- abrimos una transacción externa para "congelar" el momento
EXEC booking.usp_CreateAppointment
     @BusinessId = @BusinessId, @ProfessionalId = @ProfessionalId, @ServiceId = @ServiceId, @StartsAt = @StartsAt,
     @CustomerFullName = N'Cliente A', @CustomerPhoneE164 = '+573001230001',
     @Source = 1, @TokenHash = 0x0101010101010101010101010101010101010101010101010101010101010101,
     @ActorType = 2, @AppointmentId = @Id OUTPUT;
SELECT @Id AS CitaCreada;
-- No hagas COMMIT todavía.
```

**Ventana 2**: intenta la misma hora. La consulta **queda esperando** (está bloqueada por la ventana 1).

```sql
DECLARE @BusinessId int     = (SELECT Id FROM tenancy.Business WHERE Slug = 'barberia-el-poblado');
DECLARE @ProfessionalId int = (SELECT TOP (1) Id FROM catalog.Professional WHERE BusinessId = @BusinessId ORDER BY Id);
DECLARE @ServiceId int      = (SELECT TOP (1) ServiceId FROM catalog.ProfessionalService
                               WHERE BusinessId = @BusinessId AND ProfessionalId = @ProfessionalId ORDER BY ServiceId);
DECLARE @StartsAt datetimeoffset(0) = TODATETIMEOFFSET(DATEADD(MINUTE, 615, CONVERT(datetime2(0), DATEADD(DAY, 60, CONVERT(date, SYSDATETIME())))), '-05:00');  -- 10:15, se cruza
DECLARE @Id bigint;

EXEC booking.usp_CreateAppointment
     @BusinessId = @BusinessId, @ProfessionalId = @ProfessionalId, @ServiceId = @ServiceId, @StartsAt = @StartsAt,
     @CustomerFullName = N'Cliente B', @CustomerPhoneE164 = '+573001230002',
     @Source = 1, @TokenHash = 0x0202020202020202020202020202020202020202020202020202020202020202,
     @ActorType = 2, @AppointmentId = @Id OUTPUT;
```

Vuelve a la **ventana 1** y ejecuta `COMMIT;`. La ventana 2 se libera de inmediato con:

```
Msg 50001, Level 16, State 1, Procedure booking.usp_CreateAppointment
El horario ya no está disponible.
```

Para ver los bloqueos mientras la ventana 2 espera, ejecuta en una tercera ventana:

```sql
SELECT request_session_id, resource_type, request_mode, request_status, resource_description
FROM sys.dm_tran_locks
WHERE resource_database_id = DB_ID() AND resource_type = 'KEY';
```

Verás bloqueos `RangeS-U` concedidos (`GRANT`) a la ventana 1 y uno en espera (`WAIT`) de la ventana 2.

Para limpiar: `DELETE audit.AppointmentAudit WHERE AppointmentId = <id>; DELETE booking.Appointment WHERE Id = <id>;`
