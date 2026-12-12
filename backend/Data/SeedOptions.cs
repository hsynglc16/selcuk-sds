namespace SelcukSDS.Api.Data;

public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>true: demo dönem, bölüm başkanı, öğretim elemanları ve dersler de oluşturulur (yalnızca geliştirme).</summary>
    public bool Demo { get; set; }

    /// <summary>Demo hesaplarının ortak şifresi. Demo=true iken zorunludur; koda yazılmaz.</summary>
    public string? DemoPassword { get; set; }

    /// <summary>
    /// İlk Dekanlık ve Bölüm Başkanı hesaplarının geçici şifresi (yalnızca ortam değişkeninden: Seed__InitialPassword).
    /// Boşsa rastgele üretilir ve bir kez log'a yazılır. Her iki durumda da ilk girişte şifre değiştirme zorunludur.
    /// </summary>
    public string? InitialPassword { get; set; }

    /// <summary>Canlı sistemde oluşturulacak ilk Bölüm Başkanı hesabının e-postası. Boş bırakılırsa oluşturulmaz.</summary>
    public string? InitialDepartmentHeadEmail { get; set; } = "bm.baskan@selcuk.edu.tr";

    /// <summary>İlk Bölüm Başkanının atanacağı bölüm kodu (BM, EEM, MM, ...).</summary>
    public string InitialDepartmentCode { get; set; } = "BM";

    public string InitialDepartmentHeadName { get; set; } = "Bölüm Başkanı";

    /// <summary>İlk Sistem Admini (Bilgi İşlem Yöneticisi) hesabı. Boş bırakılırsa oluşturulmaz.</summary>
    public string? InitialSystemAdminEmail { get; set; } = "sistem.admin@selcuk.edu.tr";
}
