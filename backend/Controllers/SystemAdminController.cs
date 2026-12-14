using System.Diagnostics;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SelcukSDS.Api.Common;
using SelcukSDS.Api.Contracts;
using SelcukSDS.Api.Data;
using SelcukSDS.Api.Domain;
using SelcukSDS.Api.Domain.Entities;
using SelcukSDS.Api.Services;
using SelcukSDS.Api.Services.Ai;
using SelcukSDS.Api.Services.Audit;
using SelcukSDS.Api.Services.Bologna;
using SelcukSDS.Api.Services.SystemAdmin;

namespace SelcukSDS.Api.Controllers;

/// <summary>
/// Bilgi İşlem Yöneticisi (Sistem Admini, hoca geri bildirimi madde 12): Dekanlık/müdürlük ve sistem admini hesaplarını
/// oluşturur, yönetici rolünü verir/alır, yönetici hesaplarının şifresini sıfırlar ve teknik ayarları (yapay zekâ API anahtarı)
/// yönetir. Akademik veriye (ders, sınav, not, rapor) erişim yetkisi yoktur.
/// </summary>
[Route("api/system-admin")]
[Authorize(Policy = Policies.SystemAdmin)]
public sealed class SystemAdminController(
    AppDbContext db,
    ICurrentUser currentUser,
    ITemporaryPasswordService temporaryPasswords,
    IAuditLogger audit,
    AiRuntimeSettings aiSettings,
    SettingsProtector protector,
    IGeminiClient gemini,
    BolognaSourceSettings bolognaSource,
    IBolognaClient bologna,
    IStaffDirectory staffDirectory,
    IWebHostEnvironment environment) : ApiControllerBase
{
    private const string EntityUser = nameof(User);

    // ---------- Yönetici hesapları ----------

    /// <summary>Dekanlık, bölüm başkanı ve sistem admini hesapları (akademik veri içermez).</summary>
    [HttpGet("accounts")]
    public async Task<ActionResult<IReadOnlyList<AdminAccountDto>>> Accounts(CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsSystemAdmin || u.RoleAssignments.Any(a => a.RevokedAt == null))
            .OrderByDescending(u => u.IsSystemAdmin).ThenBy(u => u.FullName)
            .Select(u => new
            {
                u.Id, u.FullName, u.Email, u.PersonnelId, u.IsActive, u.MustChangePassword, u.IsSystemAdmin, u.CreatedAt,
                Faculty = u.RoleAssignments.Any(a => a.RevokedAt == null && a.Role == OrgRole.FacultyManagement),
                Heads = u.RoleAssignments.Where(a => a.RevokedAt == null && a.Role == OrgRole.DepartmentHead && a.Department != null)
                    .Select(a => a.Department!.Name).ToList()
            })
            .ToListAsync(ct);

        return Ok(users.Select(u => new AdminAccountDto(u.Id, u.FullName, u.Email, u.PersonnelId, u.IsActive, u.MustChangePassword,
            u.Faculty, u.IsSystemAdmin, u.Heads, u.CreatedAt)).ToList());
    }

    /// <summary>Yeni Dekanlık (müdürlük) veya Sistem Admini hesabı; geçici şifreyle, ilk girişte değiştirme zorunlu.</summary>
    [HttpPost("accounts")]
    public async Task<ActionResult<CreateUserResponse>> CreateAccount([FromBody] CreateManagerRequest request, CancellationToken ct)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.FullName)) errors.Add("Ad soyad zorunludur.");
        if (string.IsNullOrWhiteSpace(request.PersonnelId)) errors.Add("Personel numarası zorunludur.");
        var email = EmailNormalizer.Normalize(request.Email ?? string.Empty);
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) errors.Add("Geçerli bir e-posta adresi girin.");
        var isAdmin = string.Equals(request.Role, "SystemAdmin", StringComparison.OrdinalIgnoreCase);
        if (!isAdmin && !string.Equals(request.Role, "FacultyManagement", StringComparison.OrdinalIgnoreCase))
            errors.Add("Rol \"FacultyManagement\" veya \"SystemAdmin\" olmalıdır.");
        if (errors.Count > 0) return ValidationFailure(errors);

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return Failure(ServiceErrorType.Conflict, "Bu e-posta adresiyle kayıtlı bir kullanıcı var. Var olan kullanıcıya rolü listeden verin.");
        var personnelId = request.PersonnelId.Trim();
        if (await db.Users.AnyAsync(u => u.PersonnelId == personnelId, ct))
            return Failure(ServiceErrorType.Conflict, "Bu personel numarasıyla kayıtlı bir kullanıcı var.");

        var faculty = await db.Faculties.OrderBy(f => f.Id).FirstOrDefaultAsync(ct);
        if (!isAdmin && faculty is null) return Failure(ServiceErrorType.Validation, "Sistemde fakülte tanımlı değil.");

        var actorId = currentUser.RequireUserId();
        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PersonnelId = personnelId,
            Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
            IsSystemAdmin = isAdmin,
            CreatedAt = DateTime.UtcNow
        };
        var temporary = temporaryPasswords.IssueTo(user, DateTime.UtcNow);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        if (!isAdmin)
        {
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                UserId = user.Id, Role = OrgRole.FacultyManagement, FacultyId = faculty!.Id, AssignedById = actorId
            });
        }

        audit.Record(AuditActions.AdminManagerCreated, EntityUser, user.Id,
            newValues: new { user.Email, user.FullName, Rol = isAdmin ? "Sistem Admini" : "Dekanlık" });
        await db.SaveChangesAsync(ct);

        var dto = await UsersProjection(user.Id, ct);
        return Ok(new CreateUserResponse(dto, temporary, user.TempPasswordExpiresAt!.Value));
    }

    /// <summary>Var olan bir kullanıcıya Dekanlık rolünü verir ya da alır.</summary>
    [HttpPut("accounts/{id:int}/faculty-management")]
    public async Task<ActionResult<AdminAccountDto>> SetFacultyManagement(int id, [FromBody] SetFacultyManagementRequest request, CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.RoleAssignments).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");

        var actorId = currentUser.RequireUserId();
        var active = user.RoleAssignments.Where(a => a.RevokedAt == null && a.Role == OrgRole.FacultyManagement).ToList();
        if (request.Enabled && active.Count == 0)
        {
            var faculty = await db.Faculties.OrderBy(f => f.Id).FirstAsync(ct);
            db.UserRoleAssignments.Add(new UserRoleAssignment
            {
                UserId = user.Id, Role = OrgRole.FacultyManagement, FacultyId = faculty.Id, AssignedById = actorId
            });
        }
        else if (!request.Enabled && active.Count > 0)
        {
            // No "last Dekanlık" guard here: the System Admin can always open a new Dekanlık account.
            foreach (var a in active)
            {
                a.RevokedAt = DateTime.UtcNow;
                a.RevokedById = actorId;
            }
        }
        else
        {
            return await AccountAsync(id, ct);
        }

        user.SecurityStamp = SecurityStamps.New();
        audit.Record(AuditActions.AdminRoleChanged, EntityUser, user.Id,
            oldValues: new { Dekanlik = !request.Enabled }, newValues: new { Dekanlik = request.Enabled });
        await db.SaveChangesAsync(ct);
        return await AccountAsync(id, ct);
    }

    /// <summary>
    /// Yönetici hesabının (Dekanlık, Bölüm Başkanı, Sistem Admini) şifresini sıfırlar. Öğretim elemanlarının şifresi
    /// akademik birimde (bölüm başkanlığı / dekanlık) sıfırlanır.
    /// </summary>
    [HttpPost("accounts/{id:int}/reset-password")]
    public async Task<ActionResult<TemporaryPasswordResponse>> ResetPassword(int id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        var isManager = user.IsSystemAdmin || await db.UserRoleAssignments.AnyAsync(a => a.UserId == id && a.RevokedAt == null, ct);
        if (!isManager)
            return Failure(ServiceErrorType.Forbidden,
                "Sistem Admini yalnızca yönetici hesaplarının şifresini sıfırlar. Öğretim elemanı şifreleri Bölüm Başkanlığından sıfırlanır.",
                ErrorCodes.ForbiddenScope);
        if (id == currentUser.RequireUserId())
            return Failure(ServiceErrorType.Validation, "Kendi şifrenizi “Şifre Değiştir” ekranından değiştirin.");

        var temporary = temporaryPasswords.IssueTo(user, DateTime.UtcNow);
        audit.Record(AuditActions.AdminPasswordReset, EntityUser, user.Id, newValues: new { user.Email });
        await db.SaveChangesAsync(ct);
        return Ok(new TemporaryPasswordResponse(user.Id, temporary, user.TempPasswordExpiresAt!.Value));
    }

    [HttpPost("accounts/{id:int}/active")]
    public async Task<ActionResult<AdminAccountDto>> SetActive(int id, [FromQuery] bool value, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        if (id == currentUser.RequireUserId()) return Failure(ServiceErrorType.Validation, "Kendi hesabınızı pasifleştiremezsiniz.");
        if (!value && user.IsSystemAdmin && await db.Users.CountAsync(u => u.IsSystemAdmin && u.IsActive && u.Id != id, ct) == 0)
            return Failure(ServiceErrorType.Conflict, "Sistemde en az bir etkin Sistem Admini kalmalıdır.");

        if (user.IsActive != value)
        {
            user.IsActive = value;
            user.SecurityStamp = SecurityStamps.New();
            audit.Record(value ? AuditActions.UserActivated : AuditActions.UserDeactivated, EntityUser, user.Id,
                oldValues: new { IsActive = !value }, newValues: new { IsActive = value });
            await db.SaveChangesAsync(ct);
        }

        return await AccountAsync(id, ct);
    }

    /// <summary>Yönetici hesabını (Dekanlık, Bölüm Başkanı, Sistem Admini) siler; geçmişi olan hesap silinmez.</summary>
    [HttpDelete("accounts/{id:int}")]
    public async Task<IActionResult> DeleteAccount(int id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return Failure(ServiceErrorType.NotFound, "Kullanıcı bulunamadı.");
        var isManager = user.IsSystemAdmin || await db.UserRoleAssignments.AnyAsync(a => a.UserId == id && a.RevokedAt == null, ct);
        if (!isManager)
            return Failure(ServiceErrorType.Forbidden,
                "Sistem Admini yalnızca yönetici hesaplarını siler. Öğretim elemanı hesapları akademik birimde yönetilir.",
                ErrorCodes.ForbiddenScope);

        if (await UserAccounts.DeleteAsync(db, audit, user, currentUser.RequireUserId(), ct, keepLastDean: false) is { } error)
            return Failure(error.Type, error.Message);
        return NoContent();
    }

    // ---------- Bölüm başkanları ----------

    /// <summary>
    /// Teknoloji Fakültesi dekanı ve bölüm başkanları. Hesabı olmayan dekan ve başkanların adı, unvanı ve e-postası
    /// selcuk.edu.tr telefon rehberindeki görev bilgisinden ("Dekan", "Bölüm Başkanı") doldurulur; rehberde yoksa ya da
    /// rehbere ulaşılamazsa elle girilir. Rehberde başkanı olup sistemde henüz olmayan bölüm de listelenir (bölüm
    /// kimliği boş): hesap, Dekanlık bölümü ekledikten sonra açılır.
    /// </summary>
    [HttpGet("department-heads")]
    public async Task<ActionResult<DepartmentHeadsDto>> DepartmentHeads(CancellationToken ct)
    {
        var departments = await db.Departments.AsNoTracking().Where(d => d.IsActive).OrderBy(d => d.Name)
            .Select(d => new
            {
                d.Id, d.Name, d.BolognaProgramId,
                Head = db.UserRoleAssignments
                    .Where(a => a.DepartmentId == d.Id && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null)
                    .Select(a => new { a.User.FullName, a.User.Email })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
        var currentDean = await db.UserRoleAssignments.AsNoTracking()
            .Where(a => a.Role == OrgRole.FacultyManagement && a.RevokedAt == null)
            .OrderBy(a => a.Id)
            .Select(a => new { a.User.FullName, a.User.Email })
            .FirstOrDefaultAsync(ct);

        IReadOnlyList<StaffDirectoryEntry>? directory;
        try
        {
            directory = (await staffDirectory.LoadAsync(ct)).Values.DistinctBy(e => e.Email).ToList();
        }
        catch (BolognaUnavailableException)
        {
            directory = null;
        }

        var missing = directory is null ? DepartmentHeadSource.Unavailable : DepartmentHeadSource.NotInDirectory;
        var heads = directory?.Where(StaffDirectoryParser.IsTechnologyDepartmentHead).ToList() ?? [];

        DeanRowDto dean;
        if (currentDean is not null)
        {
            dean = new DeanRowDto(DepartmentHeadSource.HasHead, currentDean.FullName, currentDean.Email, null, null, null);
        }
        else
        {
            var found = directory?.FirstOrDefault(StaffDirectoryParser.IsTechnologyDean);
            dean = found is null
                ? new DeanRowDto(missing, null, null, null, null, null)
                : new DeanRowDto(DepartmentHeadSource.Directory, null, null, found.FullName, found.Title, found.Email);
        }

        var rows = new List<DepartmentHeadRowDto>();
        foreach (var d in departments)
        {
            var found = heads.FirstOrDefault(h => SameDepartment(h.Unit, d.Name, d.BolognaProgramId));
            if (found is not null) heads.Remove(found);
            if (d.Head is not null)
                rows.Add(new DepartmentHeadRowDto(d.Id, d.Name, DepartmentHeadSource.HasHead, d.Head.FullName, d.Head.Email, null, null, null));
            else if (found is not null)
                rows.Add(new DepartmentHeadRowDto(d.Id, d.Name, DepartmentHeadSource.Directory, null, null, found.FullName, found.Title, found.Email));
            else
                rows.Add(new DepartmentHeadRowDto(d.Id, d.Name, missing, null, null, null, null, null));
        }

        rows.AddRange(heads.OrderBy(h => h.Unit).Select(h => new DepartmentHeadRowDto(
            null, h.Unit ?? "—", DepartmentHeadSource.Directory, null, null, h.FullName, h.Title, h.Email)));
        return Ok(new DepartmentHeadsDto(dean, rows));
    }

    /// <summary>Directory unit name vs. a department: same name (case, accents and punctuation ignored) or same Bologna program.</summary>
    private static bool SameDepartment(string? unit, string departmentName, string? bolognaProgramId)
    {
        if (string.IsNullOrWhiteSpace(unit)) return false;
        var key = NameKey(unit);
        if (key == NameKey(departmentName)) return true;
        return bolognaProgramId is not null && DbSeeder.TechnologyDepartments.Any(t =>
            NameKey(t.Name) == key && string.Equals(t.BolognaProgramId, BolognaPrograms.Normalize(bolognaProgramId), StringComparison.OrdinalIgnoreCase));
    }

    private static string NameKey(string name) =>
        new(BolognaHtmlParser.Fold(name).Where(char.IsLetterOrDigit).ToArray());

    /// <summary>Bölüm başkanı hesabı açar (geçici şifre, ilk girişte değiştirme zorunlu) ve bölüme başkan atar.</summary>
    [HttpPost("department-heads")]
    public async Task<ActionResult<CreateUserResponse>> CreateDepartmentHead([FromBody] CreateDepartmentHeadRequest request, CancellationToken ct)
    {
        if (!await db.Departments.AnyAsync(d => d.Id == request.DepartmentId && d.IsActive, ct))
            return Failure(ServiceErrorType.Validation, "Bölüm bulunamadı veya pasif.");
        if (await db.UserRoleAssignments.AnyAsync(
                a => a.DepartmentId == request.DepartmentId && a.Role == OrgRole.DepartmentHead && a.RevokedAt == null, ct))
            return Failure(ServiceErrorType.Conflict, "Bu bölümün zaten aktif bir başkanı var.");

        var fields = new SaveUserRequest
        {
            PersonnelId = request.PersonnelId,
            FullName = request.FullName,
            Title = request.Title,
            Email = request.Email,
            HomeDepartmentId = request.DepartmentId
        };
        if (await UserAccounts.ValidateAsync(db, fields, existingUserId: null, ct) is { } invalid)
            return Failure(invalid.Type, invalid.Message);

        var (user, temporaryPassword) = await UserAccounts.CreateHeadAccountAsync(
            db, temporaryPasswords, audit, currentUser.RequireUserId(), fields, request.DepartmentId, ct);
        return Ok(new CreateUserResponse(await UsersProjection(user.Id, ct), temporaryPassword, user.TempPasswordExpiresAt!.Value));
    }

    // ---------- Yapay zekâ ayarları ----------

    [HttpGet("ai-settings")]
    public async Task<ActionResult<AiSettingsDto>> GetAiSettings(CancellationToken ct) => Ok(await AiDtoAsync(ct));

    /// <summary>API anahtarı veritabanında şifreli tutulur ve hiçbir zaman açık olarak geri döndürülmez.</summary>
    [HttpPut("ai-settings")]
    public async Task<ActionResult<AiSettingsDto>> UpdateAiSettings([FromBody] UpdateAiSettingsRequest request, CancellationToken ct)
    {
        var actorId = currentUser.RequireUserId();
        var changes = new List<string>();

        if (request.ClearKey)
        {
            var existing = await db.SystemSettings.FindAsync([AiRuntimeSettings.ApiKeySetting], ct);
            if (existing is not null)
            {
                db.SystemSettings.Remove(existing);
                changes.Add("API anahtarı silindi");
            }
        }
        else if (!string.IsNullOrWhiteSpace(request.ApiKey))
        {
            var key = request.ApiKey.Trim();
            if (key.Length < 20 || key.Any(char.IsWhiteSpace))
                return ValidationFailure(["API anahtarı geçersiz görünüyor (boşluk içermemeli, en az 20 karakter olmalı)."]);
            await UpsertAsync(AiRuntimeSettings.ApiKeySetting, protector.Protect(key), secret: true, actorId, ct);
            changes.Add("API anahtarı güncellendi");
        }

        if (request.Model is not null)
        {
            var model = request.Model.Trim();
            if (model.Length > 0 && (model.Length > 80 || !model.All(c => char.IsLetterOrDigit(c) || c is '-' or '.' or '_')))
                return ValidationFailure(["Model adı yalnızca harf, rakam, '-', '.', '_' içerebilir."]);
            if (model.Length == 0)
            {
                var existing = await db.SystemSettings.FindAsync([AiRuntimeSettings.ModelSetting], ct);
                if (existing is not null) db.SystemSettings.Remove(existing);
                changes.Add("Model varsayılana döndü");
            }
            else
            {
                await UpsertAsync(AiRuntimeSettings.ModelSetting, model, secret: false, actorId, ct);
                changes.Add($"Model: {model}");
            }
        }

        if (changes.Count > 0)
        {
            // Denetim kaydına anahtarın kendisi değil, yalnızca yapılan değişiklik yazılır.
            audit.Record(AuditActions.SystemSettingChanged, "SystemSetting", "Ai", newValues: new { Degisiklik = changes });
            await db.SaveChangesAsync(ct);
            aiSettings.Invalidate();
        }

        return Ok(await AiDtoAsync(ct));
    }

    /// <summary>Kısa bir istekle anahtarın ve modelin çalıştığını doğrular (kişisel veri gönderilmez).</summary>
    [HttpPost("ai-settings/test")]
    public async Task<ActionResult<AiTestResultDto>> TestAi(CancellationToken ct)
    {
        if (!gemini.IsConfigured)
            return Ok(new AiTestResultDto(false, "API anahtarı tanımlı değil. Sistem manuel modda çalışır.", gemini.Model, null));

        var schema = new JsonObject
        {
            ["type"] = "OBJECT",
            ["properties"] = new JsonObject { ["durum"] = new JsonObject { ["type"] = "STRING" } },
            ["required"] = new JsonArray { "durum" }
        };
        var watch = Stopwatch.StartNew();
        try
        {
            var response = await gemini.GenerateJsonAsync(new GeminiRequest("Bağlantı testi. durum alanına yalnızca \"tamam\" yaz.", schema), ct);
            return Ok(new AiTestResultDto(true, "Yapay zekâ servisi yanıt verdi.", response.Model, watch.ElapsedMilliseconds));
        }
        catch (AiUpstreamException e)
        {
            return Ok(new AiTestResultDto(false, e.Message, gemini.Model, watch.ElapsedMilliseconds));
        }
    }

    // ---------- Bologna kaynak adresi ----------

    [HttpGet("bologna-settings")]
    public async Task<ActionResult<BolognaSourceDto>> GetBolognaSettings(CancellationToken ct) => Ok(await BolognaDtoAsync(ct));

    /// <summary>
    /// Bologna sitesinin adresi. Site adresi değişirse kod değiştirmeden buradan güncellenir; tüm aktarımlar
    /// (ders listesi, ders ayrıntısı, öğrenim çıktıları, öğretim elemanları) yeni adresten okunur. Boş: yerleşik adres.
    /// </summary>
    [HttpPut("bologna-settings")]
    public async Task<ActionResult<BolognaSourceDto>> UpdateBolognaSettings([FromBody] UpdateBolognaSourceRequest request, CancellationToken ct)
    {
        var old = bolognaSource.BaseUrl;
        var wasCustom = bolognaSource.IsCustom;
        string next;
        if (string.IsNullOrWhiteSpace(request.BaseUrl))
        {
            if (!wasCustom) return Ok(await BolognaDtoAsync(ct)); // already the default: nothing to change or log
            var existing = await db.SystemSettings.FindAsync([BolognaSourceSettings.BaseUrlSetting], ct);
            if (existing is not null) db.SystemSettings.Remove(existing);
            next = BolognaSourceSettings.DefaultBaseUrl;
        }
        else
        {
            if (!BolognaSourceSettings.TryNormalize(request.BaseUrl, out var normalized, out var error))
                return ValidationFailure([error]);
            if (normalized == old) return Ok(await BolognaDtoAsync(ct)); // same address: no write, no audit entry
            await UpsertAsync(BolognaSourceSettings.BaseUrlSetting, normalized, secret: false, currentUser.RequireUserId(), ct);
            next = normalized;
        }

        audit.Record(AuditActions.SystemSettingChanged, "SystemSetting", "Bologna",
            oldValues: new { BolognaAdresi = old }, newValues: new { BolognaAdresi = next });
        await db.SaveChangesAsync(ct);
        bolognaSource.Invalidate();
        return Ok(await BolognaDtoAsync(ct));
    }

    /// <summary>
    /// Verilen (ya da kayıtlı) adreste bir programın ders listesini okumayı dener; kaç ders okunduğunu ya da
    /// anlaşılır hatayı döndürür. Hiçbir veri kaydedilmez.
    /// </summary>
    [HttpPost("bologna-settings/test")]
    public async Task<ActionResult<BolognaSourceTestDto>> TestBologna([FromBody] TestBolognaSourceRequest? request, CancellationToken ct)
    {
        string baseUrl;
        if (string.IsNullOrWhiteSpace(request?.BaseUrl)) baseUrl = bolognaSource.BaseUrl;
        else if (!BolognaSourceSettings.TryNormalize(request.BaseUrl, out baseUrl, out var error)) return ValidationFailure([error]);

        var programId = string.IsNullOrWhiteSpace(request?.ProgramId)
            ? await db.Departments.AsNoTracking().Where(d => d.IsActive && d.BolognaProgramId != null && d.BolognaProgramId != "")
                .OrderBy(d => d.Id).Select(d => d.BolognaProgramId).FirstOrDefaultAsync(ct)
            : request.ProgramId.Trim();
        if (string.IsNullOrWhiteSpace(programId))
            return Ok(new BolognaSourceTestDto(false, "Denenecek program yok: hiçbir bölüme Bologna program kimliği tanımlanmamış.", baseUrl, null, 0, null));

        var watch = Stopwatch.StartNew();
        string html;
        try
        {
            html = await bologna.GetCourseListHtmlAsync(baseUrl, programId, ct);
        }
        catch (BolognaUnavailableException e)
        {
            return Ok(new BolognaSourceTestDto(false, $"{baseUrl} adresine ulaşılamadı ({e.Message}).", baseUrl, programId, 0, watch.ElapsedMilliseconds));
        }

        int count;
        try
        {
            count = BolognaHtmlParser.ParseCourseList(html).Count;
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            count = 0;
        }

        return count > 0
            ? Ok(new BolognaSourceTestDto(true, $"Bağlantı başarılı: {baseUrl} adresinde {programId} programının {count} dersi okundu.", baseUrl, programId, count, watch.ElapsedMilliseconds))
            : Ok(new BolognaSourceTestDto(false,
                $"{baseUrl} yanıt verdi ama {programId} programının ders listesi okunamadı. Adres yanlış olabilir ya da sitenin sayfa yapısı değişmiş olabilir; " +
                "yapı değiştiyse yazılımın güncellenmesi gerekir.", baseUrl, programId, 0, watch.ElapsedMilliseconds));
    }

    // ---------- Sistem bilgisi ----------

    [HttpGet("system-info")]
    public async Task<ActionResult<SystemInfoDto>> SystemInfo(CancellationToken ct)
    {
        var provider = db.Database.ProviderName ?? "?";
        int applied = 0, pending = 0;
        if (db.Database.IsRelational())
        {
            applied = (await db.Database.GetAppliedMigrationsAsync(ct)).Count();
            pending = (await db.Database.GetPendingMigrationsAsync(ct)).Count();
        }

        var since = DateTime.UtcNow.AddDays(-7);
        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0";
        return Ok(new SystemInfoDto(
            environment.EnvironmentName,
            version.Split('+')[0],
            provider.Contains("Npgsql") ? "PostgreSQL" : provider,
            applied,
            pending,
            await db.Users.CountAsync(u => u.IsActive, ct),
            await db.Faculties.CountAsync(ct),
            await db.Departments.CountAsync(ct),
            await db.ErrorLogs.CountAsync(e => e.OccurredAt >= since, ct),
            aiSettings.KeySource.ToString(),
            DateTime.UtcNow));
    }

    // ---------- yardımcılar ----------

    private async Task UpsertAsync(string key, string value, bool secret, int actorId, CancellationToken ct)
    {
        var row = await db.SystemSettings.FindAsync([key], ct);
        if (row is null)
        {
            row = new SystemSetting { Key = key };
            db.SystemSettings.Add(row);
        }

        row.Value = value;
        row.IsSecret = secret;
        row.UpdatedAt = DateTime.UtcNow;
        row.UpdatedById = actorId;
    }

    private async Task<AiSettingsDto> AiDtoAsync(CancellationToken ct)
    {
        var rows = await db.SystemSettings.AsNoTracking()
            .Where(s => s.Key == AiRuntimeSettings.ApiKeySetting || s.Key == AiRuntimeSettings.ModelSetting)
            .OrderByDescending(s => s.UpdatedAt).ToListAsync(ct);
        var last = rows.FirstOrDefault();
        string? by = null;
        if (last?.UpdatedById is int uid)
            by = await db.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return new AiSettingsDto(aiSettings.KeySource.ToString(), aiSettings.MaskedKey, aiSettings.StoredKeyUnreadable,
            aiSettings.Model, GeminiOptions.DefaultModel, last?.UpdatedAt, by);
    }

    private async Task<BolognaSourceDto> BolognaDtoAsync(CancellationToken ct)
    {
        var row = await db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == BolognaSourceSettings.BaseUrlSetting, ct);
        string? by = null;
        if (row?.UpdatedById is int uid)
            by = await db.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return new BolognaSourceDto(bolognaSource.BaseUrl, BolognaSourceSettings.DefaultBaseUrl, !bolognaSource.IsCustom, row?.UpdatedAt, by);
    }

    private async Task<ActionResult<AdminAccountDto>> AccountAsync(int id, CancellationToken ct)
    {
        var all = (await Accounts(ct)).Result as OkObjectResult;
        var list = all?.Value as IReadOnlyList<AdminAccountDto> ?? [];
        var row = list.FirstOrDefault(a => a.Id == id);
        if (row is not null) return Ok(row);
        var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == id, ct);
        return Ok(new AdminAccountDto(u.Id, u.FullName, u.Email, u.PersonnelId, u.IsActive, u.MustChangePassword, false, u.IsSystemAdmin, [], u.CreatedAt));
    }

    private Task<UserDto> UsersProjection(int id, CancellationToken ct) =>
        db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => new UserDto(
            u.Id, u.PersonnelId, u.FullName, u.Title, u.Email, u.HomeDepartmentId,
            u.HomeDepartment != null ? u.HomeDepartment.Name : null, u.IsActive, u.MustChangePassword, u.CreatedAt,
            u.RoleAssignments.Any(a => a.RevokedAt == null && a.Role == OrgRole.FacultyManagement),
            u.RoleAssignments.Where(a => a.RevokedAt == null && a.Role == OrgRole.DepartmentHead && a.DepartmentId != null)
                .Select(a => a.DepartmentId!.Value).ToList(),
            u.IsHeadCandidate)).FirstAsync(ct);
}
