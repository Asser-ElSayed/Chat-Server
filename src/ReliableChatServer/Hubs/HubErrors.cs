using Microsoft.AspNetCore.SignalR;
using ReliableChatServer.Exceptions;
using ReliableChatServer.Constants;

namespace ReliableChatServer.Hubs;

internal static class HubErrors
{
    public static async Task<T> ExecuteAsync<T>(Func<Task<T>> action, ILogger logger)
    {
        try { return await action(); }
        catch (ForbiddenException) { throw new HubException(HubErrorCodes.Forbidden); }
        catch (NotFoundException) { throw new HubException(HubErrorCodes.NotFound); }
        catch (ConflictException) { throw new HubException(HubErrorCodes.Conflict); }
        catch (ValidationException) { throw new HubException(HubErrorCodes.ValidationFailed); }
        catch (FluentValidation.ValidationException) { throw new HubException(HubErrorCodes.ValidationFailed); }
        catch (Exception exception)
        {
            logger.LogError("Hub operation failed ({ErrorType})", exception.GetType().Name);
            throw new HubException(HubErrorCodes.InternalError);
        }
    }
}
