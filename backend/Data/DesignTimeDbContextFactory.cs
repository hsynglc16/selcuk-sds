using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SelcukSDS.Api.Data;

/// <summary>
/// `dotnet ef` komutları için tasarım zamanı fabrikası. Migration üretmek veritabanı bağlantısı gerektirmez.
/// Farklı bir bağlantı için SDS_DESIGN_CONNECTION ortam değişkeni kullanılabilir.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("SDS_DESIGN_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=selcuk_sds;Username=sds;Password=sds_password";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new AppDbContext(options);
    }
}
