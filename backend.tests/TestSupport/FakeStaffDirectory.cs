using SelcukSDS.Api.Services.Bologna;

namespace SelcukSDS.Tests.TestSupport;

/// <summary>In-memory university staff directory for tests.</summary>
public sealed class FakeStaffDirectory(params StaffDirectoryEntry[] entries) : IStaffDirectory
{
    public Task<IReadOnlyDictionary<string, StaffDirectoryEntry>> LoadAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, StaffDirectoryEntry>>(StaffDirectoryParser.Index(entries));
}
