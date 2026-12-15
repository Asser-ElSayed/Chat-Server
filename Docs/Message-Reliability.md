# Message retry reliability

Retry identity is `(RoomId, SenderId, ClientMessageId)`. A retry returns the stored message ID, sequence, and timestamp with `Duplicate = true`; it never changes the original content or increments the room counter.

Concurrent requests first check for an existing row. If another request wins after that lookup, only a violation of `IX_Messages_RoomId_SenderId_ClientMessageId` triggers duplicate recovery. The losing transaction rolls back its counter increment, clears its failed tracked insert, and reads the committed winner. Other database failures remain failures.

Every successful send, including a duplicate retry, broadcasts the stored message. This heals a missed live push after a committed send. Recipients must apply messages by sequence and drop already-processed sequences; test clients exercise these rules. The production reconnect client is later Phase 5 work.

## Hub errors

Method failures return `HubException` with one of the following codes, defined in `HubErrorCodes`:

| Code | Meaning |
| --- | --- |
| `FORBIDDEN` | Caller is not permitted to access the room |
| `NOT_FOUND` | Room or message does not exist |
| `CONFLICT` | The operation conflicts with existing state |
| `VALIDATION_FAILED` | Invalid IDs, content, cursor, or other input |
| `INTERNAL_ERROR` | Unexpected server failure; details are logged only on the server |

Errors during authentication/connection establishment follow HTTP/SignalR authentication behavior. A live-broadcast failure after a committed save is logged and does not undo or suppress the saved message's ACK.

## Ordering and failure verification

- `ConcurrentOrderingTests` runs fifty parallel PostgreSQL sends twenty times per suite run. It verifies sequences `1..50`, unique ACK IDs, and the stored room counter.
- `LiveOrderEquivalenceTests` sends twenty messages per connected user concurrently. Both test conversations apply the planned sequence-buffering rules and must match each other and REST history exactly. This verifies the logical order; network arrival order itself is not guaranteed.
- `MessageFaultTests` discards an ACK and retries, injects a test-only exception immediately before transaction commit, and simulates a committed save that never reached broadcasting. It verifies one stored row per logical message and no counter gap after rollback.
- The concurrent-retry test uses a test-only SQL barrier so all fifty requests pass the initial missing-message lookup before any counter update executes. This forces the unique-violation recovery path.

Fault injectors and reference client ordering logic exist only in the test project. The production client and its persistent gap-recovery behavior remain later Phase 5 work.
