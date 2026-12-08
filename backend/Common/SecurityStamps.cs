namespace SelcukSDS.Api.Common;

public static class SecurityStamps
{
    public static string New() => Guid.NewGuid().ToString("N");
}
