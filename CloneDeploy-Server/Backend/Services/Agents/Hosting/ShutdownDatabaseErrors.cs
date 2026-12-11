using Npgsql;

namespace CloneDeploy_Server.Backend.Services;

internal static class ShutdownDatabaseErrors
{
    // EF's execution strategy can wrap the original connection failure.
    internal static bool IsUnavailable(Exception exception) => exception switch
    {
        PostgresException postgres => postgres.SqlState is "57P01" or "57P02" or "57P03",
        NpgsqlException postgres => postgres.IsTransient,
        InvalidOperationException { InnerException: { } inner } => IsUnavailable(inner),
        _ => false
    };
}
