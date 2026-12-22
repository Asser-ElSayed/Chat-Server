using Npgsql;
using ReliableChatServer.Data;

namespace ReliableChatServer.UnitTests;

public sealed class NeonConnectionTests
{
    [Fact]
    public void Parses_escaped_credentials_and_requires_verified_TLS()
    {
        var settings = new NpgsqlConnectionStringBuilder(NeonConnection.Parse(
            "postgresql://app:pa%3Bss%40%3A%2B@ep-test.eu-central-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require"));
        Assert.Equal("pa;ss@:+", settings.Password);
        Assert.Equal(5432, settings.Port);
        Assert.Equal("neondb", settings.Database);
        Assert.Equal(SslMode.VerifyFull, settings.SslMode);
        Assert.Equal(ChannelBinding.Require, settings.ChannelBinding);
    }

    [Theory]
    [InlineData("postgres://app:secret@example.org/db")]
    [InlineData("postgres://app:secret@host.neon.tech/")]
    [InlineData("https://app:secret@host.neon.tech/db")]
    public void Errors_do_not_echo_credentials(string url)
    {
        var error = Assert.Throws<InvalidOperationException>(() => NeonConnection.Parse(url));
        Assert.DoesNotContain("secret", error.Message);
    }
}
