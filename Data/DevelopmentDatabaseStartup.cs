using Microsoft.Data.SqlClient;

namespace IskolarTunes.Data;

/// <summary>Limits opt-in startup migrations to local SQL Server development instances.</summary>
public static class DevelopmentDatabaseStartup
{
    public static bool CanApplyMigrations(bool isDevelopment, bool optedIn, bool onDemandRecovery, string connectionString)
        => isDevelopment && optedIn && !onDemandRecovery && IsLocalServer(connectionString);

    private static bool IsLocalServer(string connectionString)
    {
        var server = new SqlConnectionStringBuilder(connectionString).DataSource.Trim();
        if (server.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
            server = server[4..].Trim();
        if (server.StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase))
            return true;

        // SQL Server accepts host\instance and host,port forms.
        var host = server.Split(['\\', ','], 2)[0].Trim();
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("(local)", StringComparison.OrdinalIgnoreCase)
            || host.Equals(".", StringComparison.Ordinal)
            || host.Equals("127.0.0.1", StringComparison.Ordinal)
            || host.Equals("::1", StringComparison.Ordinal)
            || host.Equals("[::1]", StringComparison.Ordinal)
            || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }
}
