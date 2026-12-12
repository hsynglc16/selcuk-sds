using Npgsql;

namespace SelcukSDS.Api.Data;

/// <summary>
/// Render, Koyeb, Neon gibi servisler veritabanı adresini <c>postgresql://kullanici:sifre@host:port/db</c> biçiminde
/// DATABASE_URL ortam değişkeniyle verir. Npgsql bu biçimi doğrudan okumadığı için bağlantı cümlesine çevrilir.
/// </summary>
public static class DatabaseUrl
{
    public static string ToConnectionString(string databaseUrl)
    {
        var uri = new Uri(databaseUrl.Trim());
        if (uri.Scheme is not ("postgres" or "postgresql"))
        {
            throw new InvalidOperationException("DATABASE_URL postgres:// ya da postgresql:// ile başlamalıdır.");
        }

        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
        };

        // Bulut veritabanları şifreli bağlantı ister; adres içinde sslmode verilmişse o kullanılır.
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var sslMode = query["sslmode"];
        builder.SslMode = sslMode is null
            ? (uri.Host.Contains('.') ? SslMode.Require : SslMode.Prefer)
            : Enum.Parse<SslMode>(sslMode.Replace("-", ""), ignoreCase: true);
        return builder.ConnectionString;
    }
}
