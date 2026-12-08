using System.Security.Claims;

namespace SelcukSDS.Api.Common;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    int? UserId { get; }
    int RequireUserId();
}

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public int? UserId =>
        int.TryParse(Principal?.FindFirstValue(AppClaimTypes.UserId), out var id) ? id : null;

    public int RequireUserId() =>
        UserId ?? throw new InvalidOperationException("Kimliği doğrulanmış kullanıcı bulunamadı.");
}
