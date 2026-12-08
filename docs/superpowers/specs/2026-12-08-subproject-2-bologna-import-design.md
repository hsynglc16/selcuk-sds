# 2. Alt Proje — Bologna Aktarımı v2 (Tasarım)

- **Tarih:** 2026-12-08
- **Üst belge:** `2026-12-08-sds-v2-system-design.md` (A.5 sürümleme ilkesi, A.6 satır 2)
- **Durum:** Tasarım onaylandı (kullanıcı, 2026-12-08); spec incelemesi bekleniyor

## 1. Amaç ve kapsam

Bölüm derslerini `bologna.selcuk.edu.tr` sitesinden toplu getirmek (kod, ad, yarıyıl, AKTS, Z/S, T/U saati, ders öğrenme çıktıları), mevcut katalogla eski–yeni karşılaştırması yapmak ve onaylanan değişiklikleri **sürümlü** olarak uygulamak. Kesinleşmiş dönemlerin analizleri hiçbir koşulda değişmez (A.5).

**Kapsam dışı:** `QuestionOutcomeLink` ve puan payları (4. alt proje); program çıktıları ve DÖÇ–PÇ matrisi; zamanlanmış otomatik eşitleme.

## 2. Kullanıcı kararları

| # | Karar |
|---|---|
| K1 | Uydurma çıktı üretimi ve koddaki sabit katalog **tamamen kaldırılır**. Site yanıt vermezse açık hata verilir, mevcut veri değişmez. |
| K2 | Yeni sürüm onaylanınca: **Taslak** dönem açılışları kendiliğinden geçer; **Aktif** dönem açılışları eski sürümde kalır, sorumlu / bölüm başkanı / Dekanlık tek tıkla geçirebilir (sınav eşlemeleri sıfırlanır, uyarılır); **Kapalı / Arşiv** hiç değişmez. |
| K3 | Getirme ve onay tek kişide: bölüm başkanı kendi bölümü, Dekanlık tüm bölümler. |
| K4 | Bölüm başkanı ve Dekanlık çıktıları elle düzenleyebilir; her düzenleme `Source=Manual` yeni sürümdür, audit'e yazılır. |
| K5 | Mimari: **aşamalı aktarım, ilerlemeyi ekran yönetir** (arka plan servisi yok). |
| K6 | Ayrıntısı tekrar denemeye rağmen alınamayan dersler **dışarıda bırakılıp** aktarıma devam edilebilir; bu dersler katalogda değişmez, sonraki aktarımda yeniden denenir (2026-12-08). |

## 3. Mevcut durumda tespit edilen sorunlar (bu alt projede giderilir)

1. `BolognaService` içindeki sabit katalog ve "ders bulunamazsa 5 genel çıktı üret" davranışı gerçek dışı veri üretir (örn. Matematik-1 sabit metni, sitedeki gerçek DÖÇ'lerden farklıdır).
2. `ScoringService` sınav kaydında dersin **tüm** `LearningOutcome` satırlarını silip yeniden yazar; satırlar dersin tüm açılışlarınca (arşiv dahil) paylaşıldığı için eski analizler sessizce değişir.
3. `MappedQuestionNumbersJson` çıktı satırında durduğundan dersin tüm sınavları tek eşlemeyi paylaşır.
4. `PortalHtmlCache` süresizdir; yeniden aktarım eski liste sayfasını okur.
5. Bölümlerin Bologna program kimliği tutulmaz; 3 sabit BM adresi vardır.
6. `CatalogCoursesController.AddInitialOutcomesAsync` 25 soruyu çıktılara eşit böler (uydurma eşleme).
7. Bologna için hiç test yoktur.

## 4. Veri kaynağı (2026-12-08 itibarıyla doğrulandı)

- **Liste sayfası** `GET /tr/Dersler/{programId}`: yarıyıl başına bir tablo ("Dönem N" başlığı); satırlarda kod (`<b>3301151</b>`), ad (`<a onclick="sDgetir('38467')">`), AKTS, Tür (Z/S), koordinatör. BM için 118 ders. Yanıt UTF-8'dir.
- **Detay sayfası** `GET /Home/IDersAyrinti?id={bolognaId}&lang=tr&programId={programId}`: dönem, kod, "Teorik / Uygulama saati" (örn. `4 / 0`), AKTS ve "DERS ÖĞRENİM ÇIKTILARI" tablosu (`D.Ö.Ç.1..N`, metin, katkı).
- Ulusal kredi sitede **yoktur**; aktarım `Course.Credit` alanına dokunmaz.
- Test verisi: `backend.tests/Fixtures/Bologna/bm-course-list.html`, `bm-detail-38467-matematik1.html`.

## 5. Veri modeli

### 5.1 Değişen varlıklar

**`Department`** — yeni: `BolognaProgramId` (string?, örn. `teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans`), `BolognaSyncedAt` (DateTime?).

**`Course`** — mevcut `Semester`, `Credit`, `Ects` korunur; yeni:
- `BolognaCourseId` (string?) — detay sayfası kimliği.
- `CourseType` (enum `Compulsory | Elective`, nullable).
- `TheoryHours`, `PracticeHours` (int?).
- `IsActiveInCatalog` (bool, varsayılan true). Bologna'dan kalkan ders silinmez, pasifleşir.
- `LearningOutcomes` gezinti özelliği kaldırılır; yerine `OutcomeSets`.

**`LearningOutcome`** — `CourseId` → `LearningOutcomeSetId`; yeni `Code` (örn. "DÖÇ1"), `OrderNo`; `MappedQuestionNumbersJson` **kaldırılır**.

**`CourseOffering`** — yeni `LearningOutcomeSetId` (int?, FK). Açılış oluşturulurken dersin en yüksek `VersionNo`'lu sürümüne bağlanır (yoksa null).

### 5.2 Yeni varlıklar

**`LearningOutcomeSet`** (yalnızca ekleme): `Id`, `CourseId`, `VersionNo` (ders içinde 1'den artan; unique (CourseId, VersionNo)), `Source` (`Bologna | Manual`), `ImportBatchId?`, `Note?`, `CreatedAt`, `CreatedById?`. Oluşturulduktan sonra kendisi ve çıktıları güncellenmez/silinmez.

**`ExamOutcomeMapping`**: `Id`, `ExamId`, `LearningOutcomeId`, `MappedQuestionNumbersJson`; unique (ExamId, LearningOutcomeId). `LearningOutcomeId`, sınavın açılışının bağlı olduğu sürüme ait olmalıdır (servis doğrular). 4. alt projedeki `QuestionOutcomeLink`'e kadar ara çözümdür.

**`BolognaImportBatch`**: `Id`, `DepartmentId`, `ProgramId`, `Status` (`Fetching | Ready | Applied | Discarded`), `StartedById`, `StartedAt`, `AppliedById?`, `AppliedAt?`; eşzamanlılık belirteci Postgres `xmin`. Bir bölümde aynı anda en fazla bir `Fetching|Ready` batch (filtreli unique index).

**`BolognaImportItem`**: `Id`, `BatchId`, `CourseCode`, `CourseName`, `Semester?`, `Ects?`, `CourseType?`, `TheoryHours?`, `PracticeHours?`, `BolognaCourseId?`, `OutcomesJson` (string listesi), `MatchedCourseId?`, `ChangeKind` (`New | Changed | Unchanged | Removed`), `OutcomesChanged` (bool), `DetailStatus` (`Pending | Fetched | Failed | NotApplicable`), `Error?`, `Warning?`, `Decision` (`Pending | Approved | Rejected`).
`Removed` satırların `DetailStatus`'u `NotApplicable`'dır.

### 5.3 Migration

1. Çıktısı olan her ders için `VersionNo=1, Source=Manual, Note="Geçiş öncesi veri"` sürümü oluşturulur; mevcut `LearningOutcome` satırları bu sürüme bağlanır, `OrderNo` mevcut `Id` sırasıyla, `Code` "DÖÇ{OrderNo}" olarak verilir.
2. Tüm mevcut açılışların `LearningOutcomeSetId`'si dersin v1 sürümüne ayarlanır.
3. Her mevcut `LearningOutcome.MappedQuestionNumbersJson`, dersin her sınavı için bir `ExamOutcomeMapping` satırına kopyalanır; ardından sütun düşürülür.
4. Migration gerçek PostgreSQL üzerinde, veri içeren bir veritabanında denenir.

## 6. Bileşenler (backend)

| Birim | Sorumluluk | Bağımlılık |
|---|---|---|
| `BolognaHtmlParser` (static, saf) | `ParseCourseList(html) → IReadOnlyList<BolognaListedCourse>`; `ParseCourseDetail(html) → BolognaCourseDetail` (saatler, çıktılar). | yok |
| `BolognaClient` (`IBolognaClient`) | `GetCourseListHtmlAsync(programId)`, `GetCourseDetailHtmlAsync(programId, bolognaId)`; 15 sn zaman aşımı, önbellek yok, User-Agent `SelcukSDS-BolognaClient/2.0`. | `HttpClient` |
| `BolognaDiff` (static, saf) | Liste + katalog → `ChangeKind`; çıktı listesi karşılaştırması (trim, ardışık boşlukların teke indirilmesi, `tr-TR` büyük/küçük harf duyarsız; sıra önemlidir). Yinelenen kodları tespit eder. | yok |
| `BolognaImportService` | Batch başlatma, detay getirme (en fazla 4 eşzamanlı), karar, uygulama, vazgeçme. | Db, client, parser, diff, audit |
| `OutcomeSetService` | Sürüm oluşturma (Bologna/Manual), Taslak açılışların yeni sürüme geçirilmesi, Aktif açılışın yükseltilmesi. | Db, audit |

Kaldırılanlar: eski `BolognaService` (sabit katalog, üretilmiş çıktılar, `PortalHtmlCache`), `GET /catalog-courses/bologna-outcomes`, `GET /exams/{id}/bologna-outcomes`, `AddInitialOutcomesAsync`.

## 7. API

Yetki: yeni `Permission.ManageCatalog` — hedef bölümün başkanı veya Dekanlık (`AccessRules`). Aksi `403 FORBIDDEN_SCOPE`.

| Uç | Davranış |
|---|---|
| `POST /api/departments/{id}/bologna-imports` | `BolognaProgramId` yoksa `400 BOLOGNA_PROGRAM_MISSING`. Süren batch varsa `409 IMPORT_IN_PROGRESS` + `batchId`. Liste sayfasını çeker; ayrıştırma 0 ders verirse `502 BOLOGNA_PARSE_FAILED`, ağ/5xx hatasında `502 BOLOGNA_UNAVAILABLE` (batch oluşturulmaz). Her ders için Item; bölüm içinde normalleştirilmiş kodla eşleştirme; katalogda olup listede olmayan aktif dersler `Removed`. Dönen: batch özeti. |
| `POST /api/bologna-imports/{id}/fetch-details?take=10` | `Pending|Failed` durumundaki en fazla `take` (1..20) Item'ın detayını getirir; çıktıları ve saatleri yazar; `ChangeKind`/`OutcomesChanged` hesaplar. Hiç `Pending` kalmayınca batch `Ready`. Dönen: `{ fetched, failed, remaining }`. |
| `GET /api/bologna-imports/{id}` | Batch + Item'lar; her Item için eski değerler (eşleşen dersin alanları ve son sürüm çıktıları) ve yeni değerler. |
| `GET /api/departments/{id}/bologna-imports/current` | Süren batch (varsa) — "devam eden aktarım" bandı için. |
| `PATCH /api/bologna-imports/{id}/items` | Gövde `[{ itemId, decision }]`. Yalnızca `Ready` batch. |
| `POST /api/bologna-imports/{id}/apply` | Tek transaction (bkz. §8). `Applied/Discarded` ise veya `xmin` çakışırsa `409 IMPORT_ALREADY_APPLIED`. |
| `POST /api/bologna-imports/{id}/discard` | Batch `Discarded`. |
| `POST /api/bologna-imports/{id}/skip-failed` | Yalnızca `Fetching` batch (aksi `409 IMPORT_ALREADY_APPLIED`); `Pending` Item varsa `409 IMPORT_DETAILS_PENDING`. `Failed` Item'lar `IsBlocked`, `Rejected`, `NotApplicable` olur ve `Warning="Ayrıntı alınamadı (…); bu aktarımda dışarıda bırakıldı."` taşır; batch `Ready`. Dönen: dışarıda bırakılan sayısı. |
| `GET /api/catalog-courses/{id}/outcome-sets` | Tüm sürümler ve çıktıları (yeniden eskiye). |
| `POST /api/catalog-courses/{id}/outcome-sets` | Gövde `{ outcomes: [{ code?, description }], note }`; `note` zorunlu, en az 1 çıktı, boş açıklama yok. `Source=Manual` yeni sürüm + Taslak açılışların geçişi. |
| `POST /api/offerings/{id}/outcome-set/upgrade` | Sorumlu, ilgili bölüm başkanı veya Dekanlık; yalnızca Aktif dönem (aksi `409 TERM_LOCKED`); daha yeni sürüm yoksa `409 NO_NEWER_OUTCOME_SET`. Açılışın sınavlarındaki `ExamOutcomeMapping` satırları silinir (eski hali audit'e). |

Değişen uçlar:
- `GET /api/offerings/{id}` ve liste yanıtlarına `outcomeSetId`, `outcomeSetVersionNo`, `latestOutcomeSetVersionNo` eklenir.
- `PUT /api/departments/{id}` gövdesine `bolognaProgramId` eklenir.
- Sınav çıktı uçları (`GET /exams/{id}/learning-outcomes`, sınav kaydı) açılışın sürümünden okur; kayıt yalnızca `ExamOutcomeMapping` yazar. İstek biçimi `{ learningOutcomeId, mappedQuestionNumbers }` olur; çıktı metni içeren eski biçim `400` ile reddedilir.
- Analiz (`BuildExamAnalysis`) ve dönem değerlendirmesi çıktıları açılışın sürümünden, eşlemeleri `ExamOutcomeMapping`'den alır.

## 8. Uygulama (apply) kuralları

Yalnızca `Decision=Approved` Item'lar işlenir; `Pending` olanlar `Rejected` sayılır.

- **New:** Katalogda ders oluşturulur (alanlar Bologna'dan). Çıktı varsa `Source=Bologna, VersionNo=1` sürüm.
- **Changed:** Değişen ders alanları güncellenir. `OutcomesChanged` ve yeni çıktı listesi boş değilse yeni `Source=Bologna` sürüm. Yeni liste boşsa çıktı değişikliği uygulanmaz (`Warning="Bologna'da çıktı yok"`).
- **Removed:** `IsActiveInCatalog=false`.
- **Unchanged:** işlem yok.
- Pasif bir ders listede yeniden görünürse `Changed` olur ve `IsActiveInCatalog=true` yapılır.
- Yeni sürüm oluşan her ders için: dönemi **Draft** olan açılışların `LearningOutcomeSetId`'si yeni sürüme taşınır. Draft dönemde sınav olamayacağı için eşleme kaybı yoktur.
- Batch `Applied`, `Department.BolognaSyncedAt = now`.
- Yinelenen kodlu satırlar eşleşmesiz kalır, `Warning` taşır ve onaylanamaz.

## 9. Audit

| Action | İçerik |
|---|---|
| `BolognaImportApplied` | batchId; new/changed/removed/rejected sayıları |
| `OutcomeSetCreated` | courseId, versionNo, source, çıktı sayısı, taşınan Taslak açılış Id'leri |
| `OfferingOutcomeSetUpgraded` | eski/yeni versionNo; silinen eşlemelerin eski değeri |
| `CatalogCourseDeactivated` / `CatalogCourseUpdated` | eski/yeni alanlar |
| `DepartmentUpdated` | (mevcut) `bolognaProgramId` değişikliği dahil |

Frontend `AUDIT_ACTION_LABELS`'a Türkçe karşılıklar eklenir.

## 10. Ekranlar (frontend)

- **Bölüm bilgisi (Dekanlık Paneli → Bölümler):** "Bologna program kimliği" alanı ve son eşitleme tarihi. Alanı Dekanlık girer (bölüm düzenleme Dekanlık'ındır); kimlik boşsa bölüm başkanı katalog sekmesinde "Program kimliği tanımlı değil, Dekanlığa başvurun" uyarısını görür.
- **Bölüm Paneli → Katalog Dersler:**
  - "Bologna'dan güncelle" düğmesi.
  - Yeni sütunlar: Yarıyıl, AKTS, Z/S, Çıktı sürümü ("v2 · Bologna"), "Katalogda yok" etiketi.
  - Eski "Bologna'dan getir" arama düğmesi kalkar.
  - Satır açılınca sürüm geçmişi, çıktılar ve "Elle yeni sürüm" (son sürümü düzenlenebilir listeye kopyalar; not zorunlu) görünür.
- **Aktarım görünümü:**
  - *Getiriliyor:* ilerleme ("42 / 118 ders"), İptal, "Başarısız olanları tekrar dene", "Başarısız olanları dışarıda bırakıp devam et".
  - *Karşılaştırma:* Yeni / Değişen / Kaldırılan / Değişmeyen sekmeleri; satır onay kutusu; alan farkı (eski üstü çizili, yeni vurgulu); açılınca çıktı farkı (eklenen yeşil, kaldırılan kırmızı); toplu onay/ret.
  - *Uygula:* özet ve "Taslak dönemdeki X açılış yeni sürüme geçecek" bilgisiyle onay penceresi.
  - Süren batch varsa katalog sekmesinde "Devam eden aktarım var" bandı.
- **OfferingDetailPage:** Aktif dönemde `latestOutcomeSetVersionNo > outcomeSetVersionNo` ise yetkililere "Öğrenme çıktıları güncellendi (vN → vM)" bandı; [Farkı gör] ve [Yeni sürüme geç] (eşlemelerin sıfırlanacağı uyarısıyla onay).
- **Sınav sihirbazı, 5. adım:** çıktı metinleri salt okunur; yalnızca soru numarası eşlemesi düzenlenir; ekleme/silme kalkar. Çıktı yoksa "Bu dersin öğrenme çıktısı tanımlı değil, bölüm başkanınıza başvurun."

## 11. Hata durumları

| Durum | Davranış |
|---|---|
| Site ulaşılamıyor (liste) | `502 BOLOGNA_UNAVAILABLE`, batch yok, veri değişmez |
| Liste ayrıştırılamıyor | `502 BOLOGNA_PARSE_FAILED`, batch yok |
| Detay alınamıyor | Item `Failed` + `Error`; diğerleri devam eder; tekrar denenebilir ya da `skip-failed` ile dışarıda bırakılır (K6) |
| Detayda çıktı tablosu yok | Item `Fetched`, boş çıktı, `Warning`; mevcut sürüm ezilmez |
| Eşzamanlı uygulama | `xmin` → `409 IMPORT_ALREADY_APPLIED` |
| Yinelenen kod | Eşleşmesiz + `Warning`, onaylanamaz |
| Sınırlar | İstek başına 15 sn, en fazla 4 eşzamanlı istek, `take` en fazla 20 |

KVKK: öğrenci verisi işlenmez; loglara yalnızca ders kodu ve batch Id yazılır.

## 12. Testler

**xUnit**
- `BolognaHtmlParser`, fixture'larla: 118 ders, yarıyıl/AKTS/Z/S, `sDgetir` kimliği, T/U saatleri, DÖÇ satırları, Türkçe karakterler; çıktı tablosu olmayan sayfa; bozuk HTML.
- `BolognaDiff`: New/Changed/Unchanged/Removed; boşluk ve büyük/küçük harf farkı değişiklik sayılmaz; sıra değişikliği değişikliktir; yinelenen kodlar; pasif dersin geri gelmesi.
- `BolognaImportService` (sahte `HttpMessageHandler`, gerçek ağ yok): başlatma hataları, `take` ile ilerleme, `Failed` tekrar deneme, `Failed` dışarıda bırakma (bekleyen varken `409`, sonrasında onaylanamaz, katalog değişmez), apply kuralları (§8), çift apply `409`, süren batch `409`.
- `OutcomeSetService`: Draft açılış taşınır; Active/Closed/Archived yerinde kalır; eski sürüm satırları değişmez; upgrade yalnızca Aktif, eşlemeleri siler ve audit'e yazar.
- Yetki: başka bölüm başkanı `403`; yardımcı öğretim elemanı upgrade yapamaz; Kapalı dönem upgrade `409`.
- Sınav kaydı: çıktı metni değiştirilemez; başka sürüme ait çıktı Id'si reddedilir; eşleme sınava özeldir (aynı dersin iki sınavı birbirini etkilemez).
- Migration: Postgres üzerinde v1 sürüm, açılış bağlantısı ve eşleme kopyası doğrulanır.

**Vitest**
- Karşılaştırma ekranı fark gösterimi.
- Sürüm bandı görünürlüğü (sorumlu / yardımcı / başkan / Kapalı dönem).
- 5. adımda metinlerin salt okunur olması.

**Uçtan uca (Playwright, canlı site)**
- BM aktarımı → karşılaştırma → onay → ders sayfasında yeni sürüme geçiş.
