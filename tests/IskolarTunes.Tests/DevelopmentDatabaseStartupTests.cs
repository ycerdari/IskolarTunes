using IskolarTunes.Data;

namespace IskolarTunes.Tests;

public class DevelopmentDatabaseStartupTests
{
    [Theory]
    [InlineData("localhost")]
    [InlineData("localhost,1433")]
    [InlineData("tcp:127.0.0.1,1433")]
    [InlineData(".\\SQLEXPRESS")]
    [InlineData("(localdb)\\MSSQLLocalDB")]
    [InlineData("(local)")]
    public void AllowsOptedInLocalDevelopment(string server)
        => Assert.True(DevelopmentDatabaseStartup.CanApplyMigrations(true, true, false, $"Server={server};Database=IskolarTunesTest"));

    [Theory]
    [InlineData("production.database.windows.net")]
    [InlineData("192.168.1.42")]
    [InlineData("localhost.example.com")]
    [InlineData("127.0.0.12")]
    public void NeverAutomaticallyMigratesRemoteServers(string server)
        => Assert.False(DevelopmentDatabaseStartup.CanApplyMigrations(true, true, false, $"Server={server};Database=IskolarTunesTest"));

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void RequiresDevelopmentOptInAndNoAzureRecovery(bool development, bool optedIn, bool recovery)
        => Assert.False(DevelopmentDatabaseStartup.CanApplyMigrations(development, optedIn, recovery,
            "Server=localhost;Database=IskolarTunesTest"));
}
