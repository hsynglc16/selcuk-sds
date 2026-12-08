using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SelcukSDS.Api.Services;

namespace SelcukSDS.Api.Data;

public static class DatabaseInitializer
{
    private const int MaxAttempts = 10;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    /// <summary>Geliştirme ortamında PostgreSQL sunucusunun erişilebilir olup olmadığını hızlıca kontrol eder.</summary>
    public static bool CanConnectToPostgres(string connectionString)
    {
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            var host = string.IsNullOrWhiteSpace(builder.Host) ? "localhost" : builder.Host;
            var port = builder.Port > 0 ? builder.Port : 5432;

            using var client = new TcpClient();
            var connectTask = client.ConnectAsync(host, port);
            return connectTask.Wait(TimeSpan.FromMilliseconds(600)) && client.Connected;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Bekleyen migration'ları uygular ve başlangıç verisini yükler. Veritabanı hazır değilse yeniden dener.</summary>
    public static async Task InitializeAsync(IServiceProvider services, bool seed, SeedOptions seedOptions, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DatabaseInitializer));

        if (db.Database.IsRelational())
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await db.Database.MigrateAsync(ct);
                    logger.LogInformation("Veritabanı migration'ları uygulandı.");
                    break;
                }
                catch (Exception ex) when (attempt < MaxAttempts)
                {
                    logger.LogWarning(ex, "Veritabanına bağlanılamadı (deneme {Attempt}/{Max}). {Delay} sn sonra tekrar denenecek.",
                        attempt, MaxAttempts, RetryDelay.TotalSeconds);
                    await Task.Delay(RetryDelay, ct);
                }
            }
        }
        else
        {
            await db.Database.EnsureCreatedAsync(ct);
            logger.LogInformation("Yerel geliştirme modu: Bellek-içi (InMemory) veritabanı hazırlandı.");
        }

        if (seed)
        {
            await DbSeeder.SeedAsync(db, hasher, logger, seedOptions, ct);
        }
    }
}
