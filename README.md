# Aman AI — Backend

Backend for **Aman AI**, an Alzheimer's / dementia care platform: a wearable device reports
location and SOS, and family caregivers watch over the patient from a web or mobile client.

.NET 10 · ASP.NET Core · PostgreSQL 17 + PostGIS · EF Core 10 · Identity + JWT · SignalR ·
Hangfire.

> Monolith organised by feature. No microservices, no repository/unit-of-work layer, no MediatR.
> Services talk to `AppDbContext` directly.

---

## 1. What is implemented

**MVP**

| Area | Endpoints |
| --- | --- |
| Auth (register, confirm email, login, refresh, logout, me, push token) | `/api/v1/auth/*` |
| Patients (CRUD + archive) | `/api/v1/patients` |
| Caregivers (list, add, remove) | `/api/v1/patients/{id}/caregivers` |
| Emergency contacts (CRUD) | `/api/v1/patients/{id}/emergency-contacts` |
| Devices (list, pair, rotate key, unpair) | `/api/v1/patients/{id}/devices/*` |
| Admin (provision devices, pairing codes, grant roles) | `/api/v1/admin/*` |
| Device ingest (locations, SOS, heartbeat, AI events) | `/api/v1/ingest/*` |
| Tracking (latest, history, trail, device health, manual point) | `/api/v1/patients/{id}/tracking/*` |
| Alerts (list, get, acknowledge, resolve) | `/api/v1/patients/{id}/alerts/*` |
| Open-alert feed for the signed-in caregiver | `/api/v1/alerts/open` |
| Real-time (SignalR) | `/hubs/tracking` |

**Post-MVP (also in this codebase)**

| Area | Endpoints |
| --- | --- |
| Safe zones + geofencing | `/api/v1/patients/{id}/safe-zones` |
| Medications + reminders + adherence log | `/api/v1/patients/{id}/medications` |
| AI caregiver chat | `/api/v1/patients/{id}/chat/sessions` |
| Nearby places (pharmacy, hospital, …) | `/api/v1/patients/{id}/places/nearby` |
| Public QR bracelet lookup | `/api/v1/public/patients/{token}` |
| Patient QR image | `/api/v1/patients/{id}/qr` |
| Notification outbox (FCM / e-mail / SMS) | Hangfire jobs |
| Health | `/health` |
| Hangfire dashboard | `/hangfire` |

---

## 2. Architecture

```
src/AmanAI.Api
├── Common/            options, exceptions, error envelope, JWT, device-key auth,
│                      access checks, pagination, rate limiting, geo math, OpenAPI filters
├── Data/              AppDbContext, design-time factory, DbSeeder
├── Domain/            entities and enums
├── Features/          one folder per feature: DTOs, validators, service, controller
├── Hubs/              TrackingHub + TrackingNotifier
└── Jobs/              Hangfire recurring jobs and the dashboard filter
```

### Request path for a location ping

```
device ──POST /ingest/locations──► IngestService
                                     │  validates the WHOLE batch, resolves the device
                                     │  from X-Device-Key, returns per-point rejections
                                     ▼
                             Channel<IngestPoint> (bounded, 10k)
                                     ▼
                             IngestWorker (batch, 2 s window, drains on shutdown)
                                     ▼
                          IngestBatchProcessor  (one transaction)
                              ├── bulk INSERT ... ON CONFLICT DO NOTHING
                              ├── upsert LastKnownLocations
                              ├── clear no-signal / battery alerts
                              ├── GeofenceService.Evaluate
                              └── commit, then SignalR "LocationUpdated"
```

SOS deliberately bypasses the channel: it is written and committed synchronously, then
notifications are queued and a 3-minute escalation job is scheduled. An SOS carries a dedup
key derived from the device id and a 30-second timestamp bucket, so a device retrying an
unacknowledged press does not page everybody twice.

### Design decisions worth knowing

- **Device auth** — `X-Device-Key` header, custom `DeviceKeyAuthenticationHandler`. Only the
  SHA-256 hash is stored, the raw key is shown once at provisioning, and **only a device in
  the `Active` state authenticates**. Unpairing rotates the key and burns outstanding pairing
  codes; pairing rotates the key again and returns the new one once.
- **Device status** — `Unpaired`, `Active` and `Maintenance` are provisioning states; going
  quiet is *derived* from `LastSeenAt` (device health reports `Offline`) instead of being
  written to `Status`. That keeps the "only `Active` authenticates" rule from locking a device
  out of the endpoint it needs to come back through.
- **Pairing** — codes are 10 characters from an unambiguous alphabet, single-use, expire after
  15 minutes, and are invalidated after 5 wrong guesses. The pair endpoint is rate limited per
  caller on top of that.
- **Tokens** — 15-minute JWT access token plus a rotating refresh token. Rotation is a single
  conditional `UPDATE ... WHERE TokenHash = x AND RevokedAt IS NULL`; zero rows affected means
  the token was reused, and the whole family is revoked.
- **Patient access** — every patient-scoped service calls `PatientAccessService`.
  Unauthorized access returns **404**, not 403, so ids cannot be probed.
- **Alert dedup** — alerts carry an optional `DedupKey`, and a **partial unique index** on
  `(PatientId, DedupKey)` for `Open`/`Acknowledged` rows enforces one live alert per key.
  Concurrent writers get the conflict, not two alerts.
- **Geofencing** — GPS accuracy is subtracted from the effective radius, and a zone only flips
  to "outside" after **two consecutive** outside readings.
- **Notifications** — `NotificationLogs` is a transactional outbox. A dispatcher job drains
  pending rows through `INotificationSender` implementations (FCM, SMTP, Twilio). Missing
  credentials mean the row is marked `Skipped`, never retried forever. SMTP and Twilio calls
  are bounded by a timeout, and provider failures are recorded on the row.
- **Retention** — daily job trims location history (30 d), resolved alerts (365 d), audit rows
  (365 d), notifications (30 d), expired refresh tokens and pairing codes.

### Conventions every endpoint follows

- **One error envelope.** Every failure is RFC 7807 `application/problem+json` with
  `status`, `title`, `detail`, `type`, a machine-readable `code`
  (`validation_failed`, `unauthorized`, `forbidden`, `not_found`, `conflict`,
  `too_many_requests`, `upstream_error`, `internal_error`) and a `traceId`. Validation errors
  add an `errors` map keyed by field. An unhandled exception returns a generic `detail` plus
  the trace id; the real exception only goes to the log.
- **One pagination envelope.** Collections return
  `{ items, total, page, pageSize, totalPages, hasNextPage }`. `page` is clamped to
  `[1, 1_000_000]` and `pageSize` to a per-endpoint maximum, so the skip offset cannot
  overflow. The tracking *trail* and *nearby places* stay plain arrays because they are
  bounded, time-ordered or external results rather than pages of rows.
- **Rate limits are per client**, never global: auth and public endpoints key on the caller's
  IP, device endpoints on the device id, authenticated endpoints on the user id. Pairing has
  its own stricter policy. A rejected request returns 429 with `Retry-After`.
- **Concurrency on PUT.** `PatientProfile`, `SafeZone`, `Medication` and `EmergencyContact`
  expose a `Version`. Send back the value you read; a mismatch returns 409, and the `Version`
  is a real concurrency token in the `UPDATE` as well.
- **Nesting.** A resource that belongs to a patient lives under the patient
  (`/patients/{patientId}/alerts/{alertId}`). `/api/v1/alerts/open` is the exception: it is
  the signed-in caregiver's cross-patient feed, not a patient resource.
- **201s carry `Location`**, ingest bodies are capped at 1 MB, and Swagger documents the
  `Bearer` and `DeviceKey` schemes plus the 400/401/403/404/409/429 responses per operation.

---

## 3. Running it

Requirements: Docker Desktop (or PostgreSQL 17 + PostGIS 3.5 and a Seq/MailHog of your choice),
and the .NET 10 SDK.

**The API refuses to start without a signing key.** `Jwt:Key` is not in any committed file;
supply it through configuration:

```bash
# local development: user-secrets (the project already has a UserSecretsId)
dotnet user-secrets --project src/AmanAI.Api set "Jwt:Key" "$(openssl rand -base64 48)"
```

or `export Jwt__Key=...` / `JWT__KEY` in `.env` for Docker. Startup fails if the key is
missing, shorter than 32 characters, or still the old committed placeholder.

```bash
# 1. infrastructure (Postgres/PostGIS, Seq, MailHog)
docker compose up -d postgres seq mailhog

# 2. apply the schema (InitialCreate and ReviewFixes are committed)
dotnet tool install --global dotnet-ef   # skip if you already have it
dotnet ef database update -p src/AmanAI.Api

# 3. run the API
dotnet run --project src/AmanAI.Api
```

- API: <http://localhost:5080>
- Swagger (Development): <http://localhost:5080/swagger>
- Hangfire: <http://localhost:5080/hangfire>
- Health: <http://localhost:5080/health>
- Seq: <http://localhost:5341>, MailHog: <http://localhost:8025>

Everything in one command:

```bash
docker compose up --build
```

The API container sets `Database__ApplyMigrations=true`, mounts a volume at
`DataProtection__KeysPath`, and reads `JWT__KEY` from `.env`.

### Seeded demo data

`Seed:Enabled` is **false in the base configuration** and only `appsettings.Development.json`
turns it on. In Development it creates:

| Thing | Value |
| --- | --- |
| Admin | `admin@amanai.local` / `Admin12345!` |
| Caregiver | `caregiver@amanai.local` / `Caregiver123!` |
| Patient | `Demo Patient` (linked to the caregiver) |
| Device serial | `AMAN-DEMO-001` |
| Device key | `demo-device-key-123456` |
| Pairing code | `123456` (only because the seed inserts it; generated codes are 10 characters) |

> Change every value before deploying, and leave `Seed:Enabled` off outside Development.

### Registration and roles

`POST /api/v1/auth/register` creates an **unconfirmed** account with **no role** and queues a
confirmation email through the notification outbox. The link points at
`{PublicSite:BaseUrl}/confirm-email?userId=…&token=…`; the front end posts it back to
`POST /api/v1/auth/confirm-email`. Sign-in is refused until the address is confirmed.

Roles are granted by invitation, never by signing up: an administrator calls
`POST /api/v1/admin/users/{userId}/roles`, and linking an existing account to a patient as a
caregiver also grants the `Caregiver` role.

---

## 4. Configuration

Copy `.env.example` to `.env` and set real values. Keys map to `appsettings.json` sections:

| Section | What it controls |
| --- | --- |
| `ConnectionStrings:Default` | PostgreSQL connection |
| `Jwt` | issuer, audience, lifetimes — **and the key, which comes from configuration only** |
| `DataProtection:KeysPath` | directory for the Data Protection key ring (mount a volume in containers) |
| `Cors:AllowedOrigins` | browser origins allowed to call the API; empty means no cross-origin access at all |
| `Ingest` | channel capacity, batch size, batch window |
| `Pairing` | code lifetime, allowed wrong guesses, code length |
| `Monitoring` | no-signal minutes, battery thresholds, retention days |
| `Chat` | OpenAI-compatible base URL, API key, model, timeout, `MaxHistoryTurns` |
| `Places` | Google Places API key, timeout |
| `Smtp` | MailKit SMTP settings, timeout (`UseStartTls` means STARTTLS is required) |
| `Twilio` | SMS account SID / token / from-number, timeout |
| `Fcm` | path to the Firebase service-account JSON |
| `PublicSite:BaseUrl` | base URL encoded into the patient QR and the confirmation link |
| `Hangfire:Enabled` | start the job server (jobs still enqueue when false) |
| `Database` | `ApplyMigrations` / `EnsureCreated` on boot |
| `Seed` | demo data toggle and credentials |

If `Chat:BaseUrl` is empty the assistant answers with a short built-in fallback, so the
feature never hard-fails in development. Only the system prompt plus the last
`Chat:MaxHistoryTurns` turns are sent to the model.

---

## 5. API quick reference

Auth header: `Authorization: Bearer <accessToken>`. Device header: `X-Device-Key: <key>`.

```http
POST /api/v1/auth/register
{ "fullName": "Nour", "email": "nour@example.com", "password": "Password123" }
→ 201 { "userId": "...", "email": "...", "emailConfirmationRequired": true }

POST /api/v1/auth/confirm-email
{ "userId": "...", "token": "..." }

POST /api/v1/auth/login
{ "email": "caregiver@amanai.local", "password": "Caregiver123!" }

GET  /api/v1/patients?page=1&pageSize=20
GET  /api/v1/patients/{id}/tracking/latest
GET  /api/v1/patients/{id}/tracking/history?from=2026-01-01T00:00:00Z&page=1&pageSize=200
GET  /api/v1/alerts/open?page=1&pageSize=20
GET  /api/v1/patients/{id}/alerts/{alertId}
POST /api/v1/patients/{id}/alerts/{alertId}/acknowledge
{ "note": "Called the patient, she is fine." }
POST /api/v1/patients/{id}/alerts/{alertId}/resolve
{ "notes": "False alarm.", "isFalseAlarm": true }

PUT  /api/v1/patients/{id}
{ "fullName": "Demo Patient", "version": 3, ... }   // stale version → 409

POST /api/v1/patients/{id}/devices/pair
{ "serialNumber": "AMAN-DEMO-001", "pairingCode": "K7M2QW9XRT" }
→ 200 { "device": { ... }, "apiKey": "shown once, rotated by this call" }
```

Device side:

```http
POST /api/v1/ingest/locations
X-Device-Key: demo-device-key-123456
{
  "points": [
    { "lat": 30.0444, "lng": 31.2357, "accuracy": 12.5,
      "battery": 88, "speed": 0.4, "timestamp": "2026-01-01T10:00:00Z" }
  ]
}
→ 202 { "accepted": 1 }
→ 202 { "accepted": 1, "rejected": [ { "index": 1, "reason": "timestamp_too_old" } ] }
```

The device id is not in the body: the `X-Device-Key` header identifies the device. A batch
accepts up to 500 points (1 MB body), timestamps must be within the last 7 days and at most 5
minutes in the future, and the response names every dropped point by index with a reason
(`timestamp_in_future`, `timestamp_too_old`, `duplicate_timestamp`, `queue_full`).

```http
POST /api/v1/ingest/sos
{ "lat": 30.0444, "lng": 31.2357, "accuracy": 8, "battery": 55,
  "timestamp": "2026-01-01T10:05:00Z", "message": "Pressed the button" }
```

The SOS timestamp uses the same 7-day / 5-minute window, and a repeat of the same press within
30 seconds returns the original alert id instead of creating a second one.

### SignalR

Connect to `/hubs/tracking` with `access_token` in the query string (browsers cannot set
headers on WebSocket upgrades). The hub auto-joins every patient the caller is a caregiver
for. Server events: `LocationUpdated`, `AlertRaised`, `AlertAcknowledged`, `AlertResolved`,
`DeviceStatusChanged`, `MedicationReminder`. Client methods: `JoinPatient`, `LeavePatient`.

---

## 6. Data model (short version)

- `AppUser`, `RefreshToken`, `PushToken` — identity.
- `PatientProfile` — includes the QR hash + encrypted token, the patient time zone, `Version`.
- `CaregiverLink` — many-to-many with `Relation`, `IsPrimary`, `CanManage`.
- `EmergencyContact` — ordered by `Priority`, `NotifyOnSos` gates SMS on SOS, `Version`.
- `Device`, `DevicePairingCode` (`FailedAttempts`), `LocationPoint` (long identity),
  `LastKnownLocation`.
- `SafeZone` + `SafeZoneStatus` — geofence state and hysteresis counter, `Version`.
- `Alert` + `NotificationLog` — alerts (with the dedup unique index) and the notification outbox.
- `Medication` (`Version`), `Reminder`, `MedicationLog` — schedule and adherence.
- `ChatSession`, `ChatMessage` — caregiver assistant history.
- `AuditLog` — who did what to which entity, including caregiver add/remove.

Spatial columns are `geography (point)` with SRID 4326 and GIST indexes. `Point.X` is
longitude, `Point.Y` is latitude.

---

## 7. Background jobs

| Job | Schedule | Purpose |
| --- | --- | --- |
| `NoSignalJob` | every minute | flags silent devices, raises one deduped `NoSignal` alert |
| `MedicationReminderJob` | every minute | materialises due doses, notifies caregivers |
| `MedicationMissedJob` | every 15 minutes | marks unconfirmed doses `Missed`, raises alerts |
| `NotificationDispatcherJob` | every 2 minutes | drains the notification outbox |
| `RetentionJob` | 03:30 UTC | trims old locations, alerts, audits, tokens |
| `SosEscalationJob` | 3 minutes after an SOS | SMSes contacts if nobody acknowledged |

---

## 8. Tests

```bash
dotnet test tests/AmanAI.UnitTests
dotnet test tests/AmanAI.IntegrationTests   # needs Docker for the PostGIS test container
```

CI runs both on every push and pull request (`.github/workflows/ci.yml`). Unit tests cover geo
maths, JWT/refresh hashing, device-key hashing, QR protection and the validators. Integration
tests boot the real API against a throwaway `postgis/postgis:17-3.5` container and exercise
auth, patients, ingest and the public QR endpoints.

Formatting: `.editorconfig` is the single source of style and formatter rules
(`dotnet format` reads it).

---

## 9. Production checklist

- [x] The JWT key comes from configuration, and the old committed placeholder is rejected.
- [x] `Seed:Enabled` is off by default and only Development turns it on.
- [x] Data Protection keys persist to `DataProtection:KeysPath`, so QR ciphers survive a
      restart; mount a volume there.
- [x] Use migrations (`Database:ApplyMigrations=true`) instead of `EnsureCreated`, and the
      process now fails fast if the migration or seed step throws.
      Note: `EnsureCreated` does not work with this model — the PostGIS extension puts
      `spatial_ref_sys` in `public`, so EF Core sees existing tables and skips schema creation.
- [ ] Replace the database password and every seeded credential.
- [ ] Put the API behind HTTPS, set `Cors:AllowedOrigins` explicitly, and leave it empty if
      no browser origin needs access.
- [ ] Configure FCM, SMTP and Twilio; verify a real SOS end to end. Registration needs SMTP,
      because the confirmation mail goes through the outbox.
- [ ] Back up PostgreSQL, back up the Data Protection key ring, and monitor the Hangfire
      dashboard.
