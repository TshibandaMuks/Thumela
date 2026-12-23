# Thumela

Delivers your app's events to other systems and keeps trying when the receiver is down. Built in
.NET 10 with PostgreSQL as the queue — signed HTTPS deliveries, a 24-hour retry schedule, and
replay for anything that still fails.

The promise is that an accepted event is never silently lost: it is delivered, or it ends up in a
visible dead state that can be replayed.

> Built to production standards. Not currently hosted.

## Status

Phase 1 of 12 — walking skeleton. See [`plans/thumela.md`](plans/thumela.md) for the build plan
and [`docs/PRD.md`](docs/PRD.md) for the full requirements.

| Phase | |
| --- | --- |
| 1. Repository scaffolding, Compose and CI | done |
| 2. Accept an event | done |
| 3. Deliver one event | next |
| 4–12 | planned |

## Architecture

The API and the worker never call each other. They meet only at the database, so either can crash
or restart without losing an event.

```text
 Sender ──1. publish──▶ │ API role │ ──2. save event──▶ ┌────────────┐
                                                        │ PostgreSQL │
                        │ Worker   │ ◀──3. claim due─── │ deliveries │
                        │ role     │ ───5. record ────▶ │ = the queue│
                           │                            └────────────┘
                           └──4. signed POST──▶ Receiver
```

Both roles ship in one container image; `Api__Enabled` and `Worker__Enabled` decide which role an
instance plays.

## Running it

Requires Docker. Nothing else.

```bash
cp .env.example .env
docker compose up --build
```

Then:

```bash
curl -i http://localhost:8080/health/ready   # 200 once PostgreSQL is up
curl -s http://localhost:8080/openapi/v1.json | head
curl -s http://localhost:8081/health         # the fake receiver
```

Register a receiver and publish an event to it:

```bash
curl -X POST http://localhost:8080/v1/endpoints \
  -H 'Content-Type: application/json' \
  -d '{"url":"http://fake-receiver:8080/ok","eventTypes":["order.paid"]}'

curl -X POST http://localhost:8080/v1/events \
  -H 'Content-Type: application/json' \
  -d '{"type":"order.paid","payload":{"orderId":"A-1001","amount":4200}}'
# => 202 {"id":"...","deliveries":1}

curl http://localhost:8080/v1/events/<id>    # the event and its deliveries
```

Deliveries sit in `pending` until the worker lands in phase 3.

Everything runs under a single `thumela` project, so the containers group together in Docker
Desktop:

| Container | Port | Purpose |
| --- | --- | --- |
| `thumela-api` | 8080 | The service |
| `thumela-postgres` | 5432 | Database and queue |
| `thumela-fake-receiver` | 8081 | A receiver to deliver to in development |

If a container keeps restarting, `docker compose logs app` will show why — usually a missing value
in `.env`.

## Developing

```bash
dotnet build -c Release     # warnings are errors
dotnet test                 # integration tests need Docker for Testcontainers
dotnet format               # CI verifies this leaves no changes
```

| Project | Holds |
| --- | --- |
| `src/Thumela.Api` | Endpoints, auth, start-up |
| `src/Thumela.Core` | Domain and delivery rules. References nothing |
| `src/Thumela.Infrastructure` | PostgreSQL, HTTP sending, crypto |
| `tests/Thumela.UnitTests` | Delivery rules, with no database |
| `tests/Thumela.IntegrationTests` | Real PostgreSQL 17 via Testcontainers |
| `tests/FakeReceiver` | A webhook receiver to deliver to locally |

## Design decisions

The ones worth arguing about, recorded in `docs/decisions/` as they are made:

- **PostgreSQL as the queue, not a broker.** Lower peak throughput in exchange for one less system
  to run, and a single transaction covering both the event and its deliveries.
- **One image, two roles.** The API and worker scale separately later without a code change.
- **Standard Webhooks signing**, so receivers can verify with an existing library.
