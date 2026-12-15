using Microsoft.AspNetCore.SignalR;
using ReliableChatServer.Exceptions;

namespace ReliableChatServer.Hubs;

internal static class HubErrors
{
    public static async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (ForbiddenException) { throw new HubException("FORBIDDEN"); }
        catch (NotFoundException) { throw new HubException("NOT_FOUND"); }
        catch (ConflictException) { throw new HubException("CONFLICT"); }
        catch (ValidationException) { throw new HubException("VALIDATION_FAILED"); }
        catch (FluentValidation.ValidationException) { throw new HubException("VALIDATION_FAILED"); }
    }
}
