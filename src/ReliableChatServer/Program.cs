using ReliableChatServer.Extensions;
using System.Diagnostics;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ReliableChatServer.Data;
using ReliableChatServer.Health;
using ReliableChatServer.Middleware;
using ReliableChatServer.Options;
using ReliableChatServer.Services.Implementations;
using ReliableChatServer.Services.Interfaces;
using ReliableChatServer.Constants;
using ReliableChatServer.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = false);

var neonUrl = builder.Configuration["NEON_DATABASE_URL"];
var connectionString = string.IsNullOrWhiteSpace(neonUrl)
    ? builder.Configuration.GetConnectionString("DefaultConnection")
    : NeonConnection.Parse(neonUrl);

if (string.IsNullOrWhiteSpace(connectionString))
throw new InvalidOperationException(
"ConnectionStrings:DefaultConnection is required. Configure user-secrets or ConnectionStrings__DefaultConnection.");

builder.Services.AddDbContext<AppDbContext>(
options => options.UseNpgsql(connectionString));

// JWT Options
var jwtOptions = builder.Configuration
.GetSection(JwtOptions.SectionName)
.Get<JwtOptions>() ?? new JwtOptions();

if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey) ||
Encoding.UTF8.GetByteCount(jwtOptions.SigningKey) < 32)
{
throw new InvalidOperationException(
"JWT SigningKey must contain at least 32 bytes. Configure it using user-secrets or environment variables.");
}

if (string.IsNullOrWhiteSpace(jwtOptions.Issuer) ||
string.IsNullOrWhiteSpace(jwtOptions.Audience) ||
jwtOptions.ExpiryMinutes <= 0)
{
throw new InvalidOperationException("JWT configuration is invalid.");
}

builder.Services.Configure<JwtOptions>(
builder.Configuration.GetSection(JwtOptions.SectionName));

// Token Service
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IPasswordHasher<ReliableChatServer.Models.User>,
    PasswordHasher<ReliableChatServer.Models.User>>();

// Authentication
builder.Services.AddScoped<IRoomService, RoomService>();
builder.Services.AddScoped<IRoomAccessService, RoomAccessService>();
builder.Services.AddScoped<IMessageService, MessageService>();
builder.Services.AddScoped<ISyncService, SyncService>();
builder.Services
.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
.AddJwtBearer(options =>
{
options.TokenValidationParameters = new TokenValidationParameters
{
ValidateIssuer = true,
ValidIssuer = jwtOptions.Issuer,

        ValidateAudience = true,
        ValidAudience = jwtOptions.Audience,

        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,

        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),

        ClockSkew = TimeSpan.FromSeconds(30)
    };
    options.Events = ChatHubJwtBearerEvents.Create();
});
builder.Services.AddAuthorization();

builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 64 * 1024);
builder.Services.AddControllers().AddJsonOptions(o => o.AllowInputFormatterExceptionMessages = false);
var signalR = builder.Services.AddSignalR(o => o.MaximumReceiveMessageSize = 32 * 1024);
var redis = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redis))
    signalR.AddStackExchangeRedis(redis);
builder.Services.AddSingleton(new RoomGroups(!string.IsNullOrWhiteSpace(redis)));
builder.Services.AddSingleton<IConnectionTracker, ConnectionTracker>();
builder.Services.AddOptions<ChatOptions>().BindConfiguration(ChatOptions.SectionName)
    .Validate(options => options.MaxMessageLength > 0 && options.MaxMessageLength <= StorageLimits.MessageContent,
        "Chat:MaxMessageLength must be positive and no greater than the schema content limit.")
    .Validate(options => options.PageSize > 0 && options.MaxPageSize > 0 && options.PageSize <= options.MaxPageSize,
        "Chat page sizes must be positive and PageSize must not exceed MaxPageSize.")
    .ValidateOnStart();
builder.Services.AddProblemDetails();

builder.Services.AddValidatorsFromAssemblyContaining<AppDbContext>();

builder.Services.AddHealthChecks()
.AddCheck<DatabaseHealthCheck>("postgresql");

var app = builder.Build();

var migrateOnly = args is ["--migrate"];
if (app.Environment.IsDevelopment() || migrateOnly || app.Configuration.GetValue<bool>("MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await database.Database.MigrateAsync();
    if (migrateOnly) return;
}

app.Use(async (context, next) =>
{
var timer = Stopwatch.StartNew();

using var logScope = app.Logger.BeginScope(
    new Dictionary<string, object?>
    {
        ["TraceId"] = context.TraceIdentifier
    });

try
{
    await next(context);
}
finally
{
    app.Logger.LogInformation(
        "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms",
        context.Request.Method,
        context.Request.Path.Value,
        context.Response.StatusCode,
        timer.ElapsedMilliseconds);
}
});

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseStatusCodePages();
var publicHost = app.Configuration["PublicHost"] ?? app.Configuration["RENDER_EXTERNAL_HOSTNAME"];
if (!string.IsNullOrEmpty(publicHost) && Uri.CheckHostName(publicHost) != UriHostNameType.Dns)
    throw new InvalidOperationException("PublicHost must be a DNS hostname.");
var sockets = app.Environment.IsDevelopment()
    ? "ws://localhost:* ws://127.0.0.1:*"
    : string.IsNullOrEmpty(publicHost) ? "" : $"wss://{publicHost}";
app.Use(async (context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy =
        $"default-src 'self'; connect-src 'self' {sockets}; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>(SignalREvents.HubPath, options => options.CloseOnAuthenticationExpiration = true);

// Frequent platform probes must not keep a serverless database awake.
app.MapGet("/live", () => Results.Text("OK"));
app.MapHealthChecks("/health");

await app.RunAsync();

public partial class Program;
