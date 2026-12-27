using Npgsql;

namespace PortfolioApi.Data;

/// <summary>Resolves the Postgres connection string from whichever form the host provides.</summary>
public static class DatabaseConnection
{
    /// <summary>
    /// Resolves the Postgres connection string from configuration.
    /// Accepts DATABASE_URL (postgres://user:pass@host:port/db, the form Render and Heroku hand out)
    /// or ConnectionStrings:Default / CONNECTION_STRING (Npgsql key=value form).
    /// </summary>
    public static string Resolve(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL")
                          ?? configuration["DATABASE_URL"];

        if (!string.IsNullOrWhiteSpace(databaseUrl))
            return FromUrl(databaseUrl!);

        var plain = configuration.GetConnectionString("Default")
                    ?? Environment.GetEnvironmentVariable("CONNECTION_STRING");

        if (!string.IsNullOrWhiteSpace(plain))
            return plain!;

        if (environment.IsDevelopment())
            return "Host=localhost;Port=5432;Database=portfolio_api;Username=postgres;Password=postgres";

        throw new InvalidOperationException(
            "No database configured. Set DATABASE_URL (postgres://...) or ConnectionStrings__Default.");
    }

    /// <summary>Converts a `postgres://user:pass@host/db?sslmode=...` URL into the Npgsql key/value form.</summary>
    public static string FromUrl(string url)
    {
        if (!url.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            return url;

        var uri = new Uri(url);
        var userInfo = uri.UserInfo.Split(':', 2);

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty,
            Database = uri.AbsolutePath.TrimStart('/'),
            SslMode = ResolveSslMode(uri),
            Pooling = true,
            MaxPoolSize = 20
        };

        return builder.ConnectionString;
    }

    private static SslMode ResolveSslMode(Uri uri)
    {
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (!parts[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) || parts.Length < 2)
                continue;

            return parts[1].ToLowerInvariant() switch
            {
                "disable" => SslMode.Disable,
                "allow" => SslMode.Allow,
                "prefer" => SslMode.Prefer,
                "require" => SslMode.Require,
                "verify-ca" => SslMode.VerifyCA,
                "verify-full" => SslMode.VerifyFull,
                _ => SslMode.Require
            };
        }

        return uri.Host is "localhost" or "127.0.0.1" ? SslMode.Prefer : SslMode.Require;
    }
}
