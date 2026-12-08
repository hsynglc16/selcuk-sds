namespace SelcukSDS.Api.Common;

public static class EmailNormalizer
{
    /// <summary>E-postayı kültürden bağımsız olarak küçük harfe çevirir ve boşlukları temizler.</summary>
    public static string Normalize(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();
}
