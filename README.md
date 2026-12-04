# Reliable Socket Chat Server

A planned real-time chat backend for private rooms, built around a simple idea: **messages should stay safe, stay in order, and remain recoverable after a disconnect.**

> **Project status: folder scaffold and documentation only.** No application code, .NET projects, database, containers, or tests have been implemented. Everything below describes the intended system.

## Overview

- **Private conversations:** only room members can join, send messages, or read history.
- **Live delivery:** SignalR pushes new messages to connected members without polling.
- **Durable messages:** PostgreSQL saves a message before the server confirms it.
- **Safe retries:** sending the same logical message again does not create another stored message.
- **Consistent order:** every message receives a sequence number within its room.
- **Reconnect recovery:** returning clients fetch missed messages and combine them with live updates.
- **Backend first:** a console demo will demonstrate the system; a frontend is outside the MVP scope.

The design comes from the [planning document](Docs/Planning%20Document.pdf), especially its architecture and project structure sections.

## How the system will work

### 1. Sign in and join a private room

- A user registers or logs in through the REST API and receives a JWT access token.
- The user sends that token when calling protected endpoints or connecting to SignalR.
- A room creator becomes its owner and first member, and can add other members.
- The server checks membership before allowing room subscriptions, sending, history access, or reconnect recovery.
- Removing a member also removes their live connections from the room's SignalR group.

### 2. Send, save, and confirm a message

1. The client creates a **client message ID** for a new message.
2. The server checks authentication, membership, and message validity.
3. If the same room, sender, and client message ID already exist, the server returns the original message result.
4. Otherwise, one database transaction increments the room's sequence counter and saves the message.
5. After the transaction commits, the server can return an **ACK** (acknowledgment) and broadcast the stored message to the room.

**An ACK means the message was saved.** It does not mean every recipient has received or read it. Live broadcasts are best effort; stored history supports recovery.

### 3. Retry safely when a connection fails

- If a client loses an ACK, it retries using the **same client message ID**.
- A database uniqueness rule prevents a second stored copy, including simultaneous retries.
- The server returns the original message ID and sequence number, marked as a duplicate retry.
- The stored message can be broadcast again to recover a missed push; clients ignore sequence numbers they already processed.

### 4. Keep everyone in the same order

- Each room has its own sequence: **1, 2, 3, ...**
- Updating the room counter and saving its message happen in the same transaction.
- Concurrent senders wait on that room's counter, giving stored messages one agreed order.
- Live pushes can arrive out of order. Clients buffer them and display messages strictly by sequence.
- History uses the same sequence order, so live conversations and saved history agree.

### 5. Catch up after reconnecting

1. The client remembers its last processed sequence number for each room.
2. The server checks membership and subscribes the connection to live updates **before** querying missed messages.
3. The client fetches history in pages after its last processed sequence.
4. While catching up, it buffers live messages and combines both sources in sequence order.
5. It drops duplicates and requests another catch-up if a gap remains.

**Example:** Bob disconnects. Alice sends M1 and M2. Bob reconnects while Alice sends M3. Bob should end up with **M1, M2, M3**, once each and in order.

## Planned architecture

```mermaid
flowchart TD
    Client[Console clients / scripted demo]
    API[REST API: sign-in, rooms, members, history]
    Hub[SignalR hub: live messages and reconnect]
    Services[Application services: access checks, save, retry, order, sync]
    Data[Entity Framework Core + Npgsql]
    DB[(PostgreSQL)]

    Client -->|HTTPS + JWT| API
    Client <-->|WebSocket + JWT| Hub
    API --> Services
    Hub --> Services
    Services --> Data
    Data --> DB
```

- **Controllers and hub:** accept requests and delegate work to services.
- **Application services:** enforce room access and coordinate messaging rules.
- **PostgreSQL:** the source of truth for users, rooms, membership, messages, and ordering.
- **Client:** handles retries, sequence tracking, buffering, and recovery.
- **Optional Redis backplane:** forwards live events between server instances for the stretch goal. Durable state remains in PostgreSQL.

## Planned technology stack

| Technology | Purpose |
| --- | --- |
| C# / .NET 8 or later | Language and application platform |
| ASP.NET Core Web API | Authentication, rooms, membership, and history endpoints |
| SignalR | Live messaging and reconnect calls |
| PostgreSQL | Durable storage, transactions, and uniqueness rules |
| Entity Framework Core + Npgsql | Database access, mappings, and migrations |
| JWT Bearer + PasswordHasher | Access tokens and password hashing |
| xUnit + Testcontainers | Unit tests and integration tests against real PostgreSQL |
| Docker Compose | Local PostgreSQL; optional Redis later |
| Redis (stretch goal) | Live event delivery across multiple server instances |

## Repository structure

```text
Reliable Chat Server/
|-- README.md
|-- .gitignore
|-- Docs/
|   `-- Planning Document.pdf
|-- src/
|   `-- ReliableChatServer/
|       |-- Controllers/
|       |-- Hubs/
|       |-- Models/
|       |-- DTOs/
|       |   |-- Auth/
|       |   |-- Rooms/
|       |   `-- Messages/
|       |-- Data/
|       |   `-- Configurations/
|       |-- Services/
|       |   |-- Interfaces/
|       |   `-- Implementations/
|       |-- Middleware/
|       |-- Validators/
|       |-- Constants/
|       |-- Options/
|       `-- Migrations/
|-- tests/
|   |-- ReliableChatServer.UnitTests/
|   `-- ReliableChatServer.IntegrationTests/
`-- tools/
    `-- ReliableChatServer.DemoClient/
```

Empty folders contain a `.gitkeep` placeholder so they appear when the repository is cloned. Remove each placeholder when real files are added to its folder.

| Folder | Intended contents |
| --- | --- |
| `Docs/` | Planning and project documentation |
| `Controllers/` | REST endpoints for authentication, rooms, members, and history |
| `Hubs/` | SignalR chat hub and client event contracts |
| `Models/` | User, Room, RoomMember, and Message entities |
| `DTOs/` | Request and response shapes, grouped by feature |
| `Data/` and `Data/Configurations/` | Database context, entity mappings, indexes, and constraints |
| `Services/Interfaces/` | Contracts for authentication, tokens, rooms, room access, messaging, and synchronization |
| `Services/Implementations/` | Implementations of those service contracts |
| `Middleware/` | Shared HTTP error handling |
| `Validators/` | Request validation rules |
| `Constants/` | Shared names such as SignalR events |
| `Options/` | Typed JWT and chat settings |
| `Migrations/` | Future EF Core schema migrations |
| `tests/ReliableChatServer.UnitTests/` | Focused tests for service and validation behavior |
| `tests/ReliableChatServer.IntegrationTests/` | Database, API, live messaging, concurrency, and recovery tests |
| `tools/ReliableChatServer.DemoClient/` | Console clients and the scripted Alice/Bob demo |

## Planned delivery stages

- [ ] **1. Foundation:** create .NET projects, database mappings, constraints, and local database setup.
- [ ] **2. Identity and rooms:** registration, login, JWT validation, room ownership, and membership checks.
- [ ] **3. Live messaging:** room subscriptions, transactional saves, ACKs, broadcasts, and history.
- [ ] **4. Reliability:** safe retries, concurrent-send ordering, and failure scenarios.
- [ ] **5. Recovery:** paged catch-up, client buffering, duplicate filtering, and gap recovery.
- [ ] **6. Demo and delivery:** scripted acceptance scenario, final verification, and optional multi-instance Redis support.

## Running the project

**There is nothing to build or run yet.** This repository currently provides the folder layout and project explanation. Solution files, project files, application settings, Docker Compose configuration, migrations, and executable code will be added during implementation. Setup and run commands should be documented when those files exist.

## MVP boundaries

- **Included in the plan:** private rooms, authentication, persistent live messages, safe retries, ordering, recovery, and a console demo.
- **Stretch goal:** multiple server instances sharing PostgreSQL and a Redis backplane.
- **Outside the MVP:** frontend UI, attachments, typing indicators, read receipts, and message editing or deletion.
