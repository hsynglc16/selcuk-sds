using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace SelcukSDS.Api.Data;

public static class DbContextExtensions
{
    /// <summary>Relational sağlayıcıda transaction açar; InMemory'de (testler) null döner.</summary>
    public static async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(this AppDbContext db, CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;

    /// <summary>Name of the violated unique constraint, or null when the error is not a unique violation.</summary>
    public static string? UniqueConstraintName(this DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg ? pg.ConstraintName ?? string.Empty : null;

    /// <summary>Database name of a unique index, read from the EF model (configuration or EF's default naming).</summary>
    public static string? UniqueIndexName<TEntity>(this AppDbContext db, params string[] properties) =>
        db.Model.FindEntityType(typeof(TEntity))?.GetIndexes()
            .FirstOrDefault(i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(properties))
            ?.GetDatabaseName();

    /// <summary>True when the save failed on the unique (CourseId, VersionNo) index of the outcome sets.</summary>
    public static bool IsOutcomeSetVersionClash(this AppDbContext db, DbUpdateException ex) =>
        ex.UniqueConstraintName() is string constraint &&
        constraint == db.UniqueIndexName<Domain.Entities.LearningOutcomeSet>(
            nameof(Domain.Entities.LearningOutcomeSet.CourseId), nameof(Domain.Entities.LearningOutcomeSet.VersionNo));
}
