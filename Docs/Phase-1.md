# Phase 1: Foundation and Data Layer

Implements P1.1-P1.6 from section 3.2 of the [planning document](Planning%20Document.pdf). The next phase is identity, authentication, and room management.

## Deliverables

- **P1.1:** `ReliableChat.sln` contains the ASP.NET Core API, unit tests, integration tests, and console demo scaffold. Dependencies are pinned, with EF tooling in `.config/dotnet-tools.json`.
- **P1.2:** Docker Compose runs PostgreSQL with a named data volume, loopback-only host port, and readiness check. `.env.example` documents Compose settings; API credentials come from user-secrets or environment configuration.
- **P1.3:** `User`, `Room`, `RoomMember`, and `Message` have explicit keys, required fields, length limits, relationships, UTC timestamps, and delete behavior.
- **P1.4:** Unique indexes enforce username, email, room membership, retry identity, and per-room message position.
- **P1.5:** The generated `InitialCreate` migration and model snapshot are checked in. Development startup uses `MigrateAsync`; other environments require an explicit migration step.
- **P1.6:** Error middleware produces ProblemDetails, domain exceptions map to stable HTTP statuses, JSON console logs include request timing and trace IDs, and `/health` checks PostgreSQL and pending migrations.

## Schema decisions

| Table | Important fields and constraints |
| --- | --- |
| `Users` | UUID primary key; required unique username (64 characters) and email (254); password hash (512); UTC creation timestamp |
| `Rooms` | UUID primary key; name (128); owner foreign key; bigint `LastSequenceNumber` defaults to zero and cannot be negative |
| `RoomMembers` | UUID primary key; room and user foreign keys; unique `(RoomId, UserId)`; UTC join timestamp |
| `Messages` | UUID primary key; room and sender foreign keys; client message UUID; positive bigint sequence; required content (4000); UTC creation timestamp |

- **Retry identity:** unique `(RoomId, SenderId, ClientMessageId)`.
- **Room order:** unique `(RoomId, SequenceNumber)`, also supporting later history/catch-up queries.
- **Delete behavior:** deleting a room cascades to its memberships and messages. Deleting a user referenced by ownership, membership, or messages is restricted. No deletion endpoints are introduced in this phase.
- **Text uniqueness:** PostgreSQL's ordinary case-sensitive uniqueness applies. Phase 2 should establish and consistently apply username/email normalization before accepting user input.
- **Limits:** `StorageLimits` is the shared source for later request validators. The plan does not prescribe numeric lengths; these are explicit initial schema choices.
- **Timestamps:** stored as PostgreSQL `timestamp with time zone`; application defaults use UTC and database defaults use `CURRENT_TIMESTAMP`.

The database constraints are ready for later messaging services. Sequence allocation, transactions for message sends, retries, and client recovery remain later-phase work.

## Verification

Use the [README setup instructions](../README.md#running-the-project), then run:

```sh
dotnet build ReliableChat.sln
dotnet test ReliableChat.sln
dotnet ef migrations has-pending-model-changes --project src/ReliableChatServer
docker compose config --quiet
```

Automated coverage includes:

- Development startup creates the real PostgreSQL schema from the checked-in migration; `/health` returns 200.
- Both required message uniqueness constraints reject duplicates with PostgreSQL error `23505`, leaving one stored row.
- Duplicate usernames, emails, and memberships are rejected by their intended indexes.
- Foreign keys reject nonexistent senders; referenced users cannot be deleted; room deletion cascades as configured.
- Production startup leaves an unmigrated database unchanged and reports 503 until migrations are explicitly applied.
- Domain and FluentValidation exceptions return 400/403/404/409 ProblemDetails with validation fields and trace IDs.
- Unexpected exceptions return generic 500 responses without exposing internal exception messages.

Integration tests use the same pinned PostgreSQL image as Compose, dynamic host ports, and disposable databases. Docker must be available. Passwords and tokens are not included in request completion logs; request bodies and query strings are not logged by that logger.

Verified on December 6, 2026:

- **17 tests passed:** 8 unit tests and 9 PostgreSQL integration tests; none skipped.
- **Compose database healthy:** PostgreSQL started successfully with the configured persistent volume and loopback port.
- **Actual API smoke check passed:** Development startup applied `InitialCreate` to the Compose database and `GET /health` returned `200 Healthy`.
- **Schema inspected:** all four application tables and the five required unique indexes are present.
- **Release build passed:** zero warnings and errors. EF tooling reports no pending model changes.

## Phase 2 entry point

- Add registration/login DTOs and validators under `DTOs/Auth` and `Validators`.
- Add authentication/token and room/access services in the existing `Services` folders.
- Configure JWT validation for REST and the future SignalR hub, including the hub-scoped access-token handling specified in the plan.
- Add owner/member management and authorization tests. Reuse the database fixture and centralized error middleware.
- Preserve the schema's unique indexes and shared limits when adding input normalization and validation.

The console project is a compiling placeholder. No chat endpoints, authentication flow, Redis integration, or messaging algorithms are implemented by Phase 1.
