# Relay · Reliable Socket Chat Server

**[Open Relay](https://relay-production-872853da.up.railway.app/)** · [Service health](https://relay-production-872853da.up.railway.app/health)

Relay is a private room chat app built with ASP.NET Core, SignalR and PostgreSQL. Open the browser client on desktop or mobile, or run the console demo to see how it handles lost acknowledgments and reconnects.

- **Private rooms** — create a room, invite registered users by username, review members and remove access.
- **Live chat** — WebSockets deliver new messages without polling. Press Enter to send or Shift+Enter for a new line.
- **Safe retries** — a retry reuses its original client message ID. PostgreSQL stores one message per sender, room and client ID.
- **Ordered recovery** — clients display consecutive sequence numbers, buffer gaps and fetch missed messages after reconnecting.

## Try it locally

Prerequisites: **.NET 10 SDK and patched runtime (10.0.16 or newer)** (see `global.json`), **Docker Desktop with Linux containers**, and Docker Compose. Run commands from the repository root.

1. Copy `.env.example` to `.env` and replace `POSTGRES_PASSWORD` with a local password. `.env` is ignored by Git.
2. Start PostgreSQL:

   ```sh
   docker compose up -d --wait
   ```

3. Store the API connection string in development user-secrets, using the **same database, username, password, and host port as `.env`**:

   ```sh
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=reliablechat;Username=reliablechat;Password=<your-local-password>" --project src/ReliableChatServer
   dotnet user-secrets set "Jwt:SigningKey" "<your-random-signing-key-at-least-32-bytes>" --project src/ReliableChatServer
   ```

4. Restore and run:

   ```sh
   dotnet tool restore
   dotnet restore ReliableChat.sln
   dotnet build ReliableChat.sln --no-restore
   dotnet run --project src/ReliableChatServer --launch-profile http
   ```

5. Open [http://localhost:5241/health](http://localhost:5241/health). Expect **HTTP 200** and `Healthy`. Development startup applies the initial migration automatically. An unavailable database or pending migrations makes health return **503**.

6. Visit **[Relay on localhost](http://localhost:5241/)** and select **Create account**. Open a private window and register a second user. In the first window choose **New room**, open **Members** and add the second username. Use **Refresh rooms** in the second window, select the room and send a message.

The website, REST API and WebSocket hub share one host. Browser dependencies are served locally from `src/ReliableChatServer/wwwroot/vendor`. No frontend build is required. Login is scoped to the browser tab using session storage. The default JWT lifetime is 60 minutes. Sign in again when it expires.

Compose runs PostgreSQL on loopback. The API reads user-secrets or environment variables, while Compose reads `.env`. Keep the passwords aligned. Stopping Compose retains the named volume.

## Architecture

```mermaid
flowchart LR
    Browser[Relay web client] -->|REST and WebSocket| Host[ASP.NET Core]
    Console[Console demo] -->|REST and WebSocket| Host
    Host --> API[Auth and room controllers]
    Host --> Hub[SignalR ChatHub]
    API --> Services[Room access and message services]
    Hub --> Services
    Services -->|EF Core and Npgsql| DB[(PostgreSQL)]
    Hub <-->|Optional backplane| Redis[(Redis)]
    Redis <--> Other[Second SignalR instance]
    Other --> DB
```

1. The server checks membership before subscribing, sending or reading history.
2. Each new send increments a room counter and inserts the message in one transaction. The ACK follows commit. Two unique indexes enforce retry identity and room order.
3. Broadcast is best effort. A reconnect subscribes before paging history, so a concurrent message may arrive twice. The client applies each sequence once.
4. PostgreSQL owns all durable state. With Redis enabled, the hub targets current membership IDs so stale subscriptions on another server stop receiving new messages after removal.

## Run the demo

Start the website as described above. In another terminal run

```sh
dotnet run --project tools/ReliableChatServer.DemoClient -- demo
```

The script creates two test accounts and a private room in your local database. Expected output includes

```text
Alice M1: ACK lost -> retry -> ACK 1 duplicate=true
Bob received M3 live during catch-up.
Alice: M1 -> M2 -> M3
Bob: M1 -> M2 -> M3
PASS: both conversations match history exactly.
```

### Two servers with Redis

Run `docker compose --profile scaleout up -d --wait`. In two PowerShell terminals set `$env:ConnectionStrings__Redis = "127.0.0.1:6379"` and use the same database and signing key. Start one server per terminal.

```sh
dotnet run --project src/ReliableChatServer --urls http://localhost:5001
dotnet run --project src/ReliableChatServer --urls http://localhost:5002
```

Run this in a third terminal.

```sh
dotnet run --project tools/ReliableChatServer.DemoClient -- demo --server-alice http://localhost:5001 --server-bob http://localhost:5002
```

Expect the same PASS output plus `Retry on second server returned the original ACK.` For a standalone host omit the Redis setting. Stop the optional container with `docker compose --profile scaleout stop redis`.

### Interactive consoles

In each terminal set `CHAT_PASSWORD` to that user's password. Run `dotnet run --project tools/ReliableChatServer.DemoClient -- interactive --user alice` and repeat with Bob's username. The console signs in or registers a user if login fails. Use the browser to add both users to a room. Select **Members → Copy room ID**.

- Use `/join ROOM_ID`, `/send hello` and `/history` to check messages.
- Use `/disconnect` and `/reconnect` to simulate going offline, then `/quit` to exit.
- Add `--simulate-lost-ack` to discard the first ACK for each send. Use `--server URL` to choose another local server.

## Acceptance checklist

The Release suite passed 106 tests (24 unit and 82 integration). The browser and two-instance checks below run separately.

- [x] **01 · Access and live delivery** — `RoomSubscriptionTests`, `MessageHistoryTests` and `BrowserApiTests` verify room access and subscription behavior.
- [x] **02 · Durable sends and retries** — `MessageFaultTests`, `ConcurrentRetryTests` and `ClientRetryTests` cover rollback, duplicate sends and lost ACKs.
- [x] **03 · Consistent order** — `ConcurrentOrderingTests` runs 50 senders across 20 iterations. `LiveOrderEquivalenceTests` checks both clients against history.
- [x] **04 · Recovery** — `ClientRecoveryTests` checks overlapping live and paged delivery, missed pushes and out-of-order arrivals.
- [x] **MVP** — `Mvp_lost_ack_and_concurrent_catch_up_match_history_and_storage_twenty_times` passed all 20 rounds. The standalone demo passed on port 5241.
- [x] **Scale-out** — the two-server demo passed on ports 5001 and 5002 with the same ACK and ordered history.
- [x] **Browser** — desktop and mobile Chrome sessions verified registration, room invitations, chat, offline recovery, reload, removal and login.

### Browser smoke test

With the local site, Chrome and Node.js available, run these commands from the repository root. The test creates local test accounts and a room.

```sh
npm install --prefix .work/browser playwright@1.66.1
node tests/browser-smoke.cjs
```

## Automated testing with GitHub Actions

The [CI workflow](.github/workflows/ci.yml) runs on **every push to any branch or tag** and on pull requests when opened, reopened, or updated. It can also be started manually from the repository's **Actions** tab.

- **Build:** installs the SDK from `global.json`, restores dependencies, and builds the full solution in Release mode.
- **Configuration check:** verifies Docker availability and validates Compose using `.env.example`.
- **Tests:** runs all unit and integration tests. Testcontainers provides a disposable PostgreSQL database; no GitHub secrets or local user-secrets are required.
- **Reports:** saves TRX test results and Cobertura coverage files in a `test-results` artifact for 14 days, including reports produced before a test failure.
- **Failure handling:** a build or test failure marks the workflow as failed. The job has a 20-minute timeout.

To run the same build and tests locally with Docker running:

```sh
dotnet restore ReliableChat.sln
dotnet build ReliableChat.sln --configuration Release --no-restore
dotnet test ReliableChat.sln --configuration Release --no-build --no-restore --logger trx --collect "XPlat Code Coverage" --results-directory TestResults
```

### Database checks

With Docker running:

```sh
dotnet test ReliableChat.sln
dotnet ef migrations has-pending-model-changes --project src/ReliableChatServer
docker compose config --quiet
docker compose ps
```

Integration tests start their own disposable PostgreSQL container using Testcontainers and apply the checked-in migration through application startup. They do not use or reset your Compose database. Tests fail if Docker is unavailable; they are not silently skipped.

For unit tests alone:

```sh
dotnet test tests/ReliableChatServer.UnitTests
```

Outside Development, migrations must be applied explicitly before serving traffic:

```sh
dotnet ef database update --project src/ReliableChatServer
```

Provide the connection string through your deployment's environment or secret store. See [Microsoft's migration guidance](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying) for deployment options.

Stop the local database with `docker compose down`. Its named volume retains data. Changing the password in `.env` after the volume is initialized does not change the existing database password; keep credentials aligned or update the database role deliberately.

## Messaging and reconnect API

- **Connect:** `/hubs/chat`, authenticated with a JWT bearer token or hub-scoped `access_token` query parameter. REST accepts bearer headers only.
- **JoinRoom(roomId):** checks membership, subscribes the socket, and returns the latest room sequence number.
- **LeaveRoom(roomId):** unsubscribes this socket. Removal evicts local subscriptions and excludes revoked membership IDs from subsequent Redis broadcasts.
- **SendMessage({ roomId, clientMessageId, content }):** saves the message and room sequence in one transaction, broadcasts `ReceiveMessage` to subscribed members including the sender, and returns `{ messageId, sequenceNumber, createdAt, duplicate }` after commit.
- **History:** `GET /api/rooms/{roomId}/messages?afterSequence=0&limit=50`, members only. The cursor is exclusive and results are ordered by sequence.
- **Reconnect(roomId, lastSequence):** checks membership, subscribes the connection before querying, and returns `{ messages, hasMore }` after the exclusive sequence cursor. Repeat with the last returned sequence until `hasMore` is false. Buffer concurrent live pushes and discard already-applied sequence numbers.
- **Limits:** `Chat:MaxMessageLength` defaults to 4000, `Chat:PageSize` to 50, and `Chat:MaxPageSize` to 200. Requested page sizes above the maximum are capped; non-positive limits and negative cursors are rejected.
- **Errors:** hub failures use `FORBIDDEN`, `NOT_FOUND`, `CONFLICT`, `VALIDATION_FAILED`, or `INTERNAL_ERROR`; REST uses HTTP status codes and ProblemDetails.

Retry the same logical message using the same `clientMessageId`. The server returns the original ID, sequence, and timestamp with `duplicate = true`, saves no extra row, and re-broadcasts the stored content. Concurrent retries are resolved by the database retry-identity index. A live broadcast is best effort and its failure does not undo a committed message.

Concurrent socket pushes can arrive out of order or more than once. Clients must buffer by sequence and drop already-applied positions, including overlaps between live delivery and catch-up pages. The console and tests use the same ordering engine. See [message reliability, reconnect, and verification](Docs/Message-Reliability.md).

### Authorization review

| Entry point | Access check |
| --- | --- |
| Register, login, health | Public. Credentials validated on register and login. |
| Auth me, create room, my rooms | JWT user ID. Room list filtered by membership. |
| Add or remove a member | Owner only, except non-owners can remove themselves. |
| Member list, history, JoinRoom, Reconnect, SendMessage | JWT and room membership. Reconnect subscribes before reading. |
| LeaveRoom | Only the caller's tracked subscription. |

Messages are limited to 4,000 characters, passwords to 256. Lifecycle logs use identifiers and sequence numbers. WebSockets close when authentication expires.



## Project references

- [Planning document](Docs/Planning%20Document.pdf)
- [Reliability and recovery details](Docs/Message-Reliability.md)
- [Phase 1 setup](Docs/Phase-1.md) and [Phase 2–3 handoff](Docs/Phase-2-3.md)

## Cloud deployment

[Railway and Neon](Docs/Railway.md) host the browser client, API and PostgreSQL database. The service tracks `develop`, runs migrations at startup, and checks database health before serving traffic. Idle sleep is enabled to conserve free usage.

[Render](Docs/Render.md) and [Oracle Cloud](Docs/Cloud.md) are optional alternatives. Keep `RELAY_IP` unset when using Railway.
