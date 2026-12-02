# Sistema de agendamiento de citas: propuesta técnica (v1)

> Paso 0: propuesta para tu aprobación. Aquí no hay código todavía. Solo hay estructura, modelo de datos, la estrategia contra citas dobles y el plan por fases.
> Nombre de trabajo del código: **`Agendamiento`**. El nombre comercial lo podemos definir después; cambiarlo es un *rename* de namespaces.

---

## 1. Decisiones por defecto que tomé (puedes cambiarlas)

| Tema | Decisión propuesta | Por qué |
|---|---|---|
| Idioma del código y la BD | Inglés (`Appointment`, `Professional`…). La interfaz va 100 % en español. | Es el estándar en portafolios. Un reclutador de otro país lo lee sin fricción. |
| Archivo de solución | `Agendamiento.slnx`, el formato que .NET 10 genera por defecto | Es XML legible y mezcla mejor en git. Si prefieres el `.sln` clásico, también funciona. |
| Versiones de paquetes | Central Package Management (`Directory.Packages.props`) | Todas las versiones quedan en un solo lugar. |
| Interfaz | Blazor Web App con Bootstrap 5 (incluido en la plantilla) y un sistema de diseño propio (tokens CSS). Sin librería pesada de componentes. | El producto se ve propio, la página pública carga liviana en celular, y el calendario hecho a mano luce en el portafolio. |
| Modos de renderizado | Páginas de Identity con SSR estático. Panel y reserva pública con `InteractiveServer` y prerender. | Es simple de desplegar en App Service y hay interactividad donde hace falta. |
| Correo en local | **Mailpit** en Docker Compose: un SMTP falso con bandeja web | Ves los correos reales sin enviarlos a nadie. |
| Recordatorios | **Hangfire** con almacenamiento en SQL Server (esquema `hangfire`) | Trae reintentos y un panel `/hangfire`, y aguanta reinicios. Es mejor que un `BackgroundService` casero. |
| Pruebas de integración | xUnit con **Testcontainers** (SQL Server real en Docker) | Probar el procedimiento almacenado y los bloqueos exige un SQL Server real, no uno en memoria. |
| Hora | `TimeProvider` inyectado y zona `America/Bogota` vía `TimeZoneInfo` | Las pruebas pueden “congelar” la hora. Funciona igual en Windows y en Linux (Azure). |

---

## 2. Estructura de la solución

```
Agendamiento/
├─ Agendamiento.slnx
├─ global.json                      ← fija el SDK .NET 10
├─ Directory.Build.props            ← nullable, warnings as errors, LangVersion
├─ Directory.Packages.props         ← versiones centralizadas
├─ .editorconfig
├─ docker-compose.yml               ← SQL Server 2022 + Mailpit
├─ README.md
├─ docs/
│  ├─ modelo-datos.md               ← diagrama ER + decisiones
│  ├─ concurrencia.md               ← explicación UPDLOCK/HOLDLOCK + prueba
│  ├─ planes-ejecucion/             ← capturas y análisis de planes del dashboard
│  └─ capturas/
├─ src/
│  ├─ Agendamiento.Domain/          ← sin dependencias externas
│  ├─ Agendamiento.Application/     → Domain
│  ├─ Agendamiento.Infrastructure/  → Application
│  └─ Agendamiento.Web/             → Application, Infrastructure (solo para DI)
└─ tests/
   ├─ Agendamiento.Domain.Tests/          ← festivos, reglas de entidades
   ├─ Agendamiento.Application.Tests/     ← motor de disponibilidad, validadores
   └─ Agendamiento.IntegrationTests/      ← EF + SQL Server real (Testcontainers)
```

### Qué vive en cada capa

**Domain** (C# puro)
- Entidades y agregados: `Business`, `Professional`, `Service`, `Customer`, `Appointment`…
- Enums: `AppointmentStatus`, `AppointmentSource`, `AuditAction`.
- Objetos de valor: `Money` (COP), `TimeRange`, `PhoneNumber` (normaliza a `+57…`), `Slug`.
- Reglas: las transiciones de estado válidas (por ejemplo, una cita *Cancelada* no puede pasar a *Completada*) y la política de cancelación.
- `ColombianHolidayCalculator`: calcula los festivos de cualquier año (fijos, Ley Emiliani que los traslada al lunes, y los que dependen de la Pascua).

**Application** (casos de uso)
- **Motor de disponibilidad** `AvailabilityCalculator`. Es una función pura: recibe horarios, descansos, bloqueos, festivos, citas ocupadas, duración, margen, intervalo de slots y “ahora”, y devuelve los slots libres. Así se prueba sin base de datos.
- Casos de uso como comandos y consultas: `BookAppointment`, `RescheduleAppointment`, `CancelAppointment`, `GetAvailableSlots`, `GetDashboardSummary`…
- Validadores **FluentValidation** para cada comando.
- Interfaces que implementa Infrastructure: `IAppDbContext`, `IAppointmentBookingStore` (llama al SP), `IEmailSender`, `ITenantContext`, `IHolidayProvider`.
- Resultado tipado `Result<T>` para no usar excepciones en el flujo normal (por ejemplo, “ese horario acaba de ser tomado”).

**Infrastructure**
- `AppDbContext` (EF Core 10) con Identity, configuraciones *Fluent API* por entidad y **filtros globales con nombre** de EF Core 10 (`"Tenant"`), que se pueden desactivar uno a uno.
- Migraciones versionadas. Los objetos SQL (procedimientos almacenados, vistas, índices especiales) viven como archivos `.sql` en `Persistence/Sql/` y cada migración los aplica. Así quedan en git y con versión.
- Un interceptor de `SaveChanges` llena la auditoría.
- `MailKitEmailSender` con plantillas HTML de correo.
- Jobs de Hangfire (`SendRemindersJob`).
- Seed de demo (barbería ficticia en Medellín).

**Web** (Blazor Web App)
- `/reservar/{slug}`: la página pública de reserva en 3 pasos, pensada primero para celular.
- `/cita/{token}`: cancelar o reprogramar sin cuenta.
- `/panel/...`: calendario, citas, clientes, configuración y dashboard, con autorización por rol.
- `/hangfire`: solo para administradores.
- Resolución del negocio actual: en el panel sale del *claim* `business_id` del usuario. En la página pública sale del `slug` de la URL.

### Roles
- `Admin` (administrador del negocio): ve y configura todo su negocio.
- `Professional`: solo ve y gestiona sus citas. Es una política de autorización más un filtro en las consultas.
- El cliente final no tiene cuenta. Se identifica por el token del correo.
- (Opcional, más adelante) `PlatformOwner`: tú, para dar de alta negocios nuevos cuando lo vendas.

---

## 3. Modelo de datos

### 3.1 Diagrama entidad-relación

```mermaid
erDiagram
    Business ||--o{ ApplicationUser : "tiene usuarios"
    Business ||--o{ Professional : "emplea"
    Business ||--o{ Service : "ofrece"
    Business ||--o{ Customer : "atiende"
    Business ||--o{ TimeOff : "bloquea (todo el negocio)"
    Business ||--o{ Appointment : "agenda"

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
        nvarchar Name
        varchar Slug UK "URL pública"
        varchar TimeZoneId "America/Bogota"
        smallint BufferMinutes "CHECK 0-120"
        smallint SlotIntervalMinutes "CHECK 5,10,15,20,30,60"
        smallint CancellationNoticeMinutes "ej. 120"
        smallint MaxAdvanceDays "CHECK 1-365"
        bit OpensOnHolidays
        bit RequiresApproval "si 0, la cita nace Confirmada"
        varchar Phone
        varchar Email
        bit IsActive
    }
    ApplicationUser {
        nvarchar Id PK "Identity"
        int BusinessId FK
        nvarchar FullName
    }
    Professional {
        int Id PK
        int BusinessId FK "UK(BusinessId, Id)"
        nvarchar UserId FK "NULL, UK filtrado"
        nvarchar DisplayName
        char ColorHex "CHECK formato #RRGGBB"
        bit IsActive
    }
    Service {
        int Id PK
        int BusinessId FK "UK(BusinessId, Id)"
        nvarchar Name "UK(BusinessId, Name)"
        smallint DurationMinutes "CHECK 5-480, múltiplo de 5"
        decimal PriceCop "decimal(12,0) CHECK >= 0"
        char ColorHex
        bit IsActive
    }
    ProfessionalService {
        int BusinessId PK, FK
        int ProfessionalId PK, FK
        int ServiceId PK, FK
    }
    WorkingHours {
        int Id PK
        int BusinessId FK
        int ProfessionalId FK
        tinyint DayOfWeek "CHECK 0-6"
        time StartTime
        time EndTime "CHECK End > Start"
    }
    BreakTime {
        int Id PK
        int BusinessId FK
        int ProfessionalId FK
        tinyint DayOfWeek
        time StartTime
        time EndTime
    }
    TimeOff {
        int Id PK
        int BusinessId FK
        int ProfessionalId FK "NULL = todo el negocio"
        datetimeoffset StartsAt
        datetimeoffset EndsAt "CHECK End > Start"
        nvarchar Reason
    }
    Holiday {
        date Date PK
        char CountryCode PK "CO"
        nvarchar Name
    }
    Customer {
        int Id PK
        int BusinessId FK
        nvarchar FullName
        varchar PhoneE164 "UK(BusinessId, PhoneE164)"
        nvarchar Email
        nvarchar Notes
    }
    Appointment {
        bigint Id PK
        int BusinessId FK
        int ProfessionalId FK "FK compuesta (BusinessId, ProfessionalId)"
        int ServiceId FK "FK compuesta (BusinessId, ServiceId)"
        int CustomerId FK
        datetimeoffset StartsAt
        datetimeoffset EndsAt "fin del servicio"
        datetimeoffset BlockedUntil "EndsAt + margen"
        tinyint Status "CHECK 0-4"
        tinyint Source "Pública / Panel"
        decimal PriceCop "precio congelado"
        binary TokenHash "SHA-256, UK"
        date LocalDate "calculada PERSISTED"
        tinyint LocalHour "calculada PERSISTED"
        datetimeoffset ReminderSentAt
        datetimeoffset CreatedAt
        nvarchar CreatedBy
        datetimeoffset UpdatedAt
        nvarchar UpdatedBy
        datetimeoffset CancelledAt
        nvarchar CancelledBy
        rowversion RowVersion
    }
    AppointmentAudit {
        bigint Id PK
        bigint AppointmentId FK
        int BusinessId FK
        tinyint Action "Creada, Reprogramada, EstadoCambiado, Cancelada"
        tinyint ActorType "Usuario, Cliente por token, Sistema"
        nvarchar ActorUserId FK "NULL"
        nvarchar Changes "JSON, CHECK ISJSON"
        datetimeoffset ChangedAt
    }
    NotificationLog {
        bigint Id PK
        bigint AppointmentId FK
        int BusinessId FK
        tinyint Type "Confirmación, Recordatorio, Cancelación"
        tinyint Channel "Email"
        tinyint Status "Pendiente, Enviado, Falló"
        smallint Attempts
        datetimeoffset SentAt
        nvarchar Error
    }
```

### 3.2 Cómo leer el modelo

**Multi-negocio con aislamiento real.** Todas las tablas del negocio llevan `BusinessId`. EF Core aplica un filtro global `"Tenant"` (`e => e.BusinessId == tenant.Id`), así que ninguna consulta del panel puede “ver” otro negocio por descuido. Además lo reforcé en la base de datos con **llaves foráneas compuestas**:
- `Professional` y `Service` tienen una llave única `(BusinessId, Id)`.
- `Appointment` y `ProfessionalService` apuntan con FK `(BusinessId, ProfessionalId)` y `(BusinessId, ServiceId)`.
- Resultado: **es imposible a nivel de BD** crear una cita de la barbería A con un profesional de la barbería B, aunque el código tenga un bug. Este detalle de diseño luce mucho.
- Mejora futura opcional: Row-Level Security de SQL Server con `SESSION_CONTEXT`, como segunda capa.

**Horarios.**
- `WorkingHours` admite **varias franjas por día**, por ejemplo una jornada partida de 8–12 y 14–19.
- `BreakTime` son los descansos fijos semanales, como el almuerzo de 12:30 a 13:30.
- `TimeOff` cubre los días bloqueados, las vacaciones o una cita médica del profesional. Con `ProfessionalId = NULL` bloquea al negocio completo.
- `Holiday` es una tabla global (sin `BusinessId`) que se llena con el calculador de festivos de Colombia. `Business.OpensOnHolidays` decide si el negocio abre o no esos días.

**La cita.**
- `PriceCop` y la duración quedan **congelados** al reservar. Si mañana sube el precio del corte, el histórico y los ingresos no cambian.
- `BlockedUntil = EndsAt + margen del negocio`, guardado al crear la cita. Así, si el administrador cambia el margen, las citas ya existentes no se “mueven”, y el chequeo de cruce es una sola comparación de rangos.
- Estados: `0 Pendiente`, `1 Confirmada`, `2 Completada`, `3 Cancelada`, `4 No asistió`. Solo 0 y 1 ocupan agenda.
- Restricciones CHECK de ejemplo:
  - `EndsAt > StartsAt`
  - `BlockedUntil >= EndsAt`
  - `DATEDIFF(MINUTE, StartsAt, BlockedUntil) <= 720` (esta acota el bloqueo; ver la sección 4)
  - `Status = 3` exige `CancelledAt IS NOT NULL`
- `LocalDate` y `LocalHour` son **columnas calculadas persistidas** a partir de `StartsAt`. Siempre se guarda con el offset del negocio (−05:00, Colombia no tiene horario de verano). Sirven para indexar el dashboard sin funciones en el `WHERE`.

**Token seguro.** Se generan 32 bytes aleatorios (`RandomNumberGenerator`). En el enlace del correo va el valor en Base64Url y en la BD **solo se guarda el hash SHA-256**. Si alguien roba una copia de la base, no puede cancelar citas ajenas. La política se evalúa así: se permite cancelar o reprogramar si `ahora <= StartsAt − CancellationNoticeMinutes`.

**Clientes.** No tienen cuenta. Se identifican por el celular normalizado a E.164 (`+573001234567`), único por negocio. Si alguien reserva dos veces con el mismo celular, es el mismo cliente y su historial se acumula. Las inasistencias **no se guardan como contador**: se calculan con las citas en estado 4, así no se desincronizan.

**Auditoría.**
- Columnas `CreatedBy/At`, `UpdatedBy/At` y `CancelledBy/At` en la cita, para la consulta rápida.
- La tabla `AppointmentAudit` guarda el historial completo con un JSON de qué cambió.
- `ActorType` distingue si lo hizo un usuario del panel, el cliente con su token o el sistema.

**Esquemas SQL** para que la base se vea ordenada:
- `tenancy`: `Business`
- `catalog`: `Service`, `Professional`, `ProfessionalService`
- `scheduling`: `WorkingHours`, `BreakTime`, `TimeOff`, `Holiday`
- `booking`: `Customer`, `Appointment`, `NotificationLog`
- `audit`
- `reporting`: vistas del dashboard
- `auth`: Identity
- `hangfire`

### 3.3 Índices principales y la consulta a la que sirven

| Índice | Sirve para |
|---|---|
| `booking.Appointment (ProfessionalId, StartsAt) INCLUDE (BlockedUntil, Status)` | El chequeo de cruce del SP **y** el cálculo de disponibilidad. Es la pieza clave del bloqueo por rangos (sección 4). |
| `booking.Appointment (BusinessId, LocalDate) INCLUDE (Status, ServiceId, ProfessionalId, PriceCop, LocalHour)` | El calendario del panel (día/semana) y todas las métricas del dashboard por mes. |
| `booking.Appointment (CustomerId, StartsAt DESC)` | La ficha del cliente con su historial. |
| `booking.Appointment (StartsAt) INCLUDE (...) WHERE ReminderSentAt IS NULL AND Status IN (0,1)` (filtrado) | El job de recordatorios: es diminuto porque solo contiene las citas pendientes de aviso. |
| `UX booking.Appointment (TokenHash)` | Buscar la cita desde el enlace del correo. |
| `UX booking.Customer (BusinessId, PhoneE164)` | Encontrar o crear el cliente al reservar. |
| `UX tenancy.Business (Slug)` | Resolver `/reservar/{slug}`. |
| `scheduling.TimeOff (ProfessionalId, StartsAt) INCLUDE (EndsAt)` | La disponibilidad. |

---

## 4. Cómo evitamos citas dobles en la base de datos

### El problema (condición de carrera)
Dos clientes ven libre a *Carlos* el martes a las 10:00 y oprimen “Reservar” en el mismo milisegundo. Si la aplicación hace “1) consulto si hay cruce, 2) si no hay, inserto”, ambas peticiones pueden pasar el paso 1 antes de que cualquiera llegue al paso 2. El resultado son dos citas a la misma hora. Revisarlo en C# no basta, porque hay varias peticiones (y en Azure, varias instancias) corriendo en paralelo.

SQL Server **no tiene restricciones de exclusión de rangos** (PostgreSQL sí, con `EXCLUDE USING gist`). Un índice único no sirve, porque dos citas pueden cruzarse sin empezar a la misma hora (10:00–10:45 y 10:30–11:00). Por eso la garantía se construye con una transacción y bloqueos.

### La estrategia: `booking.usp_CreateAppointment`
Esta es la idea en pseudo-SQL (el código real llega en la Fase 1):

```sql
SET XACT_ABORT ON;
BEGIN TRAN;

  IF EXISTS (
      SELECT 1
      FROM booking.Appointment WITH (UPDLOCK, HOLDLOCK)
      WHERE ProfessionalId = @ProfessionalId
        AND Status IN (0, 1)                                        -- solo citas activas
        AND StartsAt  >= DATEADD(MINUTE, -720, @StartsAt)           -- acota el rango bloqueado
        AND StartsAt  <  @BlockedUntil                              -- cruce de intervalos:
        AND BlockedUntil > @StartsAt                                -- A.inicio < B.fin y A.fin > B.inicio
  )
      THROW 50001, 'El horario ya no está disponible.', 1;

  INSERT booking.Appointment (...) VALUES (...);
  INSERT audit.AppointmentAudit (...)  -- acción "Creada"

COMMIT;
```

Además, el SP valida dentro de la misma transacción que el profesional esté activo, que preste ese servicio y que todo pertenezca al mismo negocio. Hay un SP gemelo, `usp_RescheduleAppointment`, que reprograma con el mismo bloqueo (excluyendo la propia cita).

### Por qué funciona
1. **`HOLDLOCK`** equivale a nivel `SERIALIZABLE` solo para esa lectura. SQL Server no bloquea solo las filas que encontró: bloquea **el rango de llaves del índice** que recorrió (*key-range locks*), **incluyendo los huecos donde todavía no hay filas**. Ese bloqueo se mantiene hasta el `COMMIT`. Por eso nadie puede insertar una cita “fantasma” en ese rango mientras la transacción vive.
2. **`UPDLOCK`** hace que esos bloqueos sean de tipo *Update* (U) y no compartidos (S). Dos bloqueos S son compatibles entre sí. Dos U no lo son.
   - **Sin `UPDLOCK`**: ambas transacciones leerían el rango a la vez (S + S), ambas verían “libre” y ambas intentarían insertar. Cada inserción choca con el bloqueo de la otra, y SQL Server mata a una con un **deadlock**. No hay cita doble, pero sí un error feo y aleatorio.
   - **Con `UPDLOCK`**: la segunda transacción **espera ordenadamente** en el `SELECT` hasta que la primera hace `COMMIT`. Cuando continúa, **ya ve la cita recién creada**, detecta el cruce y responde “ese horario acaba de ser tomado”. Ese mensaje la UI lo muestra amablemente, junto con los slots que siguen libres.
3. **Sin `HOLDLOCK`** (en `READ COMMITTED`, el nivel por defecto), los bloqueos de lectura se sueltan apenas termina el `SELECT` y no protegen los huecos. Entonces ambas transacciones pasan y **se crea la cita doble**. Esta es justo la carrera que queremos evitar.
4. **El índice `(ProfessionalId, StartsAt)` es indispensable.** Los bloqueos por rango se toman sobre el índice que se recorre. Con ese índice, solo se bloquea la franja de *ese* profesional cerca de *esa* hora, y las reservas de otros profesionales (o de otros días) no esperan. Sin el índice, SQL Server tendría que escanear y bloquear la tabla entera, y todas las reservas del sistema harían fila.
5. **El límite inferior `StartsAt >= @StartsAt − 720 min`** existe gracias a la restricción CHECK que dice que ninguna cita bloquea más de 12 horas. Sin él, el rango bloqueado iría desde la primera cita histórica del profesional hasta la hora pedida. Con él, el bloqueo queda pequeño y la concurrencia alta.
6. **El caso “Cualquier profesional”**: la aplicación elige un candidato, el que esté libre con menos citas ese día, y llama al SP. Si responde 50001, prueba con el siguiente. Cada llamada bloquea un solo profesional, así que no hay riesgo de deadlocks cruzados.

**Cómo lo demostraremos:** una prueba de integración lanza, por ejemplo, 20 reservas simultáneas al mismo slot contra un SQL Server real. Debe quedar **exactamente 1** cita creada y 19 rechazos limpios.

---

## 5. Motor de disponibilidad (cómo calcula)

Para un profesional, una fecha y un servicio:
1. Si es festivo y el negocio no abre en festivos, el día no tiene slots.
2. Se toman las franjas de `WorkingHours` del día de la semana, convertidas a `datetimeoffset` en America/Bogota.
3. Se restan los `BreakTime`, los `TimeOff` (del profesional y del negocio) y las citas activas, cada una con su intervalo `[StartsAt, BlockedUntil)`.
4. Sobre los huecos libres se generan candidatos cada `SlotIntervalMinutes`. Un candidato es válido si **`inicio + duración + margen` cabe completo en el hueco**, para no ofrecer un corte de 45 minutos a las 18:30 si cierran a las 19:00.
5. Se descartan los slots anteriores a `ahora + aviso mínimo` y los posteriores a `MaxAdvanceDays`.
6. Para “cualquiera”, se hace la unión de los slots de todos los profesionales que prestan el servicio.

Casos de prueba planeados (xUnit, con `[Theory]` donde aplique):
- Cruce con una cita existente: inicio dentro, fin dentro, cita que envuelve, cita adyacente sin margen.
- El margen entre citas aplica antes y después.
- Descanso a mitad de jornada y servicio que no cabe antes del descanso.
- Festivo fijo (20 de julio), festivo trasladado por Ley Emiliani y festivo de Pascua (Jueves y Viernes Santo).
- Negocio que sí abre en festivos.
- Fin del día: el último slot posible exacto y un servicio que se pasaría del cierre.
- Cambio de mes y de año (31 de enero → 1 de febrero, 31 de diciembre → 1 de enero).
- Jornada partida (dos franjas el mismo día).
- Día bloqueado del profesional y bloqueo del negocio entero.
- Slots en el pasado y aviso mínimo.
- Las citas canceladas y “no asistió” no ocupan agenda.

---

## 6. Plan por fases

El MVP queda partido en dos entregas para que puedas revisar la base antes de que haya pantallas encima. Al final de cada fase te doy los pasos exactos para probarla.

### Fase 1: Cimientos y base de datos *(MVP, parte 1)*
- La solución completa con sus 4 proyectos y 3 de pruebas, `Directory.*.props`, `.editorconfig` y `global.json`.
- `docker-compose.yml` con SQL Server 2022 y Mailpit.
- Entidades de dominio, configuraciones EF, filtros multi-negocio y la migración inicial.
- El SP de creación y reprogramación de citas, CHECKs, índices y esquemas.
- ASP.NET Core Identity con los roles Admin y Professional.
- El calculador de festivos de Colombia y la tabla `Holiday` llena de 2025 a 2030.
- El motor de disponibilidad con todas las pruebas de la sección 5.
- La prueba de concurrencia del SP (20 reservas simultáneas, exactamente 1 gana).
- El seed: “Barbería El Poblado” (ficticia) con 3 profesionales, 6 servicios y 2 meses de citas con estados realistas.
- `docs/modelo-datos.md` y `docs/concurrencia.md`.

**Cómo probarla:**
1. `docker compose up -d`
2. `dotnet ef database update`
3. `dotnet test`: todo en verde.
4. Abrir la BD en Azure Data Studio o SSMS, ver los esquemas, tablas, restricciones y el SP, y ejecutar el script que intenta una cita doble a mano.
5. Iniciar sesión en la app (todavía muy básica) con los usuarios del seed.

### Fase 2: MVP funcional *(MVP, parte 2)*
- **Configuración (Admin):** CRUD de servicios (con color, precio COP y profesionales), profesionales, horarios semanales, descansos y días bloqueados, y ajustes del negocio (margen, política de cancelación, aviso mínimo).
- **Reserva pública** `/reservar/barberia-el-poblado`: los 3 pasos (servicio, profesional o “cualquiera”, fecha y hora), datos del cliente y una pantalla de confirmación. Pensada primero para celular, accesible, con *skeletons* de carga y estados vacíos (“No hay horarios este día, prueba el jueves”).
- **Correo de confirmación** (MailKit, plantilla HTML) con el enlace seguro `/cita/{token}` para cancelar o reprogramar, respetando la política.
- **Panel:** calendario propio en vistas día, semana y lista, con filtro por profesional y colores por servicio. Cambio de estados, creación de citas manuales con búsqueda o alta rápida del cliente, y el rol Profesional limitado a su agenda.
- **Ficha de clientes:** datos, historial de citas e inasistencias.
- Formato `es-CO` en todo (`$ 35.000`, fechas en español).

**Cómo probarla:** recorrido guiado. Reservar desde el celular (o desde el modo responsive del navegador), ver el correo en Mailpit (`http://localhost:8025`), cancelar desde el enlace, intentar cancelar fuera de política, crear una cita manual, entrar como profesional y comprobar que solo ve lo suyo, y abrir dos pestañas e intentar reservar el mismo slot.

### Fase 3: Recordatorios
- Hangfire con el job recurrente cada 10 minutos, que envía el recordatorio a las citas entre 24 h y 24 h + 10 min. Es idempotente gracias a `ReminderSentAt` y `NotificationLog`, así que no hay recordatorios duplicados aunque el job se reintente.
- Reintentos con registro de fallos en `NotificationLog`.
- Botón **“Enviar por WhatsApp”** en cada cita del panel: abre `https://wa.me/57XXXXXXXXXX?text=...` con un mensaje prellenado (recordatorio, confirmación o reprogramación).
- Panel `/hangfire` protegido.

**Cómo probarla:** crear una cita para dentro de 24 h, disparar el job desde `/hangfire` (“Trigger now”), verificar el correo en Mailpit y que no se repita al volver a dispararlo, y probar el botón de WhatsApp desde el celular.

### Fase 4: Dashboard
- KPIs del mes: citas, ingresos estimados (citas completadas y confirmadas), tasa de inasistencia y comparación con el mes anterior.
- Gráficas: servicios más pedidos y un mapa de calor de horas más ocupadas (día × hora).
- Vistas del esquema `reporting`. **Análisis de planes de ejecución** de las consultas más pesadas: comparar un índice cubriente contra una vista indexada, con `SET STATISTICS IO, TIME` y el plan real. Los resultados quedan documentados con capturas en `docs/planes-ejecucion/`.

**Cómo probarla:** abrir el dashboard con los 2 meses de datos del seed, cambiar de mes y de profesional, y revisar el documento de planes de ejecución.

### Fase 5: Entrega de portafolio
- README profesional: descripción, capturas, diagrama, cómo correr en local, decisiones técnicas y enlace a la demo.
- Despliegue en **Azure App Service + Azure SQL**: configuración por variables de entorno o Key Vault, migraciones en el despliegue y un pipeline de GitHub Actions (build, pruebas y deploy).
- Pulido final de accesibilidad (contraste, navegación con teclado, etiquetas ARIA) y rendimiento móvil.

**Cómo probarla:** abrir la URL pública de la demo desde el celular y hacer una reserva real de punta a punta.

---

## 7. Lo que necesito de ti para empezar la Fase 1
1. **Aprobación** de esta propuesta, o los cambios que quieras.
2. **Dónde va el código:**
   - **Repositorio de GitHub (recomendado para el portafolio).** Lo creas vacío en tu cuenta y lo conectas al proyecto, y yo trabajo por *pull requests*, una por fase, para que revises cada entrega.
   - **Una carpeta en tu equipo.** Trabajo directamente en tus archivos.
