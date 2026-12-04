namespace Scraper.Infrastructure;

public sealed class RabbitOptions
{
    public const string SectionName = "RabbitMq";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string User { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";

    /// <summary>Messages a worker holds unacknowledged at once; also its in-process job concurrency.</summary>
    public ushort Prefetch { get; set; } = 2;
}

public sealed class RedisOptions
{
    public const string SectionName = "Redis";
    public string ConnectionString { get; set; } = "localhost:6379";
}

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "scraper-api";
    public string Audience { get; set; } = "scraper-clients";

    /// <summary>HMAC signing key, at least 32 characters. Supplied through the environment, never committed.</summary>
    public string Key { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public sealed class SitesOptions
{
    public const string SectionName = "Sites";

    /// <summary>Path of the sites JSON file; relative paths are resolved against the application base directory.</summary>
    public string ConfigPath { get; set; } = "config/sites.json";

    /// <summary>Optional second sites file (the local test sites used for benchmarks and demos); empty by default.</summary>
    public string ExtraConfigPath { get; set; } = "";
}
