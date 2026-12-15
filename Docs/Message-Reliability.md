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
