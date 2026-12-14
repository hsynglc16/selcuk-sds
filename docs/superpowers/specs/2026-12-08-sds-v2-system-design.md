# Selçuk SDS v2 — Sistem Tasarımı ve 1. Alt Proje Spesifikasyonu

- **Tarih:** 2026-12-08
- **Kaynak:** `Sinav_Basarisi_Analiz_Degerlendirme_Sistemi_Yonerge.docx` (bundan sonra "Yönerge")
- **Kapsam:** Selçuk Üniversitesi **Teknoloji Fakültesi** (tek fakülte; şema çok fakülteye genişletilebilir)
- **Durum:** Taslak — kullanıcı incelemesi bekleniyor

Bu belge iki katmanlıdır:
- **Bölüm A**, tüm sistemin mimarisini ve yol haritasını verir. Burada ileriki alt projelerin şemayı bugünden etkileyen kararları da sabitlenir.
- **Bölüm B**, ilk uygulanacak alt projenin (Organizasyon ve Yetki Modeli) uygulanabilir ayrıntısını verir.

---

## A. Sistem Mimarisi

### A.1 Değişmeyenler

Teknoloji yığını aynı kalır:
- **Backend:** ASP.NET Core 8 Web API, EF Core 8 + Npgsql (PostgreSQL), JWT, ClosedXML, BCrypt.
- **Frontend:** React 18 + TS, Vite, Tailwind, TanStack Query v5, React Router v6, Recharts, Axios, Lucide.
- **Altyapı:** Docker Compose + Nginx, GitHub Actions; testler xUnit ve Vitest.

API REST + DTO yapısında kalır, böylece web ve mobil istemciler aynı uçları paylaşabilir.

**Bu listenin dışında kütüphane, servis veya araç kullanılmaz.** Yönergenin bu yığınla karşılanamayan maddeleri (A.8) ilgili alt projenin tasarımında, kullanıcıyla birlikte karara bağlanır.

### A.2 `docs/proje-kurallari.md` (eski adı `Yeni Metin Belgesi.md`) ile çelişkilerin çözümü

O dosyadaki şu kurallar **geçersizdir**. Yönerge bunların yerine geçer:

| Eski kural | Yeni karar | Gerekçe |
|---|---|---|
| 3 rol: `Admin`, `AdminInstructor`, `Instructor` | Kurumsal roller (Dekanlık, Bölüm Başkanı) + ders atamaları (Sorumlu, Yardımcı). Bir kişi birden fazlasına sahip olabilir. | Yönerge §2 |
| Sıfırlanan şifre = `eposta_öneki + PersonnelId + *` | Kriptografik olarak rastgele, tek kullanımlık, süreli geçici şifre | Yönerge §6: "tahmin edilebilir varsayılan şifre kullanılmaz" |
| Optik indisler 0 tabanlı, sabit aralıklar | Optik şablon, sürümlü ve DB'de tutulan bir veridir. İndis tabanı şablon editöründe açıkça gösterilir; kod içinde varsayılan aralık sabitlenmez. | Yönerge §3: "Yeni optik form şablonları kod değişikliği gerektirmeden tanımlanabilir" |
| Vize %40 + Final %60 sabit, yalnızca Vize/Final/Bütünleme | Ders bazında değerlendirme planı: bileşenler ve ağırlıklar ayarlanabilir, bütünlemenin hangi bileşenin yerine geçtiği tanımlanır | Yönerge §3: "Sınav ağırlıkları … ayarlanabilir olmalıdır" |
| Dönem değerlendirme en az 2 sınav ister | Değerlendirme planındaki zorunlu bileşenler tamamlanınca açılır. Tek final ve proje ağırlıklı dersler de desteklenir. | Yönerge §5 |

> `docs/proje-kurallari.md` (eski adı `Yeni Metin Belgesi.md`) dosyası bu tabloya göre güncellenmiştir (2026-12-08).

### A.3 Roller

| Rol | Tür | Kapsam | Nasıl verilir |
|---|---|---|---|
| **Dekanlık** | Kurumsal | Fakülte | İlk hesap seed ile oluşturulur. Sonrakileri Dekanlık verir veya alır. |
| **Bölüm Başkanı** | Kurumsal | Bölüm | Dekanlık atar. Bir bölümde aynı anda tek aktif başkan olur. |
| **Sorumlu Öğretim Elemanı** | Ders ataması | Ders açılışı (ders + dönem) | Bölüm başkanı atar. Bir derste birden fazla sorumlu olabilir. |
| **Yardımcı Öğretim Elemanı** | Ders ataması | Ders açılışı | Sorumlu öğretim elemanı atar ve kaldırır. |

- **Karar değişikliği:** Ayrı bir "Sistem Yöneticisi" rolü **yoktur**. Sistem tek fakülte için kurulduğundan en üst rol Dekanlıktır.
- Her kullanıcının **tek bir kadro bölümü** vardır (`HomeDepartmentId`). Kadro bölümü veri erişim yetkisi vermez. Yalnızca şu işlerde kullanılır:
  - hesabı kimin yöneteceğini belirlemek,
  - şifre sıfırlama talebinin kime gideceğini belirlemek.
- Ders ataması fakülte içinden serbesttir. Bir bölüm başkanı kendi bölümünün dersine başka bölümden bir öğretim elemanı atayabilir.

### A.4 Dönem yaşam döngüsü

`Draft → Active → Closed → Archived` (yalnızca ileri yönde; geri açma yoktur).

| Durum | Ne yapılabilir |
|---|---|
| Draft | Dekanlık dönemi hazırlar. Ders açılışı ve atama yapılabilir, sınav girilemez. |
| Active | Tüm sınav, puanlama ve eşleştirme işlemleri yapılabilir. |
| Closed | Salt okunur. Not düzeltmesi yalnızca sorumlu öğretim elemanı tarafından, **zorunlu gerekçeyle** yapılır ve audit kaydına yazılır. |
| Archived | Değişmez. Hiçbir yazma işlemi yapılamaz, yeni kural sürümlerinden etkilenmez. |

Desteklenen dönemler: Güz, Bahar ve Yaz.

### A.5 Sürümleme ilkesi (tüm alt projeler için geçerli)

Yönerge §2 ve §6'ya göre merkezi kurallar sürümlenir ve kesinleşmiş sonuçlar kendiliğinden değişmez. Bu ilke şöyle uygulanır:

- **Merkezi kurallar:** harf notu aralıkları, varsayılan sınav ağırlıkları, optik şablonlar.
  - Bu tablolar **yalnızca ekleme yapılan (append-only) sürüm tablolarıdır**: `GradingPolicyVersion`, `OpticalTemplateVersion`.
  - Her sürümde `EffectiveFromTermId` ve `CreatedAt/By` bulunur.
  - Var olan bir sürüm güncellenmez; değişiklik yeni bir sürüm olarak eklenir.
- **Bağlama:** `CourseOffering` açıldığında o anda yürürlükteki not politikası sürümünün Id'si (`GradingPolicyVersionId`) kendisine yazılır. `Exam` da kullandığı optik şablon sürümünü (`OpticalTemplateVersionId`) tutar. Arşivdeki dönemler bu FK'ler sayesinde eski kurallarla hesaplanmaya devam eder.
- **Bologna:** Ders öğrenme çıktıları `LearningOutcomeSet` (sürüm) + `LearningOutcome` yapısında tutulur. Soru–çıktı eşlemeleri belirli bir sürümdeki `LearningOutcome.Id`'ye bağlanır. Yeni Bologna aktarımı yeni bir sürüm oluşturur, eski eşlemeler bozulmaz.
- **Cevap anahtarı:** Kesinleşmeden önce taslaktır. Kesinleştikten sonra yapılan her değişiklik audit kaydına yazılır.

### A.6 Alt projeler ve şemaya etkileri

| # | Alt proje | Ana varlıklar | Yönerge aşaması |
|---|---|---|---|
| **1** | **Organizasyon ve yetki modeli** (bu belge, Bölüm B) | Faculty, Department, AcademicTerm, User, UserRoleAssignment, Course (katalog, temel), CourseOffering, OfferingStaff, AuditLog, PasswordResetRequest | 1 |
| 2 | Bologna aktarımı v2: bölüm derslerini getirme, kod/ad/yarıyıl/kredi/AKTS, eski–yeni karşılaştırma ve onay | Course alanları, LearningOutcomeSet, LearningOutcome, BolognaImportBatch | 2 |
| 3 | Değerlendirme planı, sınav ve puanlama v2: bileşenler, kitapçıklar, iptal soru, çoklu doğru şık, boş/çift işaret, cevap anahtarı satırlarının optikten okunması, şüpheli eşleşme onayı, not değişikliği gerekçesi, kural sürümleri | AssessmentPlan, PlanComponent, Exam, ExamQuestion, AnswerKey, OpticalTemplateVersion, GradingPolicyVersion, ScoreChange | 3 |
| 4 | Soru dosyası yükleme (PDF/Word), yapay zekâ ile cevap anahtarı ayrıştırma, soru–çıktı eşleştirme önerisi | QuestionDocument, ParsedQuestion, QuestionOutcomeLink, AiInvocation | 4 |
| 5 | Analizler: sınıf, soru (madde güçlük ve ayırt edicilik, şık dağılımı), öğrenme çıktısı (ayarlanabilir eşik, "Ölçülmedi / Yetersiz veri"), öğrenci, dönem | (hesaplama katmanı; kalıcı tablo gerekmez, gerekirse snapshot) | 5 |
| 6 | Yapay zekâ ile iyileştirme önerileri; PDF, Excel ve Word raporlar (ortak üst bilgi, ekranla aynı değerler) | ImprovementSuggestion, ReportExport | 6 |
| 7 | Arşiv, dönem karşılaştırma, soru bankası, MÜDEK önlem takibi | QuestionBankItem, ImprovementAction | 7 |

**İleri alt projeler için şimdiden sabitlenen şema kararları:**

- **Değerlendirme planı:** `AssessmentPlan` (1:1 CourseOffering) ve `PlanComponent` (Type: Midterm/Final/Makeup/Project/Homework/Lab/Quiz, Weight, `ReplacesComponentId?`).
  - Bütünleme bileşeni `ReplacesComponentId` ile finalin yerine geçer.
  - Hesaplamada öğrencinin lehine olan, yani `max(...)` alınır.
  - Ağırlıkların toplamı %100 olmalıdır. Yerine geçen bileşenin ağırlığı toplama eklenmez.
  - Varsayılan ağırlıklar not politikası sürümünden gelir; ders bazında değiştirilebilir.
  - `Exam`, bir `PlanComponent`'e bağlanır (`Exam.PlanComponentId`).
- **Soru–çıktı ilişkisi:** `QuestionOutcomeLink` (QuestionId, LearningOutcomeId, Relation: Primary/Secondary, PointShare, Rationale, Source: Ai/Manual, ApprovedById?, ApprovedAt?).
  - Bir sorunun öğrenme çıktılarına dağıttığı puan paylarının toplamı, sorunun puanına eşittir. Bu kural genel başarıda aynı puanın iki kez sayılmasını engeller.
- **Yapay zekâ kaydı:** Her çağrı `AiInvocation` tablosuna yazılır: model, sürüm, istem özeti, kimliksizleştirilmiş girdi özeti, zaman ve kullanıcı.
  - Öğrenci adı ve numarası yapay zekâya gönderilmez.
  - Yapay zekâ notları kendiliğinden değiştirmez; öneri, onaylanana kadar taslak kalır.
  - Sağlayıcı seçimi 4. alt projenin tasarımında yapılacaktır.

### A.7 Kesit konular

- **Audit log:** Yalnızca ekleme yapılan tek bir `AuditLog` tablosu kullanılır. Hangi alt projenin hangi işlemleri kaydettiği kendi spec'inde listelenir. Not değişikliği kayıtları eski/yeni değer, kullanıcı, tarih ve gerekçe içerir.
- **KVKK:**
  - Öğrenci kişisel verisi (numara, ad, not) yalnızca yetkili kapsamda gösterilir.
  - Toplu raporlarda öğrenci kimlikleri gizlenir.
  - Loglarda öğrenci adı veya notu yazılmaz.
  - Testlerde sentetik veri kullanılır.
- **Yedekleme ve geri alma:** `pg_dump` ile zamanlanmış yedek (docker-compose servisi) ve geri yükleme dokümanı hazırlanır (7. alt proje). Not düzeltmeleri, audit kayıtlarındaki eski değer üzerinden geri alınabilir (3. alt proje).

### A.8 Yönerge ile teknoloji yığını arasındaki açık noktalar

Aşağıdaki yönerge maddeleri, zorunlu yığındaki araçlarla doğrudan karşılanamıyor. 1. alt projeyi etkilemezler; ilgili alt projenin tasarımında karara bağlanacaklar.

| Yönerge maddesi | Sorun | Alt proje |
|---|---|---|
| Yapay zekâ ile cevap ayrıştırma, eşleştirme ve öneri | Yığında bir yapay zekâ sağlayıcısı veya SDK'sı yok | 4, 6 |
| Soru dosyası PDF/Word yükleme ve ayrıştırma | Yığında PDF ve .docx okuyucu yok | 4 |
| Raporların PDF ve Word olarak indirilmesi | ClosedXML yalnızca .xlsx üretir; PDF/Word kütüphanesi yok | 6 |

**Ön karar (2026-12-08): yapay zekâ sağlayıcısı Google Gemini API olacak.**
- Entegrasyon SDK'sız yapılacak. ASP.NET Core'un kendi `HttpClient`'ı ile REST çağrısı yapılır; bu yüzden yığına yeni bir paket eklenmez.
- API anahtarı koda veya appsettings'e yazılmaz. Anahtar user-secrets veya ortam değişkeninden okunur.
- Gemini, PDF dosyalarını doğrudan girdi olarak kabul ediyor. Bu, PDF soru dosyalarını okumak için ayrı bir kütüphane gereksinimini ortadan kaldırabilir.
- `.docx` dosyası bir zip içindeki XML belgeleridir. .NET'in kendi `System.IO.Compression` ve XML API'leriyle okunabilir.
- Ayrıntılar (model seçimi, ücretli/ücretsiz katman, kimliksizleştirme) 4. alt projenin tasarımında netleşecek.

---

## B. 1. Alt Proje — Organizasyon ve Yetki Modeli

### B.1 Hedef

Mevcut 3 rollü ve dersi tek eğitmene bağlayan model kaldırılır. Yerine fakülte, bölüm, dönem, ders açılışı, sorumlu ve yardımcı yapısı kurulur. Bütün erişim kuralları tek bir test edilebilir servise (`IAccessScopeService`) taşınır. Mevcut sınav sihirbazı yeni modelle **çalışmaya devam eder**; sihirbazın içeriğinin genişletilmesi 3. alt projenin işidir.

### B.2 Veri modeli

Migration'lar sıfırlanır ve tek bir yeni `InitialCreate` oluşturulur. Mevcut veri demo verisidir, korunmaz.

```
Faculty(Id, Code, Name)                                  -- seed: 1 satır, Teknoloji Fakültesi
Department(Id, FacultyId, Code, Name, IsActive)
AcademicTerm(Id, FacultyId, AcademicYear "2026-2027", Season {Fall,Spring,Summer},
             Status {Draft,Active,Closed,Archived}, StartDate, EndDate)
             UNIQUE(FacultyId, AcademicYear, Season)

User(Id, Email UNIQUE (normalize), FullName, Title?, PersonnelId UNIQUE,
     HomeDepartmentId? -> Department, PasswordHash, MustChangePassword,
     TempPasswordExpiresAt?, IsActive, CreatedAt)

UserRoleAssignment(Id, UserId, Role {FacultyManagement, DepartmentHead},
                   FacultyId?, DepartmentId?, AssignedById, AssignedAt,
                   RevokedAt?, RevokedById?)
  -- FacultyManagement => FacultyId dolu; DepartmentHead => DepartmentId dolu
  -- Bölüm başına en fazla 1 aktif DepartmentHead (partial unique index: RevokedAt IS NULL)

Course(Id, DepartmentId, Code, Name, Semester?, Credit?, Ects?)   -- UNIQUE(DepartmentId, Code)
CourseOffering(Id, CourseId, TermId)                               -- UNIQUE(CourseId, TermId)
OfferingStaff(Id, OfferingId, UserId, Role {Responsible, Assistant},
              AssignedById, AssignedAt, RevokedAt?, RevokedById?)
  -- (OfferingId, UserId) için en fazla 1 aktif kayıt

PasswordResetRequest(Id, UserId, RequestedAt, Status {Pending,Approved,Rejected},
                     ProcessedById?, ProcessedAt?)

AuditLog(Id, OccurredAt, ActorUserId?, Action, EntityType, EntityId,
         OldValuesJson?, NewValuesJson?, Reason?)
```

**Mevcut tablolara etkisi**

- `Exam.CourseId` yerine `Exam.OfferingId` gelir.
- `Course.InstructorId`, `Course.AcademicYear` ve `UserRole` enum'u kaldırılır.
- `LearningOutcome` şimdilik `Course`'a bağlı kalır; 2. alt projede sürümlü yapıya geçer.
- `GradingRule` ve `OpticalFormSetting` bu alt projede **değişmez**; yalnızca yazma yetkileri Dekanlığa bağlanır. Tek fakülte olduğu için `FacultyId` eklenmez. Bu tablolar 3. alt projede `FacultyId` içeren sürüm tablolarıyla (`GradingPolicyVersion`, `OpticalTemplateVersion`) değiştirilecek. Bu aşamada arşivlenmiş dönem olmayacağı için geçici durum risk taşımaz.
- Dönem değerlendirmesi, mevcut Vize/Final/Bütünleme mantığıyla offering üzerinden çalışmaya devam eder.

### B.3 Yetki matrisi

Kısaltmalar:
- **D:** Dekanlık
- **BB:** Bölüm Başkanı (kendi bölümünde)
- **S:** Sorumlu öğretim elemanı (atandığı offering'de)
- **Y:** Yardımcı öğretim elemanı (atandığı offering'de)

Hücre değerleri: ✓ yapabilir, R yalnızca okur, ✗ yapamaz.

| İşlem | D | BB | S | Y |
|---|---|---|---|---|
| Dönem oluştur / durum değiştir | ✓ | ✗ | ✗ | ✗ |
| Bölüm oluştur / düzenle | ✓ | ✗ | ✗ | ✗ |
| Bölüm başkanı ata / kaldır | ✓ | ✗ | ✗ | ✗ |
| Dekanlık rolü ver / al | ✓ | ✗ | ✗ | ✗ |
| Kullanıcı aç / pasifleştir | ✓ (fakülte) | ✓ (kendi bölümü) | ✗ | ✗ |
| Şifre sıfırlama talebini işle | ✓ (fakülte) | ✓ (kadro bölümü kendi bölümü olanlar) | ✗ | ✗ |
| Katalog dersi ekle / düzenle | ✓ | ✓ (kendi bölümü) | ✗ | ✗ |
| Ders açılışı (offering) oluştur | ✓ | ✓ (kendi bölümü) | ✗ | ✗ |
| Sorumlu ata / kaldır | ✓ | ✓ (kendi bölümünün dersleri) | ✗ | ✗ |
| Yardımcı ata / kaldır | ✗ | ✗ | ✓ | ✗ |
| Offering ve sınavlarını görüntüle | R (fakülte) | R (kendi bölümü) | ✓ | ✓ |
| Sınav oluştur, dosya yükle, cevap anahtarı, eşleştirme, puanlama, rapor | ✗¹ | ✗¹ | ✓ | ✓ |
| Kapalı dönemde gerekçeli not düzeltme | ✗¹ | ✗¹ | ✓ | ✗ |
| Fakülte ayarları (not politikası, optik şablon, varsayılan ağırlıklar) | ✓ | ✗ | ✗ | ✗ |
| Audit log görüntüle | ✓ (fakülte) | ✓ (kendi bölümü) | ✗ | ✗ |

¹ Aynı kişi o offering'e ayrıca S veya Y olarak atanmışsa yetkiler birleşir, ilgili işlemi yapabilir.

**Dönem kuralı:** Archived durumdaki bir dönemde hiçbir yazma işlemi yapılamaz. Closed dönemde yalnızca "gerekçeli not düzeltme" yapılabilir. Draft dönemde sınav oluşturulamaz.

**Ek kurallar:**
- Bir kullanıcı kendi rolünü kaldıramaz.
- Sistemde en az bir aktif Dekanlık kalmalıdır.
- Pasif kullanıcı giriş yapamaz.
- Rol veya atama değiştiğinde mevcut token'lar geçersiz sayılır. Bugünkü "rol değişti, tekrar giriş yap" mekanizması bir **yetki damgası** ile genelleştirilir: `User.SecurityStamp`. Damga her rol, atama veya şifre değişikliğinde yenilenir ve token'daki değerle karşılaştırılır.

### B.4 Bileşenler

**Backend**

- `Services/Access/IAccessScopeService` — tek yetki noktası.
  - `Task<bool> CanAsync(Permission p, int? offeringId = null, int? departmentId = null)`
  - `IQueryable<CourseOffering> VisibleOfferings()`
  - `IQueryable<User> ManageableUsers()`
  - `Task<UserAccessProfile> GetProfileAsync()`: kurumsal roller ve atandığı offering'ler. Frontend menüsü bu profile göre çizilir.
  - Kurallar saf fonksiyonlarda tutulur (`AccessRules.Evaluate(profile, permission, target)`). Böylece veritabanına gitmeden birim testi yazılabilir.
- `Permission` enum'u, B.3'teki matrisin satırlarına birebir karşılık gelir.
- `Services/Audit/IAuditLogger`
  - `Task LogAsync(action, entity, old, new, reason)`
  - Kayıt, iş işlemiyle aynı `SaveChanges` içinde yazılır. Böylece işlem kaydedilip audit kaydı kaybolamaz (atomik).
- `Services/TemporaryPasswordGenerator`
  - `RandomNumberGenerator` ile 12 karakter üretir: büyük/küçük harf, rakam ve sembol içerir; karışan karakterler (0/O, 1/l/I) kullanılmaz.
  - Geçici şifrenin geçerlilik süresi 72 saattir.
- **Controller'lar**
  - Yeni:
    - `DepartmentsController`
    - `TermsController`
    - `RoleAssignmentsController`
    - `OfferingsController` (açılış, sorumlu ve yardımcı atama)
    - `AuditLogsController` (salt okunur, sayfalı ve filtreli)
    - `MeController` (`/api/me/profile`)
  - Güncellenecek:
    - `UsersController`: kapsamlı yetki, geçici şifre
    - `PasswordResetsController`: talep doğru kişiye yönlenir, geçici şifre üretilir
    - `CoursesController`: katalog
    - `ExamController`: yetki `IAccessScopeService` üzerinden, `OfferingId`
  - `GradingRules` ve `OpticalSettings` controller'ları Dekanlık yetkisine bağlanır.
- **Seed**
  - Teknoloji Fakültesi ve bölümler: Bilgisayar Mühendisliği ile birkaç örnek bölüm.
  - 2026-2027 Güz dönemi, durumu Active.
  - Hesaplar:
    - 1 Dekanlık hesabı
    - 1 Bölüm Başkanı hesabı (Bilgisayar Mühendisliği), aynı zamanda bir dersin sorumlusu
    - 2 öğretim elemanı hesabı (biri diğerinin dersinde yardımcı)
  - BIL301 ve BIL202 offering'leri.
  - Seed şifreleri geliştirme ortamına özeldir ve `appsettings.Development.json`'dan okunur. Production seed'i yalnızca Dekanlık hesabını oluşturur ve geçici şifresini başlangıç logunda **bir kez** basar; `MustChangePassword=true` olur.

**Frontend**

- `AuthContext`, `/api/me/profile` ile genişletilir. Menü ve rotalar rol yerine profile göre açılır.
- Yeni sayfalar:
  - **Dekanlık Paneli:** dönemler, bölümler, bölüm başkanları, Dekanlık rolleri, fakülte ayarları
  - **Bölüm Paneli:** kullanıcılar, şifre talepleri, katalog dersler, açılışlar ve sorumlu atama
  - **Ders Ekibi:** sorumlunun gördüğü sekme; yardımcı ekleme ve kaldırma
  - **Denetim Kayıtları:** salt okunur tablo ve filtreler
- **Dashboard:** "Derslerim" listesi dönem seçicili olur; sorumlu ve yardımcı rozetleri gösterilir.
- Geçici şifre, üretildiği anda bir modalda **bir kez** gösterilir ve kopyalama butonu bulunur.

### B.5 Hata yönetimi

- Yetkisiz işlem 403 döner, ProblemDetails içinde `code: "FORBIDDEN_SCOPE"` bulunur.
  - İstisna: kullanıcının görme yetkisi olmayan bir kayıt **404** döner. Böylece kaydın var olup olmadığı dışarı sızmaz.
- Dönem kilidi 409 döner, `code: "TERM_LOCKED"`.
- Süresi dolmuş geçici şifre 401 döner, `code: "TEMP_PASSWORD_EXPIRED"`; kullanıcı yeni sıfırlama talebi oluşturmaya yönlendirilir.
- Kalan son Dekanlığın rolünü kaldırma veya kişinin kendi rolünü kaldırması 409 döner.

### B.6 Testler

**Birim testleri — `AccessRules` (xUnit):** B.3 matrisinin her hücresi için bir `[Theory]` satırı yazılır. Buna rol birleşimleri ve dönem durumları da dahildir.

**Kabul kriterleri — Yönerge §8'deki kriterler birebir test adı olur (entegrasyon, `WebApplicationFactory`):**
- `Instructor_cannot_access_another_instructors_offering`: başka offering'in sınavına GET ve POST denemesi → 404/403.
- `DepartmentHead_cannot_access_other_department`
- `Responsible_can_assign_and_revoke_assistant`: yardımcı atanır, erişebilir; yetkisi kaldırılır, erişemez. Her iki işlemin de audit kaydı oluşur.
- `Assistant_cannot_assign_another_assistant`
- `Assistant_cannot_change_department_or_faculty_settings`
- `Archived_term_rejects_all_writes`
- `Closed_term_requires_reason_for_score_correction`

**Endpoint tarama testi:** Tüm `/api/exams/*` ve `/api/offerings/*` uçlarına atanmamış bir öğretim elemanıyla istek atılır, hiçbirinin 2xx dönmediği doğrulanır. Bu test, yetki kontrolü unutulmuş bir endpoint'i yakalar.

**Şifre testleri:**
- Geçici şifre her seferinde farklıdır.
- Geçici şifre DB'de açık metin olarak bulunmaz.
- Süresi dolan geçici şifreyle giriş yapılamaz.

**Frontend (Vitest):** Profile göre menü görünürlüğü ve geçici şifre modalının şifreyi yalnızca bir kez göstermesi test edilir.

**Mevcut testler:** `UserRole` ve `AdminInstructor`'a bağlı testler yeni modele göre yeniden yazılır. Puanlama ve eşleştirme testleri korunur, yalnızca fixture'ları güncellenir.

### B.7 Kapsam dışı (bu alt projede yapılmayacaklar)

- Bologna aktarımının yenilenmesi (2. alt proje)
- Değerlendirme planı, kural sürüm tabloları, not değişikliği gerekçesi ve sihirbazın genişletilmesi (3. alt proje)
- Kurumsal kimlik doğrulama (SSO/LDAP). Yönergeye göre bu servis yoksa sistem kendi arayüzlerini kullanır; mimari ileride eklemeye uygundur (`IAuthService` soyutlaması korunur).
- Fakülte CRUD ekranı
