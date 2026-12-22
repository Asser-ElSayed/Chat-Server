using Microsoft.AspNetCore.WebUtilities;
using Npgsql;

namespace ReliableChatServer.Data;

public static class NeonConnection
{
    public static string Parse(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("postgresql" or "postgres") || uri.HostNameType != UriHostNameType.Dns ||
            !uri.Host.EndsWith(".neon.tech", StringComparison.OrdinalIgnoreCase) ||
            uri.Fragment.Length != 0 || uri.AbsolutePath.Length < 2 || uri.AbsolutePath[1..].Contains('/'))
            throw InvalidUrl();

        var login = uri.UserInfo.Split(':', 2);
        if (login.Length != 2 || login[0].Length == 0 || login[1].Length == 0)
            throw InvalidUrl();

        // Map known settings explicitly. A URI option cannot disable certificate validation.
        var query = QueryHelpers.ParseQuery(uri.Query);
        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath[1..]),
            Username = Uri.UnescapeDataString(login[0]),
            Password = Uri.UnescapeDataString(login[1]),
            SslMode = SslMode.VerifyFull,
            ChannelBinding = query["channel_binding"] == "require" ? ChannelBinding.Require : ChannelBinding.Prefer,
            MaxPoolSize = 10,
            Timeout = 30
        };
        return settings.ConnectionString;
    }

    private static InvalidOperationException InvalidUrl() =>
        new("NEON_DATABASE_URL must be the direct PostgreSQL URL from Neon Connect.");
}
