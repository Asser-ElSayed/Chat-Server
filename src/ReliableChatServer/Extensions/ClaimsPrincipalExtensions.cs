using System.Security.Claims;

namespace ReliableChatServer.Extensions;

public static class ClaimsPrincipalExtensions
{
public static Guid GetUserId(this ClaimsPrincipal principal)
{
var userId =
principal.FindFirstValue("sub") ??
principal.FindFirstValue(ClaimTypes.NameIdentifier);

    if (!Guid.TryParse(userId, out var id))
    {
        throw new UnauthorizedAccessException(
            "The authenticated user ID is missing or invalid.");
    }

    return id;
}
}
