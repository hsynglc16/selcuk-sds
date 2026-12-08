using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SelcukSDS.Api.Data;

namespace SelcukSDS.Tests.TestSupport;

internal static class TestDb
{
    public static AppDbContext Create(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"sds-{Guid.NewGuid()}")
            .AddInterceptors(interceptors)
            .Options);
}
