using Npgsql;

namespace SampleMvcApp.Data;

public static class DatabaseConnection
{
    public static string? FromConfiguration(IConfiguration configuration)
    {
        var value = configuration["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(value))
            value = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(value)) return null;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "postgres" && uri.Scheme != "postgresql"))
            return value;

        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
            SslMode = SslMode.Require
        };

        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        if (string.Equals(query["sslmode"], "disable", StringComparison.OrdinalIgnoreCase))
            builder.SslMode = SslMode.Disable;
        return builder.ConnectionString;
    }
}