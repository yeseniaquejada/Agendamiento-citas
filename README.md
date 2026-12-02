# Agendamiento

Sistema de agendamiento de citas para barberías, peluquerías y centros de estética en Colombia. ASP.NET Core 10 (Blazor Web App), EF Core 10 y SQL Server.

> Estado: **Fase 1 — cimientos y base de datos.** La propuesta técnica completa está en [`docs/propuesta-v1.md`](docs/propuesta-v1.md).

## Qué incluye la fase 1

- Solución con 4 proyectos (`Domain`, `Application`, `Infrastructure`, `Web`) y 3 de pruebas.
- Modelo de datos multi-negocio con llaves foráneas compuestas, restricciones `CHECK`, columnas calculadas persistidas e índices pensados por consulta. Ver [`docs/modelo-datos.md`](docs/modelo-datos.md).
- `booking.usp_CreateAppointment` y `booking.usp_RescheduleAppointment`: imposibilitan las citas dobles con bloqueos por rango. Ver [`docs/concurrencia.md`](docs/concurrencia.md).
- ASP.NET Core Identity (roles `Admin` y `Professional`, llaves de acceso), con el negocio del usuario en un *claim*.
- Calculador de festivos de Colombia y tabla `Holiday` con 2025–2030.
- Motor de disponibilidad (`AvailabilityCalculator`): función pura con todas sus pruebas.
- Seed de demostración: “Barbería El Poblado” (ficticia), 3 profesionales, 6 servicios, 40 clientes y unas 1.000 citas en dos meses.

## Requisitos

- .NET SDK 10 (`global.json` fija la banda 10.0.100 o superior).
- Una de estas dos opciones de SQL Server:
  - **Docker** (recomendado): `docker compose` levanta SQL Server 2022 y Mailpit.
  - **SQL Server LocalDB** (Windows, viene con Visual Studio): no necesita Docker. Es la cadena por defecto en `appsettings.Development.json`.

## Cómo correrlo

```powershell
dotnet tool restore
```

### Opción A: Docker

```powershell
Copy-Item .env.example .env     # y cambia MSSQL_SA_PASSWORD
docker compose up -d
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,14333;Database=Agendamiento;User Id=sa;Password=<tu clave del .env>;TrustServerCertificate=True" --project src/Agendamiento.Web
```

### Opción B: LocalDB

No hay que configurar nada.

### Base de datos y app

```powershell
dotnet ef database update --project src/Agendamiento.Infrastructure --startup-project src/Agendamiento.Web
dotnet run --project src/Agendamiento.Web --launch-profile https
```

En desarrollo la app aplica las migraciones y carga el seed al arrancar (`Seed:Enabled` en `appsettings.Development.json`), así que el paso de `database update` es opcional.

Usuarios del seed (contraseña de demostración en `Seed:DemoPassword` de `appsettings.Development.json`; solo existe en desarrollo):

| Correo | Rol |
|---|---|
| `admin@barberia-el-poblado.test` | Admin (ve todo el negocio) |
| `carlos@barberia-el-poblado.test` | Professional (solo su agenda) |
| `andres@barberia-el-poblado.test` | Professional |
| `valentina@barberia-el-poblado.test` | Professional |

## Pruebas

```powershell
dotnet test
```

| Proyecto | Qué prueba |
|---|---|
| `Agendamiento.Domain.Tests` | Festivos (calendarios oficiales 2025 y 2026, Pascua, Ley Emiliani), estados, política de cancelación, celular, slug, dinero, token. |
| `Agendamiento.Application.Tests` | Motor de disponibilidad (cruces, margen, descansos, jornada partida, festivos, fin del día, cambio de mes y año, aviso mínimo, “cualquier profesional”) y caso de uso de reserva. |
| `Agendamiento.IntegrationTests` | SQL Server real: concurrencia (20 reservas simultáneas → 1), SP, llaves compuestas, `CHECK`, filtro multi-negocio, festivos y seed. |

Las pruebas de integración usan **Testcontainers** (Docker) por defecto. Sin Docker, apúntalas a cualquier SQL Server; crean una base temporal y la borran al terminar:

```powershell
$env:AGENDAMIENTO_TEST_SQL = "Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test
```

## Estructura

```
src/
  Agendamiento.Domain/          entidades, reglas, objetos de valor, festivos (C# puro)
  Agendamiento.Application/     motor de disponibilidad, casos de uso, validadores, Result<T>
  Agendamiento.Infrastructure/  EF Core, Identity, SP, interceptor de auditoría, seed
  Agendamiento.Web/             Blazor Web App (login y panel básico en esta fase)
tests/
  Agendamiento.Domain.Tests/
  Agendamiento.Application.Tests/
  Agendamiento.IntegrationTests/
docs/
  propuesta-v1.md · modelo-datos.md · concurrencia.md
```
