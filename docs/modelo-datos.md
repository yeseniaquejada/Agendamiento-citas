# Modelo de datos

Base SQL Server. El código y la base están en inglés; la interfaz, en español. Todo lo crea la migración `InitialCreate` (tablas, restricciones, índices, festivos, roles de Identity, procedimientos y rol de base de datos).

## Diagrama

```mermaid
erDiagram
    Business ||--o{ ApplicationUser : "tiene usuarios"
    Business ||--o{ Professional : "emplea"
    Business ||--o{ Service : "ofrece"
    Business ||--o{ Customer : "atiende"
    Business ||--o{ TimeOff : "bloquea (todo el negocio)"

    ApplicationUser |o--o| Professional : "inicia sesión como"

    Professional ||--o{ ProfessionalService : "presta"
    Service ||--o{ ProfessionalService : "es prestado por"

    Professional ||--o{ WorkingHours : "trabaja"
    Professional ||--o{ BreakTime : "descansa"
    Professional |o--o{ TimeOff : "bloquea (solo él)"

    Customer ||--o{ Appointment : "reserva"
    Professional ||--o{ Appointment : "atiende"
    Service ||--o{ Appointment : "corresponde a"

    Appointment ||--o{ AppointmentAudit : "historial"
    ApplicationUser |o--o{ AppointmentAudit : "realizó el cambio"
    Appointment ||--o{ NotificationLog : "notificaciones"

    Business {
        int Id PK
        nvarchar120 Name
        varchar80 Slug UK "CHECK minúsculas, dígitos y guiones"
        varchar64 TimeZoneId "America/Bogota"
        smallint BufferMinutes "CHECK 0-120"
        smallint SlotIntervalMinutes "CHECK 5,10,15,20,30,60"
        smallint CancellationNoticeMinutes "CHECK >= 0"
        smallint MinBookingNoticeMinutes "CHECK >= 0 (nuevo)"
        smallint MaxAdvanceDays "CHECK 1-365"
        bit OpensOnHolidays
        bit RequiresApproval
        bit IsActive
    }
    Professional {
        int Id PK
        int BusinessId FK "UQ (BusinessId, Id)"
        nvarchar450 UserId FK "NULL, UX filtrado"
        nvarchar80 DisplayName
        char7 ColorHex "CHECK #RRGGBB"
        bit IsActive
    }
    Service {
        int Id PK
        int BusinessId FK "UQ (BusinessId, Id)"
        nvarchar80 Name "UX (BusinessId, Name)"
        smallint DurationMinutes "CHECK 5-480, múltiplo de 5"
        decimal12_0 PriceCop "CHECK >= 0"
        char7 ColorHex
        bit IsActive
    }
    Appointment {
        bigint Id PK
        int BusinessId "FK compuestas"
        int ProfessionalId "FK (BusinessId, ProfessionalId)"
        int ServiceId "FK (BusinessId, ServiceId)"
        int CustomerId "FK (BusinessId, CustomerId)"
        datetimeoffset0 StartsAt
        datetimeoffset0 EndsAt
        datetimeoffset0 BlockedUntil "EndsAt + margen"
        tinyint Status "CHECK 0-4"
        tinyint Source "CHECK 0-1"
        decimal12_0 PriceCop "congelado"
        binary32 TokenHash "UX, SHA-256"
        date LocalDate "calculada PERSISTED"
        tinyint LocalHour "calculada PERSISTED"
        rowversion RowVersion
    }
```

(Las demás tablas siguen la propuesta v1: `WorkingHours`, `BreakTime`, `TimeOff`, `Holiday`, `Customer`, `AppointmentAudit`, `NotificationLog` y las de Identity en `auth`.)

## Esquemas

| Esquema | Tablas / objetos |
|---|---|
| `tenancy` | `Business` |
| `catalog` | `Professional`, `Service`, `ProfessionalService` |
| `scheduling` | `WorkingHours`, `BreakTime`, `TimeOff`, `Holiday` |
| `booking` | `Customer`, `Appointment`, `NotificationLog`, `usp_CreateAppointment`, `usp_RescheduleAppointment` |
| `audit` | `AppointmentAudit` |
| `auth` | Tablas de ASP.NET Core Identity (`Users`, `Roles`, `UserRoles`, `UserPasskeys`…) |
| `reporting` | Vacío por ahora; recibirá las vistas del dashboard (fase 4) |

## Decisiones

**Multi-negocio con aislamiento real.**
- Todas las tablas del negocio implementan `ITenantOwned` (`BusinessId`). `AppDbContext` aplica a cada una el filtro global con nombre `"Tenant"` de EF Core 10: `e.BusinessId == CurrentBusinessId`. Sin negocio (id 0) no se ve nada. Se desactiva por consulta con `IgnoreQueryFilters(["Tenant"])`.
- En el panel, el negocio sale del *claim* `business_id` de la cookie, nunca de la URL ni de un formulario. `BookAppointmentCommand` ni siquiera tiene `BusinessId`.
- En la base: `Professional`, `Service` y `Customer` tienen una llave única `(BusinessId, Id)`, y `Appointment`, `ProfessionalService`, `WorkingHours`, `BreakTime` y `TimeOff` apuntan a ellas con **llaves foráneas compuestas**. Es imposible guardar una cita del negocio A con un profesional del negocio B, aunque el código tenga un error. La prueba `SchemaTests.Database_rejects_appointment_with_professional_of_another_business` lo demuestra con un `INSERT` directo.

**La cita.**
- `PriceCop`, la duración y el margen se **congelan** al reservar (los calcula el SP desde el catálogo).
- `BlockedUntil = EndsAt + margen`. El cruce es una sola comparación de rangos `[StartsAt, BlockedUntil)`.
- Estados: `0 Pendiente`, `1 Confirmada`, `2 Completada`, `3 Cancelada`, `4 No asistió`. Solo 0 y 1 ocupan agenda. Las transiciones válidas viven en `AppointmentStatusRules`.
- `StartsAt` se guarda con el offset del negocio (−05:00). `LocalDate = CONVERT(date, StartsAt)` y `LocalHour = DATEPART(HOUR, StartsAt)` son columnas calculadas **persistidas**: el dashboard filtra por ellas con índice, sin funciones en el `WHERE`.
- Restricciones: `EndsAt > StartsAt`, `BlockedUntil >= EndsAt`, `DATEDIFF(MINUTE, StartsAt, BlockedUntil) <= 720`, `Status = 3 ⇒ CancelledAt IS NOT NULL`, `DATALENGTH(TokenHash) = 32`.

**Token seguro.** 32 bytes de `RandomNumberGenerator`. El enlace del correo lleva el valor en Base64Url; la base guarda solo su SHA-256 (`AppointmentToken`).

**Clientes.** Sin cuenta. Celular normalizado a E.164 (`PhoneNumber`), único por negocio. El SP busca o crea el cliente dentro de la misma transacción de la reserva.

**Auditoría.** Columnas `CreatedBy/At`, `UpdatedBy/At`, `CancelledBy/At` en la cita y la tabla `AppointmentAudit` con un JSON (`CHECK ISJSON`). La creación y la reprogramación las audita el SP; los cambios de estado hechos con EF los audita `AppointmentAuditInterceptor`.

**Festivos.** `ColombianHolidayCalculator` (fijos, Ley Emiliani y los que dependen de la Pascua). La migración carga 2025–2030 en `scheduling.Holiday` (106 fechas; en 2025 el Sagrado Corazón y San Pedro caen el mismo lunes 30 de junio y quedan como una sola fecha).

**Permisos.** La migración crea el rol de base de datos `agendamiento_app` (CRUD en los esquemas de datos, solo `SELECT, INSERT` en `audit`, `EXECUTE` en `booking`). En el despliegue el usuario de la aplicación se agrega con `ALTER ROLE agendamiento_app ADD MEMBER [usuario];`.

## Índices y la consulta a la que sirven

| Índice | Sirve para |
|---|---|
| `IX_Appointment_BusinessId_ProfessionalId_StartsAt` INCLUDE (`BlockedUntil`, `Status`) | Chequeo de cruce del SP (bloqueos por rango) y disponibilidad. También cubre la FK `(BusinessId, ProfessionalId)`. |
| `IX_Appointment_BusinessId_LocalDate` INCLUDE (`Status`, `ServiceId`, `ProfessionalId`, `PriceCop`, `LocalHour`) | Calendario del panel y métricas del dashboard. |
| `IX_Appointment_BusinessId_CustomerId_StartsAt` (StartsAt DESC) | Historial del cliente. También cubre la FK `(BusinessId, CustomerId)`. |
| `IX_Appointment_PendingReminder` (`StartsAt`) filtrado `ReminderSentAt IS NULL AND Status IN (0,1)` | Job de recordatorios: solo contiene las citas pendientes de aviso. |
| `UX_Appointment_TokenHash` | Buscar la cita desde el enlace del correo. |
| `IX_Appointment_BusinessId_ServiceId` | FK `(BusinessId, ServiceId)`; la crea EF. |
| `UX_Customer_BusinessId_PhoneE164` | Buscar o crear el cliente al reservar. |
| `UX_Business_Slug` | Resolver `/reservar/{slug}`. |
| `IX_TimeOff_BusinessId_ProfessionalId_StartsAt` INCLUDE (`EndsAt`) | Bloqueos del profesional **y** del negocio entero (`ProfessionalId IS NULL`) para una fecha. Cubre ambas FK. |

### Cambios frente a la propuesta v1

- Los índices de `Appointment` y `TimeOff` empiezan por `BusinessId` (ver `docs/concurrencia.md`): cubren también las llaves foráneas compuestas y evitan índices duplicados.
- `Business.MinBookingNoticeMinutes` es nuevo: el motor de disponibilidad necesita el “aviso mínimo” y la propuesta no le daba columna.
- `Customer` también tiene llave `(BusinessId, Id)`, para que la cita no pueda apuntar a un cliente de otro negocio.
- Los procedimientos almacenados viven como constantes C# (`Persistence/Sql/SqlScripts.cs`) en lugar de archivos `.sql`: quedan versionados y se compilan con el modelo.
