namespace ReliableChatServer.Exceptions;

public abstract class DomainException(string message) : Exception(message);
public sealed class NotFoundException(string message) : DomainException(message);
public sealed class ForbiddenException(string message) : DomainException(message);
public sealed class ConflictException(string message) : DomainException(message);

public sealed class ValidationException : DomainException
{
    public ValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = new Dictionary<string, string[]>(errors);
    }

    public IDictionary<string, string[]> Errors { get; }
}
