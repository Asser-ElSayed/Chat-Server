using System.Diagnostics;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ReliableChatServer.Data;
using ReliableChatServer.Health;
using ReliableChatServer.Middleware;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is required. Configure user-secrets or ConnectionStrings__DefaultConnection.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddValidatorsFromAssemblyContaining<AppDbContext>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgresql");

var app = builder.Build();

// Automatic schema changes are limited to local Development, as specified in the plan.
if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await database.Database.MigrateAsync();
}

app.Use(async (context, next) =>
{
    var timer = Stopwatch.StartNew();
    using var logScope = app.Logger.BeginScope(new Dictionary<string, object?>
    {
        ["TraceId"] = context.TraceIdentifier
    });
    try
    {
        await next(context);
    }
    finally
    {
        app.Logger.LogInformation("HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms",
            context.Request.Method, context.Request.Path.Value, context.Response.StatusCode, timer.ElapsedMilliseconds);
    }
});
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStatusCodePages();
app.MapControllers();
app.MapHealthChecks("/health");
await app.RunAsync();

// Allows integration tests to exercise real application startup.
public partial class Program;
