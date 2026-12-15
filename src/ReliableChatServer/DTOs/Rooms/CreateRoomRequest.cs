using System.ComponentModel.DataAnnotations;
using ReliableChatServer.Constants;

namespace ReliableChatServer.DTOs.Rooms;

public sealed class CreateRoomRequest
{
    [Required]
    [StringLength(StorageLimits.RoomName, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;
}