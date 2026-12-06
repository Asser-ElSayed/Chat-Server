using System.Text.Json;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ReliableChatServer.Exceptions;
using ReliableChatServer.Middleware;

namespace ReliableChatServer.UnitTests;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Theory]
    [InlineData("not-found", 404)]
    [InlineData("forbidden", 403)]
    [InlineData("conflict", 409)]
    [InlineData("validation", 400)]
    [InlineData("fluent-validation", 400)]
    [InlineData("bad-request", 400)]
    [InlineData("unexpected", 500)]
    public async Task Failures_return_problem_details_without_leaking_internal_errors(string kind, int status)
    {
        Exception error = kind switch
        {
            "not-found" => new NotFoundException("Room not found."),
            "forbidden" => new ForbiddenException("Membership required."),
            "conflict" => new ConflictException("Username already exists."),
            "validation" => new ValidationException(new Dictionary<string, string[]>
            {
                ["Content"] = ["Content is required."]
            }),
            "fluent-validation" => new FluentValidation.ValidationException(
                [new ValidationFailure("Content", "Content is required.")]),
            "bad-request" => new BadHttpRequestException("internal parsing detail"),
            _ => new InvalidOperationException("secret database connection detail")
        };
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services, TraceIdentifier = "test-trace" };
        context.Request.Path = "/test";
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(_ => Task.FromException(error),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(status, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        var problem = document.RootElement;
        Assert.Equal(status, problem.GetProperty("status").GetInt32());
        Assert.Equal("/test", problem.GetProperty("instance").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));
        if (kind.Contains("validation"))
            Assert.Equal("Content is required.", problem.GetProperty("errors").GetProperty("Content")[0].GetString());
        if (error is DomainException)
            Assert.Equal(error.Message, problem.GetProperty("detail").GetString());
        else
            Assert.DoesNotContain(error.Message, problem.GetRawText());
        Assert.DoesNotContain("stackTrace", problem.GetRawText());
    }

    [Fact]
    public async Task Client_cancellation_does_not_become_a_server_error()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(_ => Task.FromCanceled(cancellation.Token),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(0, context.Response.Body.Length);
    }
}
