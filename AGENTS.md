# AGENTS.md

Aman AI backend: one ASP.NET Core 10 monolith (`src/AmanAI.Api`), PostgreSQL 17 + PostGIS,
EF Core 10, Identity/JWT, SignalR, Hangfire.

**`README.md` is accurate and detailed** — endpoints, config keys, data model, jobs, seeded
credentials, the error envelope and the pagination convention. Read it first. This file only
records what it does not say, or what it says in a way that is easy to get wrong.

## Commands

Run from the repo root.

```powershell
dotnet build AmanAI.sln
dotnet run --project src/AmanAI.Api -- --Database:ApplyMigrations=true
dotnet test tests/AmanAI.UnitTests
dotnet test tests/AmanAI.IntegrationTests            # needs Docker running
dotnet test tests/AmanAI.UnitTests --filter FullyQualifiedName~GeoMath
```

```powershell
docker compose up -d postgres seq mailhog            # infra only, never `up` bare
```

- API: `http://localhost:5080` (the `http` launch profile is the default).
- `docker compose up` with no service names also builds the `api` image — pointless while
  debugging and slow. Name the services.

## Environment traps

**The API will not start without `Jwt:Key`.** There is no key in `appsettings.json` on purpose.
Set it once per machine:

```powershell
dotnet user-secrets --project src/AmanAI.Api set "Jwt:Key" "<at least 32 random characters>"
```

Startup also refuses the old committed placeholder
(`dev-only-change-me-amanai-jwt-signing-key-2026`), so a stale local `appsettings` override
fails loudly instead of signing tokens with a public string.

**Two .NET SDKs on this machine.** `C:\Program Files\dotnet` has SDK 9.0.321;
`C:\Users\abdal\.dotnet` has 10.0.404. `dotnet ef` shells out to the first `dotnet` on
PATH and dies with `NETSDK1045: does not support targeting .NET 10.0`. Prefix it:

```powershell
$env:PATH = "C:\Users\abdal\.dotnet;$env:PATH"
```

The `dotnet-ef` tool is also 9.0.8 against an EF Core 10 runtime — works, but warns.

**`Database:EnsureCreated` cannot work here.** The PostGIS extension puts `spatial_ref_sys`,
`geometry_columns` and `geography_columns` into `public`; EF Core's `EnsureCreated` skips
schema creation when *any* table already exists, then the seeder fails on
`relation "AspNetRoles" does not exist`. Always use migrations:
`--Database:ApplyMigrations=true`. The migrations are committed in `src/AmanAI.Api/Data/Migrations`.

**Never project `Point.X` / `Point.Y` inside an EF `Select`.** Npgsql translates them to
`ST_X` / `ST_Y`, and PostGIS defines those only for `geometry`, not `geography` → runtime
500 `42883: function st_y(geography) does not exist`. Materialise first, then read the
coordinates in memory. This previously broke tracking history/trail, the safe-zone list and
the geofence engine. See `TrackingService.ToHistoryDto` and `SafeZonesService.ListAsync`.

**`Database` flags default to `false`, and `Seed:Enabled` now defaults to `false` too.** A
plain `dotnet run` boots against an empty schema and login returns 401. Seeding only runs when
`ApplyMigrations` or `EnsureCreated` is true, and only `appsettings.Development.json` turns it
on. Asking for migrations makes a bootstrap failure fatal on purpose: the process exits
instead of serving traffic against a half-built schema.

**Data Protection keys are written to `DataProtection:KeysPath`.** Default is
`data-protection-keys/` under the app directory; in a container point it at a mounted volume,
otherwise every restart invalidates the stored patient QR ciphers.

**Hangfire connects during startup.** `RegisterRecurringJobs()` runs before `app.Run()`, so
the API will not boot without a reachable database (unless `Hangfire:Enabled=false`).

## Architecture rules

These are deliberate; do not "improve" them.

- Monolith by feature: `src/AmanAI.Api/Features/<Feature>/` holds DTOs, validators, service,
  controller. Add new endpoints as a new folder, not by growing `Common/`.
- No MediatR, no repository or unit-of-work layer. Services take `AppDbContext` directly.
- Every patient-scoped service calls `PatientAccessService` first. Unauthorized access
  returns **404, not 403**, so ids cannot be probed. Keep it that way.
- Device endpoints authenticate with `X-Device-Key` (`DeviceKeyAuthenticationHandler`), not
  JWT. Only the SHA-256 hash is stored, and only `DeviceStatus.Active` devices authenticate.
  Because of that, silence is **never written to `Status`** — it is derived from `LastSeenAt`
  in the device-health response. Writing `Offline` to `Status` would lock a device out of the
  endpoint that brings it back.
- Location pings go through a bounded `Channel<T>` + `IngestWorker` batch, one transaction per
  batch. SOS deliberately bypasses it and is written synchronously — do not make SOS
  asynchronous.
- Notifications are written to `NotificationLogs` (outbox) and drained by
  `NotificationDispatcherJob`. Never send FCM/SMTP/SMS inline from a request.
- Rate limiter policies: `auth`, `ingest`, `public`, `chat`, `api`, `pair` — all partitioned
  per client (IP, device id or user id). Never add a global bucket. Authorization policies:
  `Admin`, `Caregiver`.
- Every failure goes through `GlobalExceptionHandler` / `ApiError`: RFC 7807 with a `code` and
  a `traceId`. Do not hand-build error bodies, and do not put an unexpected exception's
  message in `Detail`.
- Collections return `PagedResult<T>` and normalise `page`/`pageSize` through
  `PagedResult<T>.Normalize`; never compute `Skip` by hand.
- Mutating `PatientProfile`, `SafeZone`, `Medication` or `EmergencyContact` bumps `Version`,
  which is a real concurrency token. A PUT without a matching version returns 409.

## Data and spatial conventions

- Spatial columns are `geography (point)`, SRID 4326, GIST indexed. **`Point.X` is longitude,
  `Point.Y` is latitude.**
- Entities derive from `Entity`, which assigns `Guid.CreateVersion7()`. `LocationPoint.Id` is
  the one exception: a `long` identity column.
- Alert dedup keys: `nosignal:{deviceId}`, `lowbattery:{deviceId}`, `fall:{deviceId}`,
  `geofence:{safeZoneId}`, `medication:{logId}`, `sos:{deviceId}:{30sBucket}`. A partial unique
  index on `(PatientId, DedupKey)` for `Open`/`Acknowledged` rows enforces one live alert per
  key; the service catches the unique violation rather than pre-checking.
- Geofencing subtracts GPS accuracy from the radius and requires **two consecutive** outside
  readings before flipping state. Preserve the hysteresis.

## Changing the schema

```powershell
dotnet ef migrations add <Name> -p src/AmanAI.Api -o Data/Migrations
```

`-o Data/Migrations` is required — the default is `Migrations/`, which would leave you with
two migration folders and a broken model snapshot.

## Testing notes

- Unit tests need nothing and are fast.
- Integration tests spin up a real `postgis/postgis:17-3.5` Testcontainer, so Docker must be
  running; they are slow.
- Seeded demo data: `admin@amanai.local` / `Admin12345!`, caregiver
  `caregiver@amanai.local` / `Caregiver123!`, device `AMAN-DEMO-001` /
  `demo-device-key-123456`.
- CI (`.github/workflows/ci.yml`) runs `dotnet build` and both test projects on every push
  and pull request.

## Repo state

- This repository is a normal git repository with a `main` branch and full history; commit and
  branch as usual.
- CI is in `.github/workflows/ci.yml`. Style and formatting rules live in `.editorconfig`
  (`dotnet format` uses it). There is still no `.vscode/` directory.
- Swagger UI is Development-only. The Hangfire dashboard admits `Admin` users in any
  environment, plus loopback requests in Development.
