using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace SelcukSDS.Api.Data;

public static class DbContextExtensions
{
    /// <summary>Relational sağlayıcıda transaction açar; InMemory'de (testler) null döner.</summary>
    public static async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(this AppDbContext db, CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
}
