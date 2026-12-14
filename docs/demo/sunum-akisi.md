# SDS Sunum Akışı (2026-12-09)

Tüm öğrenci verileri sentetiktir (KVKK). Gerçek örnek dosyaları (`ornek_optik_cikti.txt`, `Sinif_Listesi.xlsx`) **yüklemeyin**.

## 1. Başlatma

**Seçenek A — geliştirme modu (önerilen, bugüne kadar hep bununla doğrulandı)**
1. Docker Desktop açık olsun. Veritabanı: `docker compose up -d postgres`
2. Proje kökünde: `./start.ps1`
   - Backend `http://localhost:5000` adresinde, yeni bir pencerede açılır.
   - Frontend `http://localhost:5173` adresinde açılır.
3. Tarayıcıda: http://localhost:5173

**Seçenek B — tam Docker (nginx ile)**
- `docker compose up -d --build`, ardından http://localhost:3000
- İki seçenek aynı anda çalıştırılamaz; ikisi de 5000 portunu kullanır. Birinden diğerine geçmeden önce `docker compose stop backend frontend`.

## 2. Hesaplar (şifre: `<Seed__DemoPassword>`)

| Hesap | Rol |
|---|---|
| dekanlik@selcuk.edu.tr | Dekanlık |
| ogretim@selcuk.edu.tr | Bilgisayar Mühendisliği bölüm başkanı |
| ahmet@selcuk.edu.tr | Öğretim elemanı (FİZİK-1 sorumlusu) |
| zeynep@selcuk.edu.tr | Öğretim elemanı (MATEMATİK-1 yardımcısı) |
| eem.baskan@ / mm.baskan@ / mek.baskan@ / mmm.baskan@selcuk.edu.tr | Elektrik-Elektronik, Makine, Mekatronik, Metalurji ve Malzeme bölüm başkanları (demo); her biri Bölüm Paneli → Ders Açılışları → "Dönemi Bologna'dan Başlat" ile kendi bölümünün derslerini çeker |

Bologna'dan açılan öğretim elemanı hesaplarının e-postası, selcuk.edu.tr personel rehberindeki profilinden alınır. Rehberde bulunamayan kişiye geçici adres verilir ve dönem başlatma sonucunda uyarı gösterilir. Mevcut hesaplar için: Bölüm Paneli → Kullanıcılar → "E-postaları Personel Rehberinden Güncelle".

## 3. Tıklama sırası

1. **Dekanlık** (`dekanlik@…`)
   - Dekanlık Paneli → Bölümler: BM için Bologna program kimliği "Tanımlı".
   - Dönemler, kullanıcılar, rol atamaları, denetim kayıtları.
2. **Bölüm başkanı** (`ogretim@…`) → Bölüm Paneli → Katalog Dersler
   - Yarıyıl, AKTS, Z/S ve "Çıktı sürümü" sütunları.
   - FİZİK-1 veya MATEMATİK-1 satırını açın: sürüm geçmişi görünür (v1 · Bologna, v2 · Elle).
   - "Bologna'dan güncelle" canlı siteden ~120 dersi getirir. Yaklaşık **4–5 dakika** sürer. Canlı göstermek yerine ilerleme ekranını gösterip **"Aktarımı iptal et"** ile kapatmak güvenlidir.
   - Ders Açılışları: dönem, sorumlu ve yardımcı atama.
3. **Öğretim elemanı** (`ahmet@…`) → Derslerim → **FİZİK-1** (`/offerings/4`)
   - **Vize** (çoktan seçmeli, optik, A/B kitapçık, 20 öğrenci) → Analiz (`/offerings/4/exams/3/analysis`):
     - özet: ortalama 60.3, başarı %79, katılım 19/20;
     - puan dağılımı grafiği, soru analizi, öğrenme çıktısı başarıları;
     - Excel indir.
   - Eşleştirmeyi göstermek için: Vize → Sınavı Düzenle → Veri Eşleştirme (tam 17, yakın 1, elle 1).
     - **Uyarı:** "Otomatik Eşleştir"e basmayın. Basılırsa elle yapılan eşleştirmeler ve "Sınava Girmedi" işareti silinir.
   - **Final** (klasik, 5 soru) → Analiz (`/offerings/4/exams/4/analysis`).
   - **Dönem Değerlendirme** (`/offerings/4/term-evaluation`):
     - Vize %40 + Final %60, harf notları;
     - ortalama 55.78, geçme %65;
     - Excel indir.
4. **Çıktı sürüm bandı:** `ahmet@…` ile MATEMATİK-1 açılışında sürüm yükseltme bandı bir kez kullanıldı. Bandı göstermek için başkan hesabıyla elle yeni bir çıktı sürümü eklemek yeterli: "v2 → v3" bandı görünür.

## 4. Canlı bir şey bozulursa

Hazır ekran görüntüleri: `C:\Users\hsyng\OneDrive\Masaüstü\selcuk-sds\.playwright-mcp\`
- `demo-01` … `demo-07`: FİZİK-1 akışı.
- `e2e-01` … `e2e-09`: Bologna aktarımı ve sürüm bandı.

Sentetik yükleme dosyaları: `C:\Users\hsyng\OneDrive\Masaüstü\selcuk-sds\.playwright-mcp\demo-files\`
- `demo_fizik1_sinif_listesi.xlsx`
- `demo_fizik1_vize_optik.txt`
- `demo_fizik1_final_klasik.xlsx`

## 5. Yönergenin kalan maddeleri (2026-12-09 eklendi)

| Yönerge | Nerede gösterilir |
|---|---|
| Değerlendirme planı (§3: ağırlıklar, bütünleme, proje, ödev, quiz) | Dönem Değerlendirme sayfası → plan düzenleyici |
| Dönemi Bologna'dan başlatma, hoca/yardımcı atama | Bölüm Paneli → Bologna dönem kurulumu, Ders Açılışları |
| Rol geçişi | Üst çubuktaki "Öğretim Elemanı / Bölüm Başkanı (Dekanlık)" anahtarı; öğretim elemanı görünümünde yalnızca kişinin kendi dersleri görünür, yönetim panelleri ve denetim kayıtları gizlenir |
| Yanlış açılan dersi silme | Bölüm Paneli → Ders Açılışları → "Sil" ya da kutucuklarla seçip "Seçilenleri Sil" (onaylı). Yalnızca dersin bölümünün başkanı (Dekanlık Bölüm Paneli'ne erişemez), açık dönemde ve sınavı olmayan derste; ders katalogda kalır, işlem denetim kaydına yazılır |
| Yapay zekâ ile cevap anahtarı (§3, §4) | Sınavı Düzenle → Cevap Anahtarı → "Soru dosyasından yapay zekâ ile anahtar çıkar". Okunamayan sorular sarı işaretlenir; "Taslağı anahtara aktar" → kontrol → "Cevap anahtarını kaydet". |
| Soru–çıktı eşleştirmesi (§4) | Sınavı Düzenle → Öğrenme Çıktıları → "Yapay zekâ ile öner". Her soru için Birincil/İkincil ilişki ve % pay seçilir; bir sorunun payları toplamı %100'ü aşamaz (çift sayım yok). |
| İyileştirme önerileri (§4) | Sınav Analizi sayfasının altı: "Yapay zekâ ile öneri üret". Öneriler kabul edilir, düzenlenir veya reddedilir; öğretim elemanı kendi değerlendirmesini de yazar. Analizle tutarsız öneriler sunucuda elenir. |
| Raporlar: PDF, Word, Excel (§5) | Analiz ve Dönem Değerlendirme sayfalarında "Rapor (PDF / Word)" düğmesi. Bölüm başkanı için Bölüm Paneli'nde, Dekanlık için Dekanlık → Gönderilen Raporlar'da bölüm ve dönem seçilerek "Bölüm raporu"; Dekanlık → Dönemler'de "Fakülte raporu". PDF için tarayıcıda "PDF olarak kaydet / Yazdır" kullanılır. |
| MÜDEK önlem takibi ve soru bankası (§5) | Ders sayfası → "Sürekli İyileştirme ve Soru Bankası" (`/offerings/4/improvement`). Demo: DÖÇ1 için bir önlem ve S7 için bir banka sorusu (Vize başarısı %57,89). |
| İşlem/hata kayıtları, yapay zekâ model kaydı (§2, §4) | Dekanlık → Denetim Kayıtları → en altta "Sistem Kayıtları" (Yapay zekâ çağrıları / Hata kayıtları) |
| Yedekleme ve geri yükleme (§6) | `docs/yedekleme-ve-geri-yukleme.md`, `scripts/backup.ps1`, docker-compose `backup` servisi |

**Yapay zekâ için ön koşul:** Geçerli bir Gemini API anahtarı gerekir:
`dotnet user-secrets set "Gemini:ApiKey" "<anahtar>" --project backend`, ardından backend'i yeniden başlatın.
Anahtar yoksa ya da geçersizse yapay zekâ düğmeleri anlaşılır bir hata mesajı gösterir ve sistemin geri kalanı çalışmaya devam eder.

## 6. Bilinen sınırlamalar

- **Kitapçıklar:** Her kitapçık kendi cevap anahtarıyla puanlanır. Soru analizi ise soru numarasına göre birleşiktir; kitapçıklar arası soru sırası eşlemesi yoktur.
- **Aktif optik şablon:** Gerçek `ornek_optik_cikti.txt` dosyasının sütun düzeniyle uyuşmuyor. Sentetik dosya şablona uygun üretildi. Şablon Dekanlık → Optik Form Şablonu'ndan kod değişikliği yapmadan uyarlanabilir.
