# Plan: Thumela — a webhook delivery service

> Source PRD: `docs/PRD.md` (Webhook Delivery Service PRD, 22 Dec 2026)
> Target: **4 days, one developer.** Version 1 scope (PRD functional requirement tables 1–4).
> Greenfield — no existing code. Day 1 starts from an empty repository.

## How to read this plan

Twelve vertical slices, three per day. Each slice cuts end-to-end through every layer it
touches — schema, API or worker, and tests — and ends with something that can be run and
shown. No slice is "write all the repositories" or "do the whole data layer".

A slice is done when its acceptance criteria pass, not when the code is written.

### The cut-line

Scope is tight for four days. **Slices 1–9 are the commitment**; after slice 9 the project is
complete, secure, multi-tenant and demoable — the PRD itself notes phases 1–2 already form a
defensible project. Slices 10–12 are marked **[CUT-LINE]** items: if day 3 ends behind, drop
from the bottom of slice 12 upward, in this order:

1. The demo recording and load-test numbers in the README (slice 12, slice 11)
2. OpenTelemetry metrics and traces (slice 10) — keep graceful shutdown and options validation
3. The retention job (slice 11)

Never cut: isolation tests (slice 7), signing (slice 8), SSRF and secret redaction (slice 9),
or CI (slice 1). Those are the requirements an employer reads the repository for.

### Schedule risk

Four days for the whole of version 1 is genuinely tight, and the plan should say so rather than
discover it on day 3.

**Day 3 is the pressure point.** It carries signing, key management and five separate hardening
protections, and unlike days 1 and 2 almost none of it can be half-done — a partly implemented
SSRF guard or a signature that only sometimes verifies is worse than neither. It is also the
day with the least room to borrow from, because day 4 is already the cut-line.

Three things absorb that risk, in the order they should be used:

1. **Slice 9 is five independent protections, not one feature.** Idempotency, payload size,
   SSRF, rate limiting and the audit log can land in any order and each is shippable alone. If
   day 3 runs out, finish the ones that are started and carry the rest into day 4 ahead of any
   `[CUT-LINE]` work — they are committed scope and the polish is not.
2. **Day 4 is the buffer.** Spending the whole of day 4 finishing day 3 is a success, not a
   slip. Slices 10–12 exist to be sacrificed.
3. **Day 2 is where time is most likely to be lost**, because slice 4's concurrency tests are
   the hardest thing in the build to get right. If day 2 ends with slice 6 unfinished, move
   delivery search and replay into day 4 rather than compressing day 3 — observability can go,
   but an operator with no way to see or replay a failure fails BR-5.

**The signal to start cutting** is reaching the end of day 2 without a passing two-worker
concurrency test, or the end of day 3 without signing verified by a third-party library. Either
one means day 4 is already spoken for.

What does **not** absorb risk: trimming tests to catch up. The acceptance criteria are the
deliverable, and a slice without them is not done, it is just written.

---

## Architectural decisions

Durable decisions that apply to every phase. These are fixed on day 1 and should not be
revisited mid-build.

### Solution shape

Three production projects and three test projects, one container image, two roles selected by
configuration. `Core` references nothing — the delivery rules stay testable with no database
and no web server.

```text
Thumela/
├── .github/
│   ├── workflows/{ci.yml,cd.yml}
│   └── dependabot.yml
├── docs/
│   ├── decisions/          # ADRs, one file per decision
│   ├── PRD.md
│   └── runbook.md
├── plans/
├── src/
│   ├── Thumela.Api/            # endpoints, auth, composition root
│   ├── Thumela.Core/           # domain + delivery rules, zero project refs
│   └── Thumela.Infrastructure/ # EF Core, HTTP sending, crypto
├── tests/
│   ├── Thumela.UnitTests/
│   ├── Thumela.IntegrationTests/   # Testcontainers + real PostgreSQL
│   └── FakeReceiver/
├── .dockerignore .editorconfig .env.example .gitignore
├── compose.yml Dockerfile global.json
├── Directory.Build.props Directory.Packages.props
├── README.md Thumela.slnx
```

### Dependency direction

`Api → Infrastructure → Core`, and `Api → Core`. Nothing points back into `Api`. Interfaces
that `Core` needs from the outside world (clock, delivery sender, repositories) are declared in
`Core` and implemented in `Infrastructure`.

### Names

Fixed on day 0, because they end up in namespaces, the image path and the migrations assembly:

- **Repository**: `Thumela` (`github.com/TshibandaMuks/Thumela`)
- **Projects and namespaces**: `Thumela.Api`, `Thumela.Core`, `Thumela.Infrastructure`,
  `Thumela.UnitTests`, `Thumela.IntegrationTests`
- **Solution**: `Thumela.slnx`
- **Container image**: `ghcr.io/tshibandamuks/thumela:<sha>` — one image, not one per role, since
  `Api:Enabled` and `Worker:Enabled` decide what an instance does

### Runtime and build

- .NET 10 (LTS), SDK pinned in `global.json`.
- `Directory.Build.props`: `Nullable=enable`, `TreatWarningsAsErrors=true`,
  `EnforceCodeStyleInBuild=true`, `RestorePackagesWithLockFile=true`, deterministic builds.
- `Directory.Packages.props`: central package versions, `ManagePackageVersionsCentrally=true`.
- Lock files (`packages.lock.json`) committed so CI can run `dotnet restore --locked-mode`,
  which is also what turns NuGet's vulnerability audit into a build failure.

### Roles

One image, one `Program.cs`. `Api:Enabled` and `Worker:Enabled` decide what an instance does.
Both default to true so Compose runs the whole thing in one process; splitting them later is a
configuration change, not a code change (NFR-7).

### Routes

Public, API-key scoped:

| Method and path | Purpose |
| --- | --- |
| `POST /v1/events` | Publish an event |
| `GET /v1/events/{id}` | View an event and its deliveries |
| `POST /v1/endpoints` | Register an endpoint |
| `GET /v1/endpoints` | List endpoints |
| `PATCH /v1/endpoints/{id}` | Change or disable |
| `DELETE /v1/endpoints/{id}` | Soft delete |
| `POST /v1/endpoints/{id}/rotate-secret` | Start a rotation |
| `POST /v1/endpoints/{id}/test` | Send a test event |
| `GET /v1/deliveries` | Search deliveries |
| `POST /v1/deliveries/{id}/replay` | Replay a delivery |

Operator-only, admin key:

| Method and path | Purpose |
| --- | --- |
| `POST /admin/v1/applications` | Create an application |
| `POST /admin/v1/applications/{id}/keys` | Issue an API key |
| `DELETE /admin/v1/keys/{id}` | Revoke an API key |

Health: `GET /health/live` (process only), `GET /health/ready` (checks the database).

Errors are RFC 7807 Problem Details throughout. A breaking change takes a new version prefix.

### Schema

Seven tables: `applications`, `api_keys`, `endpoints`, `events`, `deliveries`, `attempts`,
`audit_log`. Everything hangs off `applications`.

Fixed rules, set once and relied on by later slices:

- `api_keys`: unique hash; store hash and display prefix only, never the key.
- `endpoints`: soft deleted (`deleted_at`), secrets stored encrypted, event types as a set.
- `events`: unique on `(application_id, idempotency_key)`.
- `deliveries`: status `pending | succeeded | dead | cancelled`; unique on
  `(event_id, endpoint_id)` **where `replay_of is null`**, so replays are allowed.
- `attempts`: unique on `(delivery_id, attempt_number)`.
- `audit_log`: insert only.
- Partial index on `deliveries(next_attempt_at)` where `status = 'pending'` — this is the index
  the queue query lives or dies on.
- All timestamps `timestamptz`, all IDs UUIDv7 (time-ordered, so they index well).

Migrations are EF Core. Development applies them at start-up; a hosted deployment would run a
migration bundle as a separate database user that owns the schema, while the application's user
only reads and writes rows (SEC-7).

### The queue

`deliveries` is the queue. Claiming is one `UPDATE ... WHERE id IN (SELECT ... FOR UPDATE SKIP
LOCKED LIMIT 20) RETURNING *`, which both claims and takes a 2-minute lease in a single
statement. Results are written back only if `attempt_count` still matches the claimed value, so
a slow worker cannot overwrite a newer attempt. A sweep marks exhausted overdue rows dead.

### Auth

- Public endpoints: `Authorization: Bearer <key>`. The key is looked up by hash; the resolved
  `application_id` is attached to the request and **every** query filters on it. Tenant scoping
  lives in one place (a query filter or a scoped accessor), not repeated per endpoint, so it
  cannot be forgotten on a new endpoint.
- Admin endpoints: a separate `Security:AdminApiKey`, constant-time compared.

### Signing

Standard Webhooks (`webhook-id`, `webhook-timestamp`, `webhook-signature`). HMAC-SHA256 over
the **exact bytes sent** — the body is serialised once and both signed and transmitted as that
same byte array, because `jsonb` can reorder keys. `webhook-id` is the event ID and stays
constant across retries and replays. During rotation the header carries both signatures,
space-separated, for 24 hours.

### Configuration

`appsettings.json` → `appsettings.{Environment}.json` → user secrets (Development) →
environment variables → command line. Every section binds to a typed options class with
`ValidateDataAnnotations().ValidateOnStart()`. Arrays (the retry schedule) are defined in
exactly one file, because .NET merges arrays item by item.

Secrets only ever arrive as environment variables: `ConnectionStrings__Default`,
`Security__EncryptionKey`, `Security__AdminApiKey`. `.env` is gitignored before the first push;
only `.env.example` is committed.

### Testing strategy

| Level | Tool | What it proves |
| --- | --- | --- |
| Unit | xUnit + a fake clock | Retry timing, state transitions, signature bytes, blocked address ranges |
| Integration | xUnit + Testcontainers (real PostgreSQL 17) | Transactional writes, claim concurrency, tenant isolation |
| Failure | Integration harness + FakeReceiver | Worker kill mid-delivery, slow endpoint starving nobody |
| Load | k6 or NBomber against Compose | NFR-1 to NFR-3 hold for 15 minutes |
| Smoke | Fresh clone + `docker compose up` | Health passes, a test event reaches FakeReceiver |

Time is injected (`TimeProvider`) everywhere, so retry schedules and leases are tested without
sleeping. The `Core` delivery rules carry the 80% branch-coverage target (NFR-11).

---

# Day 1 — Skeleton to first delivered event

Goal at the end of day 1: `docker compose up --build` on a fresh clone publishes an event and
the fake receiver logs it. That is the tracer bullet; everything after it is widening the path.

## Phase 1: Repository scaffolding, Compose and CI

**Requirements covered**: NFR-11, SEC-7, SEC-8, BR-8 (groundwork), the PRD's "Solution
structure" and "Configuration and secrets" sections.

### What to build

The whole repository skeleton exactly as laid out above, with every project created, referenced
and building — but with no domain behaviour yet. The API starts, logs structured JSON, serves
OpenAPI and answers both health endpoints. Compose brings up PostgreSQL, the app and the fake
receiver together. CI builds, format-checks and tests on every pull request.

This phase is deliberately the only "horizontal" one in the plan. Scaffolding has no narrow
vertical to cut, and getting warnings-as-errors, lock files and Testcontainers working on day 1
is what makes every later slice cheap.

Include in this phase: `.editorconfig` with the .NET analyser rules, `.gitignore` covering
`.env` **before the first commit**, `.dockerignore`, `dependabot.yml`, and one placeholder
integration test that spins up a Testcontainers PostgreSQL and asserts it can connect — so the
test harness is proven before anything depends on it.

### Acceptance criteria

- [ ] `dotnet build -c Release` succeeds with zero warnings; an introduced warning fails it
- [ ] `dotnet restore --locked-mode` succeeds from committed `packages.lock.json` files
- [ ] `docker compose up --build` from a fresh clone, after `cp .env.example .env`, brings all
      three services up with no manual step
- [ ] `GET /health/ready` returns 200; stopping the database makes it return 503 while
      `/health/live` stays 200
- [ ] Logs are structured, carry a trace ID, and are JSON in Production configuration
- [ ] The OpenAPI document is served and lists the health endpoints
- [ ] CI runs on pull request: restore (locked), format verify, build, test — and is green
- [ ] The placeholder Testcontainers test passes locally and in CI
- [ ] `.env` is gitignored and no secret has ever been committed

## Phase 2: Accept an event

**Requirements covered**: FR-2 (create and list only), FR-3, FR-6, FR-9, BR-2

### What to build

The narrowest useful write path. An endpoint can be registered with a URL and a set of event
types. `POST /v1/events` validates the event, resolves which endpoints subscribe to its type,
and writes the event plus one `pending` delivery per matching endpoint **in a single
transaction**, then returns 202 with the event ID. An event matching nothing is still stored and
still accepted.

Authentication is a single hard-coded application at this stage — real API keys arrive in slice
7. Do not scatter `application_id` handling; introduce the scoped accessor now and read from it,
so slice 7 only changes where the value comes from.

`GET /v1/events/{id}` returns the event and its deliveries, which is how the next slice is
verified.

### Acceptance criteria

- [ ] `POST /v1/endpoints` and `GET /v1/endpoints` work and are covered by integration tests
- [ ] Publishing an event with two matching endpoints creates one event and two pending
      deliveries, confirmed by querying real PostgreSQL
- [ ] An induced failure while writing deliveries leaves **no** event row — proven by a test
- [ ] An event whose type matches nothing returns 202 and is stored with zero deliveries
- [ ] Invalid input returns Problem Details with a useful `detail`, not a stack trace
- [ ] The response does not wait on anything but the database write

## Phase 3: Deliver one event

**Requirements covered**: FR-10, FR-11, FR-16 (minimal), NFR-2

### What to build

A `BackgroundService` that polls for due deliveries, takes a batch, POSTs each one to its
endpoint URL over HTTP, and records the outcome. Any 2xx is success; anything else — status,
timeout or network error — is a failure. One `attempts` row is written per try, with timestamp,
duration, status code, error and the first 1 KB of the response body.

Claiming is still simple here: select due rows and update them. The safe concurrent version is
slice 4 — this slice exists to close the loop end-to-end today rather than to be correct under
concurrency.

Failures just stay pending with a fixed short delay; the real schedule is slice 5.

FakeReceiver gains the routes the rest of the build needs: `/ok` (200), `/slow` (configurable
delay), `/fail` (500), `/gone` (410), and a log of what it received.

### Acceptance criteria

- [ ] With Compose running, publishing an event to an endpoint registered at
      `http://fake-receiver:8080/ok` results in the fake receiver logging the body within
      five seconds
- [ ] The delivery moves to `succeeded` and one attempt row records status 200 and a duration
- [ ] An endpoint pointing at `/fail` leaves the delivery `pending` with an attempt recorded,
      status 500 and the response extract captured
- [ ] A receiver that never answers times out at the configured 10 seconds and records the
      error rather than hanging the worker
- [ ] An integration test drives this whole path against a real PostgreSQL and a test HTTP server
- [ ] Delivery log lines carry `EventId`, `DeliveryId`, `EndpointId` and `Attempt`

---

# Day 2 — Reliable delivery

Goal at the end of day 2: the service keeps its central promise. Nothing is lost, nothing is
delivered twice by two workers, everything ends succeeded, dead or cancelled, and an operator
can see why.

## Phase 4: Safe claiming and leases

**Requirements covered**: FR-13, NFR-5, BR-1

### What to build

Replace slice 3's naive claim with the real one: a single statement that selects due pending
rows `FOR UPDATE SKIP LOCKED`, increments `attempt_count`, pushes `next_attempt_at` out by the
lease (120s) and returns the claimed rows. Writing a result is conditional on `attempt_count`
still matching what was claimed, so a worker that wakes up after its lease expired cannot
clobber a newer attempt.

Add the sweep: pending rows that are overdue and have used all attempts become `dead`. This is
what covers a crash during the final attempt.

This slice is mostly test work, and the tests are the deliverable.

### Acceptance criteria

- [ ] Two worker instances running concurrently against one database never both claim the same
      delivery — proven by a test with hundreds of rows and a uniqueness assertion on attempts
- [ ] A worker killed after claiming but before recording leaves the row claimable again once
      the lease expires, and it is redelivered
- [ ] A stale worker's late write is rejected and does not overwrite a newer attempt
- [ ] The sweep marks exhausted overdue rows dead and nothing stays stuck in `pending` forever
- [ ] The claim query uses the partial index — confirmed with `EXPLAIN` against a table seeded
      with a large volume of non-pending history

## Phase 5: Retries, dead letters and endpoint shutdown

**Requirements covered**: FR-12, FR-14, FR-15, BR-1, BR-3

### What to build

The real retry schedule in `Core`, pure and clock-injected: first attempt immediate, then 30s,
2m, 10m, 1h, 3h, 8h, 12h — eight attempts over roughly 24 hours — each wait jittered by up to
±20% so a recovering receiver is not hit by a thundering herd. After the last failure the
delivery is `dead`.

A `410 Gone` response is special: the endpoint is disabled and all of its pending deliveries are
cancelled in one transaction. Redirects are never followed, because a 302 could point at an
internal address.

Max attempts is derived as `RetryDelaysSeconds.Length + 1`, never configured separately, so the
two settings cannot disagree.

### Acceptance criteria

- [ ] Unit tests pin every wait in the schedule and prove jitter stays within ±20%
- [ ] A delivery that fails eight times ends `dead` after approximately 24 hours of simulated
      time, with eight attempt rows and no ninth
- [ ] A receiver that fails twice then succeeds ends `succeeded`, with all three attempts recorded
- [ ] A `410` disables the endpoint and cancels its pending deliveries; later events for that
      endpoint create no deliveries
- [ ] A `301`/`302` is recorded as a failure and the redirect target is never called
- [ ] `Core` delivery rules are at or above 80% branch coverage

## Phase 6: Investigate and replay

**Requirements covered**: FR-16, FR-17, FR-18, BR-5

### What to build

The operator's path. `GET /v1/deliveries` filters by endpoint, status, event type and date range
with keyset pagination, returning each delivery with its attempt summary. `GET /v1/events/{id}`
is filled out to show the full attempt history.

`POST /v1/deliveries/{id}/replay` creates a **new** delivery row carrying the same event ID and
a `replay_of` pointing at the original, so the original history survives untouched. The replay
is picked up by the worker like any other pending delivery, and the receiver sees the same
`webhook-id` — which is exactly what lets it deduplicate.

### Acceptance criteria

- [ ] Each filter works alone and in combination, proven against seeded data
- [ ] Pagination is stable while new deliveries are being inserted (no duplicates, no skips)
- [ ] Listing is fast against a table seeded with a large history — confirmed with `EXPLAIN`
- [ ] Replaying a dead delivery produces a new pending delivery, leaves the original dead, and
      the receiver gets the same `webhook-id`
- [ ] Replay is rejected for a delivery that already succeeded, with Problem Details explaining why
- [ ] Walking from "a delivery failed" to "it has been replayed" takes under two minutes using
      only the API (BR-5, timed and noted in the runbook)

---

# Day 3 — Secure and multi-customer

Goal at the end of day 3: the service is safe to point at the internet and safe to put more than
one customer on. **This is the last committed day — the project must be complete and demoable
when it ends.**

This is the heaviest day in the plan — see **Schedule risk** above. If it overruns, push the
remainder of slice 9 into day 4 ahead of any `[CUT-LINE]` work rather than rushing it.

## Phase 7: Applications, API keys and tenant isolation

**Requirements covered**: FR-1, SEC-2, BR-7

### What to build

Real identity. Admin endpoints create applications and issue keys; a key is generated once,
returned once, and stored only as a hash alongside a short display prefix and optional expiry.
Revocation is immediate. The hard-coded application from slice 2 is replaced by the key lookup
feeding the same scoped accessor.

Then prove isolation. Every public endpoint gets a test: application A's key must never read,
modify or replay anything belonging to application B — and a cross-tenant request returns 404,
not 403, so the existence of another tenant's data is not leaked.

### Acceptance criteria

- [ ] Issuing a key returns the plaintext exactly once; the database holds only a hash and prefix
- [ ] A revoked or expired key is rejected with 401
- [ ] The admin endpoints reject a normal application key
- [ ] **Every** public endpoint has a cross-tenant isolation test, and each returns 404 for
      another application's resource — this is a checklist, and a new endpoint without one fails review
- [ ] Hash lookup is indexed and constant-time compared
- [ ] Key verification cost is measured and does not blow the NFR-1 latency budget

## Phase 8: Signing and secret rotation

**Requirements covered**: FR-4, FR-5, SEC-3, BR-4

### What to build

Every outbound request is signed Standard-Webhooks style. The body is serialised to bytes once;
those exact bytes are both signed and sent. Headers carry `webhook-id` (the event ID),
`webhook-timestamp` and `webhook-signature`.

Each endpoint has its own secret, encrypted at rest with a key held outside the database
(`Security:EncryptionKey`). `POST /v1/endpoints/{id}/rotate-secret` returns a new secret and
keeps the old one valid for 24 hours, during which every request carries both signatures.

`POST /v1/endpoints/{id}/test` sends a synthetic signed event to one endpoint — the fastest way
for a receiver developer to verify their verification code, and the thing a demo shows.

### Acceptance criteria

- [ ] An independent verifier (a standard webhooks library in the fake receiver, not our own
      signing code) accepts the signature
- [ ] Changing one byte of the body makes verification fail
- [ ] `webhook-id` is identical across retries and replays of the same event
- [ ] Secrets are unreadable in a raw `SELECT` against the database
- [ ] During a rotation both the old and the new secret verify; after 24 hours only the new one does
- [ ] A test event reaches the endpoint, is signed, and does not create a stored business event
- [ ] Starting with a missing or malformed encryption key fails at start-up, not at first delivery

## Phase 9: Abuse, SSRF and the audit trail

**Requirements covered**: FR-7, FR-8, FR-19, SEC-4, SEC-5, SEC-6

### What to build

The hardening slice. Five independent protections, each small, each tested:

- **Idempotency**: an `Idempotency-Key` header with the same body returns the original event;
  the same key with a different body returns 409.
- **Size**: a payload over 256 KB is rejected with 413, rejected on the stream rather than after
  buffering the whole thing.
- **SSRF**: before connecting, resolve the host and refuse private, loopback, link-local,
  multicast and cloud-metadata addresses — checked at **connect** time against the resolved IP,
  not at registration time, because DNS can change afterwards. `Delivery:AllowPrivateNetworks`
  turns this off in Development only, which is what lets Compose talk to `fake-receiver`.
- **Rate limiting**: per-application submission limit returning 429 with `Retry-After`.
- **Audit log**: issuing keys, rotating secrets, disabling endpoints and replaying are written
  insert-only with who, what and when.

And the one that is easy to skip: a test that **greps the log output** for payload content, API
keys, secrets and `Authorization` headers and fails if any appear (SEC-6).

### Acceptance criteria

- [ ] Replaying the same request with the same `Idempotency-Key` creates exactly one event
- [ ] The same key with a different body returns 409 Problem Details
- [ ] A 257 KB payload returns 413 and is not buffered into memory
- [ ] Endpoints resolving to `127.0.0.1`, `10.0.0.0/8`, `169.254.169.254` and IPv6 equivalents
      are refused when `AllowPrivateNetworks` is false — unit-tested per range
- [ ] A DNS name that resolves to a public address at registration and a private one at connect
      time is refused at connect time
- [ ] Exceeding the per-application rate limit returns 429 with a correct `Retry-After`; another
      application is unaffected
- [ ] Every audited action writes exactly one audit row and the table rejects updates and deletes
- [ ] The log-scanning test passes with a payload containing a distinctive marker string

> **End of the committed scope.** At this point version 1's functional and security requirements
> are met and the project stands on its own. Everything below is production polish.

---

# Day 4 — Production standards, proven locally **[CUT-LINE]**

Goal at the end of day 4: numbers instead of claims. The README says "built to production
standards" and can point at evidence for it.

## Phase 10: Observability and lifecycle **[CUT-LINE]**

**Requirements covered**: NFR-7, NFR-9, the PRD's monitoring section

### What to build

OpenTelemetry traces and metrics exported over OTLP, with a trace following a request from
`POST /v1/events` through to the outbound delivery. The metrics behind the PRD's five alerts
exist and are observable locally: queue lag (age of the oldest due delivery), attempts per
second, delivery outcomes by status, API error rate.

Graceful shutdown: on SIGTERM the worker stops claiming immediately and finishes in-flight
requests within 15 seconds.

Role toggles proven: run one API-only instance and one worker-only instance against the same
database with no code change.

### Acceptance criteria

- [ ] One trace spans acceptance and delivery, with the delivery span carrying the delivery ID
- [ ] Queue-lag, throughput and outcome metrics are exported and change as expected under load
- [ ] `docker compose stop` drains in-flight deliveries and exits within 15 seconds with no
      half-recorded attempt
- [ ] A Compose profile runs API-only plus worker-only instances and the whole flow still works
- [ ] Every options class fails fast on a missing or invalid value, with a message naming the key

## Phase 11: Fairness, retention and proof under load **[CUT-LINE]**

**Requirements covered**: NFR-1, NFR-2, NFR-3, NFR-5, NFR-8, NFR-10, BR-6

### What to build

Fairness first: the claim query gains a per-endpoint cap so one endpoint takes at most 5 of the
20 slots in a batch. Without it, one slow receiver starves everyone (BR-6).

The retention job deletes payloads after 30 days and attempt history after 90, in bounded
batches so it never locks the queue table.

Then measure. A load test at 100 events/second for 15 minutes across 10 or more endpoints
answering in 200 ms, with the worker killed partway through. Record the numbers and the machine
they were measured on — and if a target is missed, **correct the target in the PRD** rather than
quietly ignoring it. The PRD explicitly expects this phase to confirm or correct NFR-1 to NFR-3.

### Acceptance criteria

- [ ] With 100 pending deliveries for one slow endpoint and 1 for a fast one, the fast one is
      delivered promptly — the test that encodes BR-6
- [ ] A batch never contains more than 5 deliveries for one endpoint
- [ ] The retention job deletes on schedule in batches, and a dry run reports what it would delete
- [ ] A 15-minute load test records p95 submission latency, p95 time-to-first-attempt and
      sustained deliveries per second
- [ ] The worker is killed mid-run and **no event is lost**; everything ends succeeded, dead or
      cancelled, and recovery happens within 3 minutes
- [ ] Results and the measuring machine are written into the README; missed targets are reflected
      back into `docs/PRD.md`

## Phase 12: Ship it **[CUT-LINE]**

**Requirements covered**: SEC-7, SEC-8, BR-8, the PRD's README and done-checklist

### What to build

`cd.yml`: merging to `main` runs CI, then builds and pushes a container image to GHCR tagged
with the commit SHA. Dependency and secret scanning run on every pull request. The container
runs as `$APP_UID`, non-root.

`docs/runbook.md` covers the four scenarios the PRD names: a growing queue, a failing receiver, a
leaked API key, a database outage. Each is a numbered procedure, not prose.

`docs/decisions/` gets short ADRs for the choices an interviewer will ask about: PostgreSQL as
the queue instead of a broker, one image with two roles, `appsettings` over YAML, Standard
Webhooks instead of a custom signing scheme, soft deletes.

README: what it does in three sentences, the architecture diagram, the Compose start command and
a working example request, a short recording of a delivery failing, retrying and succeeding, the
design trade-offs linking to the ADRs, and the load-test numbers.

Then walk the PRD's done-checklist for real.

### Acceptance criteria

- [ ] Merging to `main` publishes `ghcr.io/tshibandamuks/thumela:<sha>`, and that image runs
- [ ] Vulnerable-package and secret scanning run on pull requests and can fail the build
- [ ] The container runs as a non-root user — verified with `docker exec ... id`
- [ ] The runbook covers all four scenarios, and at least one has been walked end to end
- [ ] ADRs exist for the five decisions above
- [ ] A **fresh clone** followed only by the README gets to a delivered event
- [ ] The repository and its full history contain no secrets — verified with a history scan
- [ ] Every box in the PRD's "Version 1 is done when" checklist is ticked, or explicitly noted
      as deferred with a reason

---

## Day-by-day checkpoint

| End of | The honest test |
| --- | --- |
| Day 1 | A fresh clone delivers an event to the fake receiver via Compose, and CI is green |
| Day 2 | Kill a worker mid-delivery under load — nothing is lost, everything reaches a terminal state |
| Day 3 | Two applications cannot see each other; every request is signed and verifiable by a third-party library; no secret appears in a log |
| Day 4 | Numbers in the README, an image in GHCR, a runbook that has actually been used |

## Deferred past version 1

From the PRD's own after-V1 table, not planned here: the React dashboard (FR-20), auto-disabling
endpoints that fail for 5 days (FR-21), bulk replay (FR-22) and per-endpoint rate limits
(FR-23). Hosting, availability (NFR-4) and disaster recovery (NFR-6) wait for a host to be chosen.

## Open questions carried from the PRD

- Which application will be the first real sender?
- If hosted later, where? It needs containers, managed PostgreSQL with point-in-time restore,
  and secret storage.
- Once hosted, where should alerts go?
