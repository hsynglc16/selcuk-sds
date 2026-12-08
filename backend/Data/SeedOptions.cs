namespace SelcukSDS.Api.Data;

public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>true: demo dönem, bölüm başkanı, öğretim elemanları ve dersler de oluşturulur (yalnızca geliştirme).</summary>
    public bool Demo { get; set; }

    /// <summary>Demo hesaplarının ortak şifresi. Demo=true iken zorunludur; koda yazılmaz.</summary>
    public string? DemoPassword { get; set; }
}
