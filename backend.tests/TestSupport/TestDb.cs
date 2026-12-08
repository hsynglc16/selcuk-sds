using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Data;

namespace SelcukSDS.Tests.TestSupport;

internal static class TestDb
{
    public static AppDbContext Create() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase($"sds-{Guid.NewGuid()}").Options);
}
