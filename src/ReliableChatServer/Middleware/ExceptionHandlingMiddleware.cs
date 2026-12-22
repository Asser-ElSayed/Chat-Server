using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ReliableChatServer.Exceptions;

namespace ReliableChatServer.Middleware;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The caller disconnected; there is no response to write.
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            var (status, title) = exception switch
            {
                NotFoundException => (404, "Not found"),
                ForbiddenException => (403, "Forbidden"),
                ConflictException => (409, "Conflict"),
                ValidationException => (400, "Validation failed"),
                FluentValidation.ValidationException => (400, "Validation failed"),
                BadHttpRequestException badRequest => (badRequest.StatusCode, "Invalid request"),
                _ => (500, "An unexpected error occurred")
            };

            if (status >= 500)
                logger.LogError("Request failure ({ErrorType}) TraceId {TraceId}", exception.GetType().Name, context.TraceIdentifier);
            else
                logger.LogWarning("Request rejected with {StatusCode} ({ErrorType}). TraceId: {TraceId}",
                    status, exception.GetType().Name, context.TraceIdentifier);

            ProblemDetails problem = exception switch
            {
                ValidationException validation => new ValidationProblemDetails(validation.Errors),
                FluentValidation.ValidationException validation => new ValidationProblemDetails(
                    validation.Errors.GroupBy(x => x.PropertyName).ToDictionary(
                        group => group.Key, group => group.Select(x => x.ErrorMessage).Distinct().ToArray())),
                _ => new ProblemDetails()
            };
            problem.Status = status;
            problem.Title = title;
            problem.Type = $"https://httpstatuses.com/{status}";
            problem.Detail = exception is DomainException ? exception.Message : null;
            problem.Instance = context.Request.Path;
            problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;

            context.Response.Clear();
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(problem, problem.GetType(),
                options: null, contentType: "application/problem+json",
                cancellationToken: context.RequestAborted);
        }
    }
}
