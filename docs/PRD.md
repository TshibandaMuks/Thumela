# Webhook Delivery Service PRD

Dec 22, 2026 · @Emmanuel

The Webhook Delivery Service accepts events from an application and delivers them reliably to other systems over HTTP. Its central promise is that an accepted event is never silently lost: it is delivered, or it ends up in a visible dead state that can be replayed.

## Problem and goals

Applications need to tell other systems when something happens, such as an order being paid. A direct HTTP call from the application is fragile: the receiver may be down, slow or unable to tell a genuine message from a fake one, and a crash mid-call loses the message.

This service takes over that job. The sending application makes one fast API call, and the service handles delivery, retries, signing, history and replay.

**Users**

- **Sender:** a developer whose application publishes events through the API.
- **Receiver:** a developer whose system accepts the webhooks and verifies them.
- **Operator:** the person who runs the service, investigates failures and replays deliveries.

**Out of scope for version 1**

- Guaranteed ordering, because one failed event would block every event behind it.
- Exactly-once delivery, which HTTP cannot guarantee. Receivers ignore repeats using the event ID.
- Payload transformation, billing, self-service sign-up and live hosting.
- Kafka, RabbitMQ and microservices. PostgreSQL is enough as the queue at the target load.

## Business requirements

| ID | Requirement | How it is measured |
| --- | --- | --- |
| BR-1 | No accepted event is silently lost | Every event’s deliveries end as succeeded, dead or cancelled; none stay stuck |
| BR-2 | Senders are never slowed down by receivers | Accepting an event does not wait for any delivery |
| BR-3 | Short receiver outages need no human action | A receiver that recovers within 24 hours still gets its events |
| BR-4 | Receivers can trust each message | Every request is signed, and a tampered body fails verification |
| BR-5 | Failures can be explained and fixed | An operator can find why a delivery failed and replay it in under 2 minutes |
| BR-6 | One bad receiver does not harm others | Healthy receivers still meet the latency target while another receiver times out |
| BR-7 | Customers cannot see each other’s data | Automated tests prove isolation on every endpoint |
| BR-8 | Releases are routine and reversible | Any release can be rolled back in under 10 minutes |

BR-8 applies once the service is hosted.

## Constraints and assumptions

**Constraints**

- **Runtime:** .NET 10, the long-term support release, [supported until 14 November 2028](https://dotnet.microsoft.com/en-us/platform/support/policy). .NET 11 is newer, but its support ends on the same date, so upgrading now gains no support time.
- **Database:** PostgreSQL is the only required infrastructure. It stores the data and acts as the queue.
- **Repository:** a public GitHub repository, so employers can read the code and see the pipeline run.
- **Hosting:** none in version 1. The service runs locally with Docker Compose, and stays ready to deploy.
- **Team:** one developer, so every extra moving part must justify its upkeep.
- **Packaging:** one container image, published to GitHub’s container registry.
- **Secrets:** never in source control, container images or logs.
- **Privacy:** payloads may hold personal information, so POPIA (South Africa’s data protection law) applies. Store the minimum, delete on schedule and restrict access.

**Assumptions**

- Receivers expose a public HTTPS URL and answer within 10 seconds.
- Receivers accept occasional duplicates and events arriving out of order.
- Load stays below 100 events per second in version 1.

## Functional requirements

Version 1 is complete when every requirement in the first four tables is met. The last table can follow later.

### Applications and endpoints

An **application** is one sending system. It owns its API keys, endpoints and events.

| ID | Requirement |
| --- | --- |
| FR-1 | An operator can create an application and issue or revoke its API keys. A key is shown once and stored only as a hash |
| FR-2 | A sender can create, list, update, disable and delete endpoints. Deleting is a soft delete, so history survives |
| FR-3 | An endpoint subscribes to one or more event types, such as `order.paid` |
| FR-4 | Each endpoint has its own signing secret, which can be rotated with a 24-hour overlap where both secrets work |
| FR-5 | A sender can send a test event to one endpoint |

### Accepting events

| ID | Requirement |
| --- | --- |
| FR-6 | `POST /v1/events` validates the event, saves it with one delivery per matching endpoint in a single transaction, then returns `202 Accepted` |
| FR-7 | An `Idempotency-Key` header makes repeats safe: the same key and body returns the original event, and a different body returns `409 Conflict` |
| FR-8 | A payload above 256 KB is rejected with `413` |
| FR-9 | An event with no matching endpoint is still stored and accepted |

### Delivering events

| ID | Requirement |
| --- | --- |
| FR-10 | A background worker sends each due delivery as a signed HTTPS POST |
| FR-11 | Any 2xx response is a success. Every other response, timeout or network error is a failure |
| FR-12 | Failures are retried up to 8 attempts over about 24 hours, then the delivery is marked dead |
| FR-13 | Two workers never hold a claim on the same delivery at the same time, and a crashed worker’s claims expire after 2 minutes |
| FR-14 | A `410 Gone` response disables the endpoint and cancels its pending deliveries |
| FR-15 | Redirects are not followed, because they could lead to an unsafe address |

### Investigating and replaying

| ID | Requirement |
| --- | --- |
| FR-16 | Every attempt records its time, duration, status code, error and the first 1 KB of the response |
| FR-17 | Deliveries can be filtered by endpoint, status, event type and date, with pagination |
| FR-18 | A failed or dead delivery can be replayed. A replay is a new delivery with the same event ID, so the original history is kept |
| FR-19 | Issuing keys, rotating secrets, disabling endpoints and replaying are written to an audit log |

### After version 1

| ID | Requirement |
| --- | --- |
| FR-20 | A React dashboard shows endpoints, deliveries and attempts, with a replay button |
| FR-21 | An endpoint that fails every delivery for 5 days is disabled and its owner notified |
| FR-22 | All dead deliveries for an endpoint in a date range can be replayed at once |
| FR-23 | Each endpoint can have its own rate limit |

## Non-functional requirements

These are starting targets for one API instance and one worker. A local load test in phase 4 confirms or corrects NFR-1 to NFR-3. Availability (NFR-4) and disaster recovery (NFR-6) can only be met once the service is hosted.

| ID | Area | Target |
| --- | --- | --- |
| NFR-1 | API speed | 95% of event submissions finish within 100 ms at 100 events per second |
| NFR-2 | Delivery speed | 95% of first attempts start within 5 seconds of acceptance |
| NFR-3 | Throughput | One worker sustains 50 deliveries per second across 10 or more endpoints that answer in 200 ms |
| NFR-4 | Availability | The API is available 99.5% of each month |
| NFR-5 | Crash recovery | A killed worker’s deliveries are picked up within 3 minutes |
| NFR-6 | Disaster recovery | At most 5 minutes of data lost and 1 hour to restore, proven by a restore drill each quarter |
| NFR-7 | Scaling | API and worker instances can be added without code changes |
| NFR-8 | Isolation | One endpoint uses at most 5 of the 20 slots in a worker batch |
| NFR-9 | Shutdown | On a stop signal, the worker stops claiming and finishes in-flight requests within 15 seconds |
| NFR-10 | Retention | Payloads are deleted after 30 days, and attempt history after 90 days |
| NFR-11 | Maintainability | Warnings fail the build, and the delivery rules have at least 80% branch coverage |

BR-1 covers application crashes. Losing the database itself is covered by NFR-6, so up to 5 minutes of accepted events could be lost in that case.

### Security

| ID | Requirement |
| --- | --- |
| SEC-1 | All traffic uses HTTPS. Plain HTTP receivers are allowed only in development |
| SEC-2 | Every request needs an API key, and every query is limited to that key’s application |
| SEC-3 | Signing secrets are encrypted in the database, with the encryption key held outside it |
| SEC-4 | The worker refuses private, loopback, link-local and cloud metadata addresses. It checks the resolved IP when connecting, since a DNS name can change after registration |
| SEC-5 | Submissions are rate limited per application, returning `429` with `Retry-After` |
| SEC-6 | Payloads, secrets, API keys and authorisation headers never appear in logs |
| SEC-7 | The container runs as a non-root user, and the application’s database user cannot change the schema |
| SEC-8 | Every pull request is scanned for vulnerable packages and leaked secrets |

SEC-4 prevents server-side request forgery (SSRF), where someone registers an internal address and uses this service to reach a private network.

## Architecture

The API and the worker never call each other. They meet only at the database, so either can crash or restart without losing an event.

*Diagram: The database sits between accepting and delivering (Architecture · 2 roles, 1 database, 5 steps)*

+ Webhook Delivery Service
  + API role · Checks the key, validates the event, · answers 202 once it is saved
  + PostgreSQL · Events, deliveries and attempts; · the deliveries table is the queue
  + Worker role · Claims due deliveries, signs, sends, · and schedules the next retry
+ Sender · Your application · publishes events
+ Dashboard · View failures, · replay deliveries
+ Receiver · Verifies signature, · ignores repeats
+ Sender → API role: 1. publish
+ Dashboard → API role
+ API role → PostgreSQL: 2. save event
+ PostgreSQL → Worker role: 3. claim due
+ Worker role → PostgreSQL: 5. record result
+ Worker role → Receiver: 4. send

Both roles ship in one container image, and configuration decides which role an instance plays. They start together in one process and can be split later so each scales separately. The trade-off of using PostgreSQL as the queue is lower peak throughput than a message broker, in exchange for one less system to run and a single transaction covering both the event and its deliveries.

## Data, API and delivery rules

### Tables

| Table | Holds | Key rules |
| --- | --- | --- |
| `applications` | Sending systems | Owns everything below |
| `api_keys` | Key hash, prefix, expiry, revoked date | Unique hash |
| `endpoints` | URL, encrypted secrets, event types, status | Soft deleted |
| `events` | Type, payload, idempotency key, created date | Unique on application and idempotency key |
| `deliveries` | Status, attempt count, next attempt time, optional `replay_of` | Unique on event and endpoint, except for replays |
| `attempts` | Status code, duration, error, response extract | Unique on delivery and attempt number |
| `audit_log` | Who did what, and when | Insert only |

A delivery is `pending`, `succeeded`, `dead` or `cancelled`. A partial index on `next_attempt_at` for pending rows keeps the queue query fast as history grows.

### API

| Method and path | Purpose |
| --- | --- |
| `POST /v1/events` | Publish an event |
| `GET /v1/events/{id}` | View an event and its deliveries |
| `POST /v1/endpoints` | Register an endpoint |
| `GET /v1/endpoints` | List endpoints |
| `PATCH /v1/endpoints/{id}` | Change or disable an endpoint |
| `DELETE /v1/endpoints/{id}` | Soft delete an endpoint |
| `POST /v1/endpoints/{id}/rotate-secret` | Start a secret rotation |
| `POST /v1/endpoints/{id}/test` | Send a test event |
| `GET /v1/deliveries` | Search deliveries |
| `POST /v1/deliveries/{id}/replay` | Replay a delivery |
| `POST /admin/v1/applications` | Create an application (operator only) |
| `POST /admin/v1/applications/{id}/keys` | Issue an API key (operator only) |
| `DELETE /admin/v1/keys/{id}` | Revoke an API key (operator only) |

Errors use Problem Details, the standard JSON error format built into ASP.NET Core. The API is described by a generated OpenAPI document, and a breaking change needs a new version prefix.

### Claiming deliveries

```sql
update deliveries
set attempt_count = attempt_count + 1,
    next_attempt_at = now() + interval '2 minutes'
where id in (
  select id from deliveries
  where status = 'pending'
    and next_attempt_at <= now()
    and attempt_count < 8
  order by next_attempt_at
  limit 20
  for update skip locked
)
returning *;
```

- `skip locked` lets workers pass over rows that another worker is claiming.
- The 2 minutes act as a lease, or temporary claim. If the worker dies, the row becomes due again.
- A result is saved only if `attempt_count` still matches the claimed value, so a slow worker cannot overwrite a newer attempt.
- A sweep marks overdue rows that have used all 8 attempts as dead. This covers a crash during the last attempt.
- The version above is the base query. The limit of 5 per endpoint (NFR-8) is added on top of it.

### Retry schedule

The first attempt is immediate. The waits between attempts are 30 seconds, 2 minutes, 10 minutes, 1 hour, 3 hours, 8 hours and 12 hours, about 24 hours in total. Each wait varies randomly by up to 20%, so a recovering receiver is not hit by everything at once.

### Signing

Requests follow the [Standard Webhooks](https://www.standardwebhooks.com) convention, so receivers can use existing libraries:

- `webhook-id`: the event ID, which stays the same across retries and replays.
- `webhook-timestamp`: when this attempt was sent. Receivers should reject anything older than 5 minutes.
- `webhook-signature`: an HMAC-SHA256 hash of the ID, timestamp and body, made with the endpoint’s secret. During a rotation it carries two signatures.

The signature must cover the exact bytes sent, because PostgreSQL’s `jsonb` type can reorder keys.

## Solution structure

Three production projects are enough. `Core` references no other project, which keeps the delivery rules testable without a database or web server.

```text
Thumela/
├── .github/
│   ├── workflows/
│   │   ├── ci.yml
│   │   └── cd.yml
│   └── dependabot.yml
├── docs/
│   ├── decisions/
│   ├── PRD.md
│   └── runbook.md
├── src/
│   ├── Thumela.Api/
│   │   ├── Endpoints/
│   │   ├── Auth/
│   │   ├── Program.cs
│   │   ├── appsettings.json
│   │   ├── appsettings.Development.json
│   │   └── appsettings.Production.json
│   ├── Thumela.Core/
│   │   ├── Events/
│   │   ├── Endpoints/
│   │   └── Deliveries/
│   └── Thumela.Infrastructure/
│       ├── Persistence/
│       │   └── Migrations/
│       ├── Delivery/
│       └── Security/
├── tests/
│   ├── Thumela.UnitTests/
│   ├── Thumela.IntegrationTests/
│   └── FakeReceiver/
│       └── Dockerfile
├── .dockerignore
├── .editorconfig
├── .env.example
├── .gitignore
├── compose.yml
├── Directory.Build.props
├── Directory.Packages.props
├── Dockerfile
├── global.json
├── README.md
└── Thumela.slnx
```

| .NET file or type | Spring equivalent | Purpose |
| --- | --- | --- |
| `Thumela.slnx` | Parent `pom.xml` with modules | Groups the projects |
| `.csproj` | Module `pom.xml` | One project’s dependencies |
| `Directory.Packages.props` | `dependencyManagement` | One place for package versions |
| `Directory.Build.props` | Shared parent properties | Nullable checks, warnings as errors |
| `global.json` | Maven wrapper or toolchain | Pins the SDK version |
| `Program.cs` | `@SpringBootApplication` and `@Configuration` classes | Start-up and dependency wiring |
| `BackgroundService` | A long-running worker bean | The delivery worker |
| EF Core migrations | Flyway | Versioned schema changes |

## Configuration and secrets

**Decision: use `appsettings.{Environment}.json`, not YAML.** These are the direct equivalent of `application-{profile}.yml`, and ASP.NET Core loads them automatically. YAML needs a third-party package and departs from what .NET developers and tools expect. YAML stays for Compose and CI/CD files.

`ASPNETCORE_ENVIRONMENT` selects the environment, as `SPRING_PROFILES_ACTIVE` does in Spring. Unlike Spring, only one environment is active at a time.

### Load order

Later sources override earlier ones ([Microsoft’s configuration guide](https://learn.microsoft.com/aspnet/core/fundamentals/configuration)):

1. `appsettings.json`: safe defaults shared by every environment
2. `appsettings.{Environment}.json`: non-secret differences
3. User secrets: a developer’s local secrets, stored outside the repository and loaded only in Development
4. Environment variables: secrets and host-specific values
5. Command-line arguments

### appsettings.json

```json
{
  "Api": {
    "Enabled": true,
    "MaxPayloadBytes": 262144,
    "RequestsPerMinute": 6000
  },
  "Worker": {
    "Enabled": true,
    "BatchSize": 20,
    "PollIntervalSeconds": 1
  },
  "Delivery": {
    "TimeoutSeconds": 10,
    "LeaseSeconds": 120,
    "MaxPerEndpoint": 5,
    "RetryDelaysSeconds": [30, 120, 600, 3600, 10800, 28800, 43200],
    "AllowPrivateNetworks": false
  },
  "Retention": {
    "PayloadDays": 30,
    "AttemptDays": 90
  },
  "Serilog": {
    "MinimumLevel": {
      "Default": "Information",
      "Override": {
        "Microsoft.AspNetCore": "Warning",
        "Microsoft.EntityFrameworkCore": "Warning",
        "System.Net.Http.HttpClient": "Warning"
      }
    }
  }
}
```

The maximum number of attempts is one more than the number of retry delays, so the two settings cannot disagree. .NET merges arrays item by item, so a shorter list in an environment file keeps the leftover items from the base file. Define each array in one place only.

### appsettings.Development.json

```json
{
  "Delivery": {
    "AllowPrivateNetworks": true
  },
  "Serilog": {
    "MinimumLevel": {
      "Default": "Debug"
    },
    "WriteTo": [
      { "Name": "Console" }
    ]
  }
}
```

### Environment variables

A double underscore separates nested keys, so `Worker__Enabled` sets `Worker:Enabled`. `.env.example` lists every variable with placeholder values.

| Variable | Secret | Purpose |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | No | `Development`, `Staging` or `Production` |
| `ConnectionStrings__Default` | Yes | PostgreSQL connection |
| `Security__EncryptionKey` | Yes | Encrypts signing secrets |
| `Security__AdminApiKey` | Yes | Protects the operator endpoints |
| `Api__Enabled` | No | Turns the API role on or off |
| `Worker__Enabled` | No | Turns the worker role on or off |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | No | Where traces and metrics are sent |

`.env` holds the local values and is listed in `.gitignore` before the first push. Only `.env.example` is committed. Git history keeps a secret even after the file is deleted, so any secret that is pushed must be replaced, not just removed.

### Fail at start-up, not at 2 a.m.

Each section binds to a typed class, like `@ConfigurationProperties` with `@Validated`. A missing or invalid value stops the application from starting:

```csharp
builder.Services
    .AddOptions<DeliveryOptions>()
    .BindConfiguration("Delivery")
    .ValidateDataAnnotations()
    .ValidateOnStart();
```

## Logging and monitoring

**Decision: use Serilog.** Application code logs through .NET’s built-in `ILogger<T>`, as Java code uses SLF4J. Serilog does the writing, as Logback does, and the `Serilog` section of `appsettings` replaces `logback.xml`.

| Logback | Serilog |
| --- | --- |
| Appender | Sink, listed under `WriteTo` |
| Encoder or pattern | Formatter or output template |
| Logger level by package | `MinimumLevel.Override` by namespace |
| MDC | `LogContext` |
| `logback-spring.xml` profiles | `appsettings.{Environment}.json` |

### appsettings.Production.json

```json
{
  "Serilog": {
    "WriteTo": [
      {
        "Name": "Console",
        "Args": {
          "formatter": "Serilog.Formatting.Compact.RenderedCompactJsonFormatter, Serilog.Formatting.Compact"
        }
      }
    ]
  }
}
```

Containers write JSON to standard output and the hosting platform collects it, so there are no log files to rotate or fill a disk.

### Program.cs

```csharp
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

var app = builder.Build();
app.UseSerilogRequestLogging();
```

### Logging rules

- Every line carries a trace ID. Delivery lines also carry `EventId`, `DeliveryId`, `EndpointId` and `Attempt`.
- Use message templates, not string interpolation, so each value stays searchable: `logger.LogWarning("Delivery {DeliveryId} failed with {StatusCode}", id, status)`.
- A failed attempt is a warning, because receivers failing is normal. An error means this service is at fault.
- SEC-6 applies: no payloads, secrets or keys.

### Metrics and tracing

OpenTelemetry, a vendor-neutral standard, exports both. It plays the role of Micrometer in Spring.

| Alert | Fires when | Why it matters |
| --- | --- | --- |
| Queue is falling behind | The oldest due delivery is over 60 seconds late for 5 minutes | Workers are down or overloaded |
| Nothing is being delivered | No attempts for 5 minutes while deliveries are due | The worker has stalled |
| API errors | Over 1% of requests return 5xx for 5 minutes | Senders cannot publish |
| Dead deliveries jump | Over 5% of finished deliveries are dead in an hour | A receiver, or our signing, is broken |
| Database storage | Over 80% full | A full database stops everything |

The metrics behind these alerts are built and checked locally. The alerts themselves go live with hosting.

### Health checks

- `/health/live` confirms the process is running and checks nothing else. If it checked the database, a database outage would restart every instance for no benefit.
- `/health/ready` checks the database. Traffic stops until it passes.

## CI/CD and deployment

Every pull request is built and tested by GitHub Actions. Merging to `main` publishes a container image to GitHub’s container registry, ready to deploy when a host is chosen.

### .github/workflows/ci.yml

```yaml
name: ci

on:
  pull_request:
  workflow_call:

permissions:
  contents: read

jobs:
  build-test:
    runs-on: ubuntu-latest
    timeout-minutes: 15
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          global-json-file: global.json
      - run: dotnet restore --locked-mode
      - run: dotnet format --no-restore --verify-no-changes
      - run: dotnet build --no-restore -c Release
      - run: dotnet test --no-build -c Release
```

`--locked-mode` needs committed `packages.lock.json` files, enabled in `Directory.Build.props`. NuGet’s audit reports vulnerable packages during restore, and warnings as errors turns those reports into failures. Secret scanning is switched on in the repository settings.

### .github/workflows/cd.yml

```yaml
name: cd

on:
  push:
    branches: [main]

permissions:
  contents: read

env:
  IMAGE: ghcr.io/tshibandamuks/thumela:${{ github.sha }}

jobs:
  ci:
    uses: ./.github/workflows/ci.yml

  image:
    needs: ci
    runs-on: ubuntu-latest
    permissions:
      contents: read
      packages: write
    steps:
      - uses: actions/checkout@v4
      - uses: docker/login-action@v3
        with:
          registry: ghcr.io
          username: ${{ github.actor }}
          password: ${{ secrets.GITHUB_TOKEN }}
      - uses: docker/build-push-action@v6
        with:
          context: .
          push: true
          tags: ${{ env.IMAGE }}
```

Choosing a host adds a staging job, a production job and the scripts they need. Each would deploy this same image, with a manual approval before production.

A public repository also keeps that approval step available: on GitHub Free, Pro and Team plans, [required reviewers work only in public repositories](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments).

### Dockerfile

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY . .
RUN dotnet publish src/Thumela.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Thumela.Api.dll"]
```

The first stage compiles the code, and the second contains only the runtime and the result. `$APP_UID` is the non-root user built into Microsoft’s images.

### compose.yml

Compose is the main way to run the project. After copying `.env.example` to `.env`, `docker compose up --build` builds and starts the service, PostgreSQL and the fake receiver together.

```yaml
services:
  db:
    image: postgres:17
    environment:
      POSTGRES_DB: webhooks
      POSTGRES_USER: webhooks
      POSTGRES_PASSWORD: ${DB_PASSWORD}
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U webhooks"]
      interval: 2s
      retries: 15
    volumes:
      - db-data:/var/lib/postgresql/data

  fake-receiver:
    build:
      context: .
      dockerfile: tests/FakeReceiver/Dockerfile

  app:
    build: .
    depends_on:
      db:
        condition: service_healthy
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ConnectionStrings__Default: Host=db;Database=webhooks;Username=webhooks;Password=${DB_PASSWORD}
      Security__EncryptionKey: ${ENCRYPTION_KEY}
      Security__AdminApiKey: ${ADMIN_API_KEY}
    ports:
      - "8080:8080"

volumes:
  db-data:
```

- **It worked:** `http://localhost:8080/health/ready` returns 200.
- **It did not:** a container exits or keeps restarting. `docker compose logs app` shows the reason, usually a missing value in `.env`.
- **Receiver address:** register `http://fake-receiver:8080/ok`. Inside a container, `localhost` means that container itself, so the fake receiver must listen on all addresses rather than `localhost`.

### Database migrations

- In Development, the application applies migrations at start-up, so Compose works without a separate step.
- When hosted, it never migrates at start-up, unlike Flyway’s default in Spring Boot. Several instances could start together, and the application’s database user should not be able to change the schema.
- The hosted pipeline would instead run an EF Core migration bundle, a standalone program that applies migrations, once and as a separate database user.
- Changes stay compatible with the previous release: add first, move the code over, remove later. This is what makes a rollback safe.

### Rollback

Once hosted, a rollback redeploys the previous image tag. Schema changes are not reversed. A database restore is only for data loss.

## Repository and README

With no live URL, the README is how people judge the project. It contains:

1. What the service does and the problem it solves, in two or three sentences.
2. The architecture diagram.
3. The Compose start command and an example request that delivers an event.
4. A short recording of a delivery failing, retrying and succeeding.
5. The main design decisions and their trade-offs, linking to `docs/decisions/`.
6. Load test results, with the machine they were measured on.

This PRD is exported as Markdown to `docs/PRD.md`. Describe the project as “built to production standards”, not “running in production”, until it is hosted.

## Testing and release plan

### Tests that must exist

| Level | What it proves |
| --- | --- |
| Unit | Retry timing, status changes, signature creation and blocked address ranges |
| Integration, with real PostgreSQL in Testcontainers | Event and deliveries save together or not at all; two workers never claim the same row; one application cannot read another’s data |
| Failure | Killing a worker mid-delivery leads to redelivery; a slow endpoint does not delay a healthy one |
| Load | NFR-1 to NFR-3 hold for 15 minutes |
| Smoke, from a fresh clone using Compose | Health passes and a test event reaches the fake receiver |

### Phases

Each phase ends with something that works. Dates are not set.

1. **Walking skeleton:** solution, Compose, CI, logging, health checks, and one event delivered to `/ok` on the fake receiver.
2. **Reliable delivery:** claiming, leases, retries, dead deliveries, attempt history and failure tests.
3. **Secure and multi-customer:** API keys, isolation, signing, secret rotation, SSRF protection, rate limits and the audit log.
4. **Production standards, proven locally:** metrics, retention job, load test, worker-kill test, runbook, published image and finished README.
5. **Dashboard:** the React interface and the remaining requirements after version 1.
6. **Hosting, if a host is chosen:** staging and production deployments, managed backups, live alerts, the availability target and a rollback rehearsal.

### Version 1 is done when

- [ ] Every version 1 requirement has a passing test or a recorded demonstration
- [ ] A fresh clone runs with Compose by following only the README
- [ ] The worker has been killed under load with no event lost
- [ ] Logs have been searched for payloads, keys and secrets, with none found
- [ ] The repository and its history contain no secrets
- [ ] The runbook covers a growing queue, a failing receiver, a leaked API key and a database outage

### Before hosting it

- [ ] A backup has been restored into an empty database
- [ ] A rollback has been rehearsed in staging
- [ ] Each alert has been triggered once on purpose
- [ ] The application’s database user cannot change the schema

## Risks and open questions

| Risk | Response |
| --- | --- |
| The queue table slows down as it grows | Partial index, retention job and an alert on queue delay |
| A receiver recovers and is flooded | Random variation in retry times and a limit per endpoint |
| The encryption key is lost, making every signing secret unreadable | Keep a backup in a separate secret store and test recovery |
| The scope is too large for one developer | Phases 1 and 2 already form a complete, demonstrable project |

**Open questions**

- Which application will be the first real sender?
- If the service is hosted later, where? It needs container support, managed PostgreSQL with point-in-time restore, and secret storage.
- Once hosted, where should alerts go: email, Discord or somewhere else?
