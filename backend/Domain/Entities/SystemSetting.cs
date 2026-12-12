namespace SelcukSDS.Api.Domain.Entities;

/// <summary>
/// Sistem geneli teknik ayar (Sistem Admini ekranından). Gizli değerler <see cref="IsSecret"/> ile işaretlenir ve
/// veritabanında AES-GCM ile şifreli tutulur; API hiçbir zaman açık değeri geri döndürmez.
/// </summary>
public class SystemSetting
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public bool IsSecret { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public int? UpdatedById { get; set; }
}
