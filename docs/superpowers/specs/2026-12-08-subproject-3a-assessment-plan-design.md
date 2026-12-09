# 3A. Alt Proje — Kural Sürümleri ve Değerlendirme Planı (Tasarım)

- **Tarih:** 2026-12-08
- **Üst belge:** `2026-12-08-sds-v2-system-design.md` (A.2, A.5, A.6 satır 3)
- **Durum:** Tasarım onaylandı (kullanıcı, 2026-12-08)
- **Bölümleme:** 3. alt proje üç parçaya bölündü:
  - **3A** (bu belge): kural sürümleri ve değerlendirme planı.
  - **3B:** kitapçık, iptal soru, çoklu doğru, boş/çift işaret, cevap anahtarının optikten okunması.
  - **3C:** şüpheli eşleşme onayı, `ScoreChange` (gerekçeli not değişikliği ve geri alma).

## 1. Amaç

Sabit "Vize %40 + Final %60" kuralını ve "en az 2 sınav" koşulunu kaldırmak. Bunların yerine şunlar gelir:
- her ders açılışı için ayarlanabilir bir değerlendirme planı;
- sürümlü not politikası ve sürümlü optik şablonlar.

Kesinleşmiş dönemlerin sonuçları kural değişikliklerinden etkilenmez (A.5).

## 2. Kullanıcı kararları

| # | Karar |
|---|---|
| P1 | Bir planda aynı türden birden fazla bileşen olabilir (örn. Quiz 1, Quiz 2). |
| P2 | Her bileşenin bir değerlendirme kaydı (`Exam`) olabilir. Giriş yöntemi **Optik**, **Klasik** (soru bazında) veya **Doğrudan not** (öğrenci başına tek puan) olur. Sınav kaydındaki proje puanı ek alanının yerini ayrı bir Proje bileşeni alır. |
| P3 | Planı sorumlu öğretim elemanı Taslak ve Aktif dönemde düzenler. Notu girilmiş bir bileşen silinemez. Dönem kapanınca plan kilitlenir. Bölüm başkanı ve Dekanlık planı yalnızca görür. Değişiklikler audit'e yazılır. |
| P4 | Diğer tüm tasarım kararlarında önerilen seçenek uygulanır (kullanıcı, 2026-12-08). |

## 3. Veri modeli

### 3.1 Not politikası

**`GradingPolicyVersion`** (yalnızca ekleme): `Id`, `VersionNo` (unique), `EffectiveFromTermId` (FK), `LetterGradeRangesJson`, `DefaultComponentsJson`, `Note?`, `CreatedAt`, `CreatedById?`.
- `DefaultComponentsJson`: `[{ name, type, weight, replacesIndex? }]`. Varsayılan değer: Vize 40, Final 60, Bütünleme (Final'in yerine).
- Harf aralıkları bugünkü doğrulayıcının kurallarıyla denetlenir: AA…FF, kesintisiz, çakışmasız, 0–100. DC "şartlı geçti" olarak kalır.
- Oluşturulduktan sonra güncellenmez ve silinmez.

**Yürürlükteki sürüm:** Bir dönem için yürürlükteki sürüm, `EffectiveFromTerm` o dönemle aynı ya da ondan önce olan sürümlerden en yenisidir. "Önce" sıralaması `(AcademicYear, Season)` ile yapılır; Güz < Bahar < Yaz.

**Bağlama:** `CourseOffering.GradingPolicyVersionId` (FK, zorunlu). Açılış oluşturulurken yürürlükteki sürüm yazılır. Yeni sürüm eklenince yalnızca **Taslak** dönemdeki açılışlar yeni sürüme taşınır. Bu kaydırmada açılışın planı değişmez, yalnızca harf aralıkları değişir. Aktif, Kapalı ve Arşiv dönemdeki açılışlar yerinde kalır.

`GradingRule` tablosu kaldırılır.

### 3.2 Optik şablon

**`OpticalTemplate`:** `Id`, `Name`, `IsActive` (en fazla bir aktif şablon), `CreatedAt`.

**`OpticalTemplateVersion`** (yalnızca ekleme):
- `Id`, `TemplateId`, `VersionNo` (şablon içinde unique), `CreatedAt`, `CreatedById?`;
- bugünkü alan sütunları: `StudentNoStart/End`, `ExamTypeCol`, `FullNameStart/End`, `BookletCol`, `AnswersStart`, `QuestionCount`.

**Davranış:**
- Şablon düzenlenince yeni bir sürüm eklenir.
- Şablon silinmez. Kullanılmayan bir şablon pasifleştirilir.
- `Exam.OpticalTemplateVersionId` (FK, nullable): optik dosya yüklenirken şablonun en son sürümüyle doldurulur. Yeniden okuma bu sürümle yapılır.

`OpticalFormSetting` tablosu kaldırılır.

### 3.3 Değerlendirme planı

**`AssessmentPlan`:** `Id`, `OfferingId` (unique), `UpdatedAt`, `UpdatedById?`.

**`PlanComponent`:**
- `Id`, `PlanId`, `Name` (≤ 60, plan içinde unique), `Type`, `Weight` (0–100, tamsayı), `ReplacesComponentId?`, `OrderNo`;
- `Type` değerleri: `Midterm | Final | Makeup | Project | Homework | Lab | Quiz`.

**Doğrulama** (kayıt sırasında, tek yerde: `AssessmentPlanRules`, saf sınıf):
1. Yerine geçmeyen bileşenlerin ağırlık toplamı tam 100'dür.
2. `ReplacesComponentId` dolu olan bileşenin türü `Makeup`, hedefinin türü `Final` olmalıdır. Hedef aynı plandadır. Bir Final'in yerine en fazla bir bileşen geçebilir.
3. Yerine geçen bileşenin ağırlığı 0 kaydedilir ve hedefinin ağırlığını kullanır.
4. En az bir bileşen bulunur. Bileşen adları boş olamaz.

**Varsayılan plan:** Açılış oluşturulurken bağlı politika sürümünün `DefaultComponentsJson` değerinden kurulur.

### 3.4 Değerlendirme kaydı (`Exam`)

- **Yeni alan:** `PlanComponentId` (FK, zorunlu, unique). Bir bileşenin en fazla bir değerlendirme kaydı olur.
- **Kaldırılan kısıt:** Unique `(OfferingId, ExamType)` indeksi kalkar. `ExamType` alanı korunur, bileşenin türüne göre doldurulur. Bir sonraki temizlikte kaldırılacaktır.
- **Giriş yöntemi:** `EvaluationType` alanına `DirectScore` eklenir. Bu yöntemle oluşturulan bir sınav kaydında şunlar **bulunmaz**:
  - soru ve cevap anahtarı,
  - optik kayıt,
  - öğrenme çıktısı eşlemesi.

  Öğrenci başına tek puan (`FinalExamScore`) girilir.
- **Proje puanı:** `ExamStudent.ProjectScore` sütunu yeni kayıtlarda 0 kalır. Mevcut değerler korunur, çünkü `FinalExamScore` içinde zaten yer alıyorlar. Proje puanı yükleme ucu kaldırılır.

### 3.5 Migration

1. Mevcut `GradingRule` satırı politika sürümü v1 olur.
   - Başlangıç dönemi: en eski dönem.
   - Harf aralıkları kopyalanır.
   - Varsayılan bileşenler: Vize %MidtermWeight, Final %FinalWeight, Bütünleme (Final'in yerine).
2. Tüm açılışlar v1 politika sürümüne bağlanır.
3. Her `OpticalFormSetting` satırı bir `OpticalTemplate` ve onun v1 sürümü olur. `IsActive` değeri korunur. Mevcut sınavların `OpticalTemplateVersionId` değeri boş kalır, çünkü eski kayıtlarda hangi şablonun kullanıldığı bilinmiyor.
4. Her açılışa v1'den bir plan kurulur.
5. Mevcut sınavlar kendi türlerindeki bileşene bağlanır.
6. Eski tablolar kaldırılır.
7. Migration, veri içeren bir PostgreSQL veritabanında `pg_dump` yedeği alındıktan sonra denenir.

## 4. Bileşenler (backend)

| Birim | Sorumluluk |
|---|---|
| `AssessmentPlanRules` (static, saf) | Plan doğrulaması (§3.3) |
| `TermScoreCalculator` (static, saf) | Bileşen puanları, ağırlıklar ve yerine geçme bilgisinden öğrenci dönem puanını hesaplar. Girmeyen öğrenci 0 alır ve "Girmedi" olarak işaretlenir. Yerine geçmede büyük olan alınır. Harf notu ve durum bu hesaptan çıkar. |
| `GradingPolicyService` | Sürüm oluşturma, yürürlükteki sürümün bulunması, açılışa bağlama ve Taslak açılışların kaydırılması |
| `OpticalTemplateService` | Şablon oluşturma, yeni sürüm, aktifleştirme ve pasifleştirme |
| `AssessmentPlanService` | Varsayılan planın kurulması, planın güncellenmesi (kilit ve yetki kurallarıyla), audit kaydı |
| `ScoringService` (değişir) | Dönem değerlendirmesi ve Excel çıktısı `TermScoreCalculator` ile plandan üretilir. `DirectScore` akışı eklenir. |

## 5. API

| Uç | Davranış |
|---|---|
| `GET /api/grading-policies` | Sürümler, yeniden eskiye. Tüm personel görebilir. |
| `POST /api/grading-policies` | Yalnızca Dekanlık. Yeni sürüm ekler ve Taslak açılışları kaydırır. Yanıt: sürüm ve taşınan açılış sayısı. |
| `GET /api/optical-templates` | Şablonlar ve son sürümleri |
| `POST /api/optical-templates` | Yeni şablon ekler (v1). Yalnızca Dekanlık. |
| `POST /api/optical-templates/{id}/versions` | Yeni sürüm ekler. Yalnızca Dekanlık. |
| `POST /api/optical-templates/{id}/activate` · `/deactivate` | Yalnızca Dekanlık |
| `GET /api/optical-templates/{id}/versions` | Sürüm geçmişi |
| `GET /api/offerings/{id}/assessment-plan` | Açılışı görebilen herkes |
| `PUT /api/offerings/{id}/assessment-plan` | Gövde: `{ components: [{ id?, name, type, weight, replacesComponentIndex? }] }`. Yalnızca sorumlu öğretim elemanı; dönem Taslak ya da Aktif olmalıdır (aksi halde `409 TERM_LOCKED`). Notu girilmiş bir bileşenin kaldırılması `409 COMPONENT_HAS_SCORES` ile reddedilir. Doğrulama hatası `400 INVALID_PLAN`. |
| `POST /api/offerings/{id}/exams` | Gövde `{ planComponentId, evaluationType, … }`. Bileşenin zaten bir sınavı varsa mevcut sınav döner (bugünkü "oluştur veya getir" davranışı). |
| `PUT /api/exams/{id}/direct-scores` | Gövde `[{ studentId, score }]`. Yalnızca `DirectScore` yöntemindeki sınavlar için. Yetki kuralları mevcut puan girişiyle aynıdır. Kapalı dönemde gerekçe zorunludur. |

**Değişen uçlar:**
- `GET /api/offerings/{id}` yanıtına `gradingPolicyVersionNo` eklenir.
- `GET /api/offerings/{id}/term-evaluation` yanıtı plan bileşenleriyle gelir: `components: [{ id, name, type, weight, replacesComponentId }]`, öğrenci başına `componentScores: { [componentId]: number | null }`.
- Dönem değerlendirmesi, yerine geçmeyen tüm bileşenlerin sınavı tamamlanmadıysa `409 PLAN_INCOMPLETE` döner ve eksik bileşenleri listeler.

**Kaldırılan uçlar:** `/api/admin/grading-rules*`, `/api/admin/optical-settings*`, `/api/admin/optical-forms*` (yerlerini yukarıdaki uçlar alır) ve proje puanı yükleme ucu.

## 6. Audit

| Action | İçerik |
|---|---|
| `GradingPolicyVersionCreated` | versionNo, effectiveFromTermId, taşınan Taslak açılış Id'leri |
| `OpticalTemplateVersionCreated` | templateId, versionNo |
| `OpticalTemplateActivated` / `Deactivated` | templateId |
| `AssessmentPlanChanged` | offeringId, eski ve yeni bileşen listesi |

Frontend'deki `AUDIT_ACTION_LABELS` sözlüğüne bu eylemlerin Türkçe karşılıkları eklenir.

## 7. Ekranlar (frontend)

- **Dekanlık Paneli → Not Politikası:** Bugünkü not kuralları paneli sürüm listesine dönüşür. "Yeni sürüm" formunda başlangıç dönemi, harf aralıkları, varsayılan bileşenler ve not alanları bulunur.
- **Dekanlık Paneli → Optik Şablonlar:** Bugünkü panel korunur. Kaydetmek yeni bir sürüm oluşturur ve sürüm geçmişi görünür.
- **Ders sayfası → Değerlendirme Planı sekmesi:**
  - bileşen tablosu (ad, tür, ağırlık, yerine geçtiği bileşen);
  - ağırlık toplamı göstergesi (100 olmadan kaydedilemez);
  - düzenleme yalnızca yetkili kullanıcıya açık; diğer kullanıcılar salt okunur görür.
- **Ders sayfası → Sınavlar sekmesi:** Bugünkü üç sabit kartın yerini her bileşen için bir kart alır. Kartta yöntem seçilerek değerlendirme başlatılır. Doğrudan not yönteminde liste yüklenir ve not tablosu açılır.
- **Dönem değerlendirmesi:** Sütunlar plandan üretilir. Plan tamamlanmadıysa eksik bileşenler listelenir.

## 8. Hata durumları

| Durum | Davranış |
|---|---|
| Ağırlık toplamı 100 değil, yerine geçme geçersiz, ad tekrarı | `400 INVALID_PLAN` + açıklama |
| Kapalı veya Arşiv dönemde plan değişikliği | `409 TERM_LOCKED` |
| Notu olan bileşenin silinmesi | `409 COMPONENT_HAS_SCORES` |
| Eksik plan ile dönem değerlendirmesi | `409 PLAN_INCOMPLETE` + eksik bileşenler |
| Aynı başlangıç dönemli iki politika sürümü | İzin verilir. Yürürlükteki sürüm, en yüksek `VersionNo`'ya sahip olandır. |

KVKK: Audit ve loglara öğrenci verisi yazılmaz. Testlerde sentetik veri kullanılır.

## 9. Testler

**xUnit**
- `AssessmentPlanRules`: toplam 100, yerine geçme kuralları, ad tekrarı.
- `TermScoreCalculator`: ağırlıklı toplam, Girmedi, büyük olanın alınması, harf notu ve DC, birden fazla quiz.
- `GradingPolicyService`: yürürlükteki sürümün bulunması (sezon sıralaması), Taslak kaydırma; Aktif, Kapalı ve Arşiv açılışların yerinde kalması.
- `AssessmentPlanService`: yetki (sorumlu evet; yardımcı, başkan ve Dekanlık hayır), kilit, notu olan bileşenin silinememesi, audit.
- `DirectScore` akışı ve dönem değerlendirmesi API'si; `PLAN_INCOMPLETE`.
- Migration: PostgreSQL üzerinde v1 sürümler, planlar ve sınav-bileşen bağlantısı.

**Vitest**
- Plan düzenleyicide ağırlık toplamı ve doğrulama mesajları.
- Bileşen kartları ve yetkiye göre görünürlük.
- Dönem değerlendirmesi sütunlarının plandan üretilmesi.

**Uçtan uca (Playwright):** plan düzenleme (Vize 30, Quiz 1 %10, Quiz 2 %10, Final 50) → doğrudan not girişi → dönem değerlendirmesi.

## 10. Kapsam dışı

- Kitapçık, iptal soru, çoklu doğru, boş/çift işaret (3B).
- Şüpheli eşleşme onayı, `ScoreChange` (3C).
- Soru–çıktı puan payları (4. alt proje).
