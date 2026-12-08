using SelcukSDS.Api.Common;

namespace SelcukSDS.Tests.TestSupport;

internal sealed class FakeCurrentUser(int? userId) : ICurrentUser
{
    public bool IsAuthenticated => userId is not null;
    public int? UserId => userId;
    public int RequireUserId() => userId ?? throw new InvalidOperationException("No user.");
}
