# Selçuk SDS — Sınav Başarısı Analiz ve Değerlendirme Sistemi

Selçuk Üniversitesi Teknoloji Fakültesi için sınav sonuçlarının yüklendiği, puanlandığı, soru bazında analiz edildiği ve
ders/bölüm/fakülte raporlarının hazırlandığı web uygulaması.

## Kullanılan teknolojiler

| Katman | Teknoloji |
|---|---|
| Backend | ASP.NET Core 8 Web API, Entity Framework Core 8 (Npgsql), JWT kimlik doğrulama, BCrypt, ClosedXML |
| Veritabanı | PostgreSQL 16 |
| Frontend | React 18, TypeScript, Vite, Tailwind CSS, TanStack Query v5, React Router v6, Recharts, Axios, Lucide |
| Yapay zekâ | Google Gemini API (isteğe bağlı) |
| Dağıtım | Docker, docker-compose, Nginx, Render (tek servis Dockerfile + `render.yaml`) |
| Test | xUnit (backend), Vitest (frontend), GitHub Actions |

## Roller ve yetkiler

| Rol | Gördüğü / yapabildiği |
|---|---|
| Dekanlık | Fakültenin tüm bölümleri, dönem açma, kullanıcı ve bölüm başkanı atama, gönderilmiş raporlar, tüm işlem kayıtları |
| Bölüm Başkanlığı | Kendi bölümü: Bologna'dan ders aktarma, ders–öğretim elemanı ataması, **yalnızca "Bölüm Başkanlığına Gönder" ile gönderilmiş** raporlar, revizyon isteme, bölüm işlem kayıtları |
| Öğretim Elemanı (sorumlu) | Kendi dersleri: sınav oluşturma, dosya yükleme, cevap anahtarı, değerlendirme planı, rapor hazırlama/gönderme, yardımcısının kayıtları |
| Öğretim Elemanı Yardımcısı | Atandığı derste veri girişi; yaptığı her işlem kendi kullanıcı kimliğiyle kaydedilir |

Yetkiler yalnızca arayüzde değil API'de de denetlenir (`ScopeAuthorizationFilter`, `AccessRules`).

## Yerel kurulum

Gerekenler: .NET 8 SDK, Node.js 20+, PostgreSQL 16 (ya da Docker).

### Docker ile (önerilen)

```bash
cp .env.example .env        # POSTGRES_PASSWORD ve JWT_KEY değerlerini doldurun
docker compose up --build
```

- Arayüz: http://localhost:3000, API: http://localhost:5000/api, sağlık kontrolü: `/api/health`
- İlk açılışta veritabanı şeması otomatik oluşturulur (EF Core migration) ve iki başlangıç hesabı açılır (aşağıya bakın).

### Docker olmadan

```bash
# 1) Veritabanı bağlantısı (örnek; kendi şifrenizle)
cd backend
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=selcuk_sds;Username=sds;Password=<şifre>"
dotnet run                      # http://localhost:5000

# 2) Arayüz
cd ../frontend
npm ci
npm run dev                     # http://localhost:5173 (/api istekleri 5000'e yönlenir)
```

Windows'ta `start.ps1` iki servisi birlikte başlatır.

## Yapılandırma

Tüm gizli değerler **ortam değişkeni** ya da `dotnet user-secrets` ile verilir; depoda API anahtarı, gerçek şifre veya kişisel veri yoktur.

| Değişken | Açıklama |
|---|---|
| `DATABASE_URL` | `postgresql://kullanici:sifre@host:5432/db` (Render/Neon biçimi). Verilirse `ConnectionStrings__DefaultConnection` yerine kullanılır |
| `ConnectionStrings__DefaultConnection` | Npgsql bağlantı cümlesi |
| `Jwt__Key` | JWT imzalama anahtarı, en az 32 karakter (zorunlu) |
| `Seed__InitialPassword` | İlk Dekanlık ve Bölüm Başkanı hesaplarının geçici şifresi. Boşsa rastgele üretilir ve log'a bir kez yazılır |
| `Seed__InitialDepartmentHeadEmail` / `Seed__InitialDepartmentCode` | İlk Bölüm Başkanı hesabı (varsayılan `bm.baskan@selcuk.edu.tr`, `BM`) |
| `Gemini__ApiKey` | Google Gemini API anahtarı (isteğe bağlı) |
| `Gemini__Model` | Varsayılan model adı `GeminiClient.cs` içinde |
| `Seed__Demo` / `Seed__DemoPassword` | Yalnızca yerel sunum için örnek dönem/ders/kullanıcı oluşturur. Canlı sistemde `false` |
| `Swagger__Enabled` | API belgesi (`/swagger`) |

### Başlangıç hesapları ve şifre politikası

Canlı (demo olmayan) kurulumda yalnızca iki hesap açılır:

- `dekanlik@selcuk.edu.tr` — Dekanlık
- `bm.baskan@selcuk.edu.tr` — Bilgisayar Mühendisliği Bölüm Başkanı

İkisi de geçici şifreyle oluşturulur ve **ilk girişte şifre değiştirmeden sisteme girilemez**. Yöneticinin oluşturduğu
veya şifresini sıfırladığı her kullanıcı da geçici şifre alır ve ilk girişte şifresini değiştirmek zorundadır.

## Entegrasyonlar

### Bologna
Bölüm Başkanı, "Dönem Kurulumu" ekranından bölümün Bologna programını (`https://bologna.selcuk.edu.tr`) okuyarak
dersleri, AKTS/kredi ve öğrenme çıktılarını sisteme aktarır. Değişiklikler aktarılmadan önce farklar listesiyle gösterilir.

### Yapay zekâ (Gemini)
Anahtar yalnızca `Gemini__ApiKey` ortam değişkeninden okunur. Kullanıldığı yerler:
- Soru kitapçığından soru/cevap anahtarı ve kitapçıklar arası (A/B/C) eşleştirme önerisi,
- Sınavın genel değerlendirmesi taslağı (öğretim elemanı düzenleyip onaylar),
- Soru–öğrenme çıktısı eşleştirme önerisi.

Anahtar tanımlı değilse bu düğmeler "yapılandırılmamış" uyarısı verir; cevap anahtarı, eşleştirme ve değerlendirme elle
eksiksiz yapılabilir. Yapay zekâ önerileri öğretim elemanı onaylamadan hiçbir hesaplamada kullanılmaz.

## Değerlendirme akışı (özet)

1. Sınav oluşturulur, sınıf listesi (.xlsx) ve optik okuyucu çıktısı (.txt) ya da klasik puan listesi yüklenir.
2. Cevap anahtarı yapay zekâ ile kitapçıktan, elle ya da optik dosyadaki anahtar satırından alınır; ekranda gösterilir ve
   **öğretim elemanı onaylamadan puan hesaplanmaz**. Birden çok kitapçıkta soru/şık eşleştirmesi de onaylanmalıdır;
   analizde aynı soru tek satırda birleştirilir.
3. Değerlendirme planında gruplu ağırlıklar tanımlanır (ör. Vize grubu: sınav %70, proje %20, quiz %10 → dönem notunun %40'ı).
   Toplamlar 100'e tamamlanmadan plan kaydedilmez. Bonus ayrı bileşendir ve üst sınırı vardır.
4. Rapor sayfasında yüksek/orta/düşük başarılı örnek kağıt sayıları seçilir, sınavın genel değerlendirmesi yazılır
   (veya yapay zekâ taslağı düzenlenir) ve rapor **"Bölüm Başkanlığına Gönder"** ile gönderilir.
   Durumlar: Taslak → Gönderildi → Revizyon İstendi.
5. Tüm önemli işlemler (kim, ne, hangi ders/kayıt, ne zaman, eski/yeni değer) "İşlem Kayıtları" ekranında filtrelenip
   Excel olarak indirilebilir.

## Canlı yayın (Render)

1. Render hesabında **New → Blueprint** ile bu depo seçilir; `render.yaml` bir web servisi ve bir PostgreSQL oluşturur.
2. Render panelinde `Seed__InitialPassword` (ilk hesapların geçici şifresi) ve isteğe bağlı `Gemini__ApiKey` girilir.
   `Jwt__Key` Render tarafından rastgele üretilir.
3. İlk dağıtımda migration'lar çalışır ve iki başlangıç hesabı açılır. Adres: `https://<servis-adı>.onrender.com`.

Kök dizindeki `Dockerfile` arayüzü derleyip API ile aynı servisten sunar; başka bir Docker barındırıcısında (Koyeb vb.)
aynı ortam değişkenleriyle çalışır.

## Belgeler

- Kullanım kılavuzları (ekran görüntülü): [`docs/kullanim-kilavuzlari/`](docs/kullanim-kilavuzlari/) — Dekanlık, Bölüm Başkanı, Öğretim Elemanı, Yardımcı
- Son kontrollerde yapılan düzeltmeler: [`docs/Duzeltme_Aciklamalari.pdf`](docs/Duzeltme_Aciklamalari.pdf)
- Yedekleme ve geri yükleme: [`docs/yedekleme-ve-geri-yukleme.md`](docs/yedekleme-ve-geri-yukleme.md)

## Testler

```bash
dotnet test backend.tests           # backend (xUnit)
cd frontend && npm test             # frontend (Vitest)
```

## Klasör yapısı

```
backend/          ASP.NET Core API (Controllers, Services, Domain, Data/Migrations)
backend.tests/    xUnit testleri
frontend/         React uygulaması
docs/             Belgeler (yedekleme, kullanım kılavuzları)
ornek-dosyalar/   Anonim örnek optik/klasik sınav dosyaları
```
