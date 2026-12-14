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
| Sistem Admini (Bilgi İşlem) | Yönetici hesapları (Dekanlık/Sistem Admini açma, Dekanlık rolü, pasifleştirme), yalnızca yönetici şifrelerini sıfırlama, yapay zekâ anahtarı/modeli, sistem bilgisi, hata kayıtları. **Akademik verilere erişemez** |

Yetkiler yalnızca arayüzde değil API'de de denetlenir (`ScopeAuthorizationFilter`, `AccessRules`).

## Yerel kurulum

Gerekenler: .NET 8 SDK, Node.js 20+, PostgreSQL 16 (ya da Docker).

### Docker ile (önerilen)

```bash
cp .env.example .env        # POSTGRES_PASSWORD ve JWT_KEY değerlerini doldurun
docker compose up --build
```

- Arayüz: http://localhost:3000, API: http://localhost:5000/api, sağlık kontrolü: `/api/health`
- İlk açılışta veritabanı şeması otomatik oluşturulur (EF Core migration) ve Teknoloji Fakültesi, 5 bölüm ile başlangıç hesapları (sistem admini, dekan, 5 bölüm başkanı) açılır (aşağıya bakın).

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

> **Not:** Geliştirme ortamında (`ASPNETCORE_ENVIRONMENT=Development`) PostgreSQL'e bağlanılamazsa uygulama bellek-içi
> veritabanıyla açılır ve başlangıçta bir uyarı yazar. Bu durumda **veriler kalıcı olmaz**, uygulama kapanınca silinir.
> Gerçek kullanımda PostgreSQL'in çalıştığından ve bağlantı cümlesinin doğru olduğundan emin olun.

Windows'ta `start.ps1` iki servisi birlikte başlatır.

## Yapılandırma

Tüm gizli değerler **ortam değişkeni** ya da `dotnet user-secrets` ile verilir; depoda API anahtarı, gerçek şifre veya kişisel veri yoktur.

| Değişken | Açıklama |
|---|---|
| `DATABASE_URL` | `postgresql://kullanici:sifre@host:5432/db` (Render/Neon biçimi). Verilirse `ConnectionStrings__DefaultConnection` yerine kullanılır |
| `ConnectionStrings__DefaultConnection` | Npgsql bağlantı cümlesi |
| `Jwt__Key` | JWT imzalama anahtarı, en az 32 karakter (zorunlu) |
| `Seed__InitialPassword` | İlk Dekanlık, Bölüm Başkanı ve Sistem Admini hesaplarının geçici şifresi. Boşsa rastgele üretilir ve log'a bir kez yazılır |
| `Seed__InitialSystemAdminEmail` | İlk Sistem Admini hesabı (varsayılan `sistem.admin@selcuk.edu.tr`; boş bırakılırsa açılmaz) |
| `Secrets__SettingsKey` | Ekrandan girilen API anahtarını veritabanında şifrelemek (AES-GCM) için anahtar. Verilmezse `Jwt__Key`'den türetilir; değişirse kayıtlı anahtar yeniden girilmelidir |
| `Seed__InitialDepartmentHeads` | `true` (varsayılan): bölümler ilk oluşturulurken her bölümün başkan hesabı da açılır |
| `Gemini__ApiKey` | Google Gemini API anahtarı (isteğe bağlı). Sistem Admini ekranından anahtar kaydedilmemişse kullanılır |
| `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password`, `Smtp__From`, `Smtp__FromName`, `Smtp__EnableSsl` | E-posta sunucusu (isteğe bağlı). `Smtp__Host` ve `Smtp__From` doluysa toplu giriş bilgileri e-postayla gider; boşsa başkana CSV/PDF liste verilir. Durum Sistem Admini → Sistem Bilgisi'nde görünür |
| `Smtp__LoginUrl` | E-postaya yazılacak giriş sayfası adresi (isteğe bağlı; Gmail API ile de kullanılır) |
| `Gmail__ClientId`, `Gmail__ClientSecret`, `Gmail__RefreshToken`, `Gmail__SenderEmail` | SMTP yerine Gmail API (HTTPS) ile e-posta; SMTP portlarını kapatan barındırıcılar için (ör. Render ücretsiz plan). Üçü doluysa SMTP yerine Gmail API kullanılır; yenileme anahtarı `gmail.send` izniyle gönderen Google hesabından alınır (gönderen boşsa `Smtp__From`) |
| `Gemini__Model` | Varsayılan `gemini-3.5-flash-lite` (hızlı model; Sistem Admini ekranından da değiştirilebilir) |
| `Gemini__FallbackModel` / `Gemini__PrimaryAttemptSeconds` | Ana model yoğunsa (429/500/503) ya da bu süre (varsayılan 60 sn) içinde yanıt vermezse istek yedek modele gider (varsayılan `gemini-3.1-flash-lite`; boş: yedek yok) |
| `Seed__Demo` / `Seed__DemoPassword` | Yalnızca yerel sunum için örnek dönem/ders/kullanıcı oluşturur. Canlı sistemde `false` |
| `Swagger__Enabled` | API belgesi (`/swagger`) |

### Başlangıç hesapları ve şifre politikası

Canlı (demo olmayan) kurulumda Teknoloji Fakültesi ve 5 bölümü oluşturulurken şu hesaplar da açılır (dekan ve
bölüm başkanları selcuk.edu.tr telefon rehberi ile bölümlerin yönetim sayfalarından):

- `hkahramanli@selcuk.edu.tr` — Dekanlık (Prof. Dr. Humar Kahramanlı Örnek)
- `basciftci@selcuk.edu.tr` — Bilgisayar Mühendisliği Bölüm Başkanı (Prof. Dr. Fatih Başçiftçi)
- `isaritas@selcuk.edu.tr` — Elektrik-Elektronik Mühendisliği Bölüm Başkanı (Prof. Dr. İsmail Sarıtaş)
- `sneseli@selcuk.edu.tr` — Makine Mühendisliği Bölüm Başkanı (Prof. Dr. Süleyman Neşeli)
- `aliyasar@selcuk.edu.tr` — Mekatronik Mühendisliği Bölüm Başkanı (Doç. Dr. Ali Yaşar)
- `macarer@selcuk.edu.tr` — Metalurji ve Malzeme Mühendisliği Bölüm Başkanı (Prof. Dr. Mustafa Acarer)
- `sistem.admin@selcuk.edu.tr` — Sistem Admini (Bilgi İşlem)

Dekan ve başkanlar yalnızca bölümlerin oluşturulduğu açılışta açılır; Sistem Admini sonradan silerse yeniden açılmaz.
Hepsi geçici şifreyle oluşturulur ve **ilk girişte şifre değiştirmeden sisteme girilemez**. Yöneticinin oluşturduğu
veya şifresini sıfırladığı her kullanıcı da geçici şifre alır ve ilk girişte şifresini değiştirmek zorundadır.

## Entegrasyonlar

### Bologna
Bölüm Başkanı, "Dönemi Bologna'dan Başlat" ekranından bölümün Bologna programını (`https://bolognayeni.selcuk.edu.tr`) okuyarak
dersleri, AKTS ve T/U saatlerini, ders öğrenim çıktılarını ve dersin öğretim elemanlarını sisteme aktarır. Koordinatör dersin
sorumlusu, dersin diğer öğretim elemanları yardımcı olarak atanır; sistemde hesabı olmayanlar için hesap açılır (e-posta
selcuk.edu.tr personel rehberinden alınır, ilk girişte şifre değişimi zorunludur). Değişiklikler aktarılmadan önce farklar
listesiyle gösterilir.

Bölümün program kimliği, programın ders sayfası adresindeki kısımdır:
`https://bolognayeni.selcuk.edu.tr/<program kimliği>/dersler`. Teknoloji Fakültesi bölümleri:

| Bölüm | Program kimliği |
|---|---|
| Bilgisayar Mühendisliği | `teknoloji_fakultesi-bilgisayar_muhendisligi` |
| Elektrik-Elektronik Mühendisliği | `teknoloji_fakultesi-elektrikelektronik_muhendisligi` |
| Makine Mühendisliği | `teknoloji_fakultesi-makine_muhendisligi` |
| Mekatronik Mühendisliği | `teknoloji_fakultesi-mekatronik_muhendisligi` |
| Metalurji ve Malzeme Mühendisliği | `teknoloji_fakultesi-metalurji_ve_malzeme_muhendisligi` |

Eski `bologna.selcuk.edu.tr` kimlikleri açılışta (migration ve başlangıç verisi) bu kimliklere taşınır. İkinci öğretim
programları `-io` ekiyle (`teknoloji_fakultesi-bilgisayar_muhendisligi-io`) ayrıca tanımlanabilir.

**Bologna adresi değişirse:** Sistem Admini, Sistem Yönetimi > **Bologna Kaynağı** sekmesinde yeni site adresini girer
(varsayılan `https://bolognayeni.selcuk.edu.tr`). "Bağlantıyı Test Et" bir Teknoloji Fakültesi programının ders listesini
yeni adresten okuyup ders sayısını gösterir; test başarısızsa kaydetmeden önce uyarı verilir. Adres http(s) olmalı; soru
işareti, `#`, kullanıcı adı/şifre ve yerel/iç ağ adresleri kabul edilmez. Değişiklik işlem kaydına yazılır ve yeniden
başlatma gerekmeden sonraki aktarımlar bu adresten yapılır; Dekanlık > Bölümler'deki adres yapıştırma da bu adresi tanır.
Ekranda değer yoksa yerleşik varsayılan kullanılır. Yalnızca adres değiştiyse kod değişikliği gerekmez; sitenin sayfa yapısı
(tablolar, başlıklar) değişirse okuyucunun (`BolognaHtmlParser`) güncellenmesi gerekir.

### Yapay zekâ (Gemini)
Anahtar iki yoldan verilir: Sistem Admini ekranı (öncelikli; veritabanında
AES-GCM ile şifreli saklanır, ekranda yalnızca son 4 karakteri görünür) ya da `Gemini__ApiKey` ortam değişkeni (ekranda
kayıtlı anahtar yoksa veya silinirse kullanılır). Anahtar hiçbir zaman depoya yazılmaz. Kullanıldığı yerler:
- Soru kitapçığından soru/cevap anahtarı ve kitapçıklar arası (A/B/C) eşleştirme önerisi,
- Sınavın genel değerlendirmesi taslağı (öğretim elemanı düzenleyip onaylar),
- Soru–öğrenme çıktısı eşleştirme önerisi.

Anahtar tanımlı değilse bu düğmeler "yapılandırılmamış" uyarısı verir; cevap anahtarı, eşleştirme ve değerlendirme elle
eksiksiz yapılabilir. Yapay zekâ önerileri öğretim elemanı onaylamadan hiçbir hesaplamada kullanılmaz.

## Değerlendirme akışı (özet)

1. Sınav oluşturulur; türü Çoktan Seçmeli, Açık Uçlu (Klasik) veya Karma (test + klasik) seçilir. Sınıf listesi (.xlsx)
   ve optik okuyucu çıktısı (.txt) ya da klasik puan listesi yüklenir. Karma sınavda klasik soruların puanları sınıf
   listesindeki "Soru N" sütunlarından okunur.
2. Cevap anahtarı yapay zekâ ile kitapçıktan, elle ya da optik dosyadaki anahtar satırından alınır; ekranda gösterilir ve
   **öğretim elemanı onaylamadan puan hesaplanmaz**. Birden çok kitapçıkta soru/şık eşleştirmesi de onaylanmalıdır;
   analizde aynı soru tek satırda birleştirilir.
3. Değerlendirme planında gruplu ağırlıklar tanımlanır (ör. Vize grubu: sınav %70, proje %20, quiz %10 → dönem notunun %40'ı).
   Toplamlar 100'e tamamlanmadan plan kaydedilmez. Bonus ayrı bileşendir ve üst sınırı vardır.
4. Rapor sayfasında yüksek/orta/düşük başarılı örnek kağıt sayıları seçilir, sınavın genel değerlendirmesi yazılır
   (veya yapay zekâ taslağı düzenlenir) ve rapor **"Bölüm Başkanlığına Gönder"** ile gönderilir.
   Durumlar: Taslak → Gönderildi → Revizyon İstendi.
5. Analizde her soru için güçlük (p) ve ayırt edicilik (D, üst/alt %27) indeksleri hesaplanır. Sınav başarı eşiği ve
   öğrenme çıktısı başarı eşiği Dekanlığın sürümlü not politikasından gelir (varsayılan %50); politika değişikliği
   yalnızca seçilen yürürlük dönemi ve sonrasındaki açık dönemlere uygulanır, kapanmış dönem sonuçları değişmez.
6. Tüm önemli işlemler (kim, ne, hangi ders/kayıt, ne zaman, eski/yeni değer) "İşlem Kayıtları" ekranında filtrelenip
   Excel olarak indirilebilir.

## Canlı yayın (Render)

1. Render hesabında **New → Blueprint** ile bu depo seçilir; `render.yaml` bir web servisi ve bir PostgreSQL oluşturur.
2. Render panelinde `Seed__InitialPassword` (ilk hesapların geçici şifresi) ve isteğe bağlı `Gemini__ApiKey` girilir.
   `Jwt__Key` Render tarafından rastgele üretilir.
3. İlk dağıtımda migration'lar çalışır; fakülte, 5 bölüm ve 7 başlangıç hesabı (sistem admini, dekan, 5 bölüm başkanı)
   `Seed__InitialPassword` şifresiyle açılır. Adres: `https://<servis-adı>.onrender.com`. Ardından `Smtp__LoginUrl` bu
   adresin `/login` sayfasına ayarlanır.

Render ücretsiz planının kısıtları:

- Ücretsiz web servislerinde SMTP portları (25, 465, 587) kapalıdır. E-posta bu yüzden Gmail API ile (HTTPS) gönderilir:
  Google Cloud'da Gmail API açılır, OAuth istemcisi oluşturulur, OAuth Playground'da `https://www.googleapis.com/auth/gmail.send`
  izniyle yenileme anahtarı alınır ve Render'a `Gmail__ClientId`, `Gmail__ClientSecret`, `Gmail__RefreshToken`,
  `Gmail__SenderEmail` girilir. OAuth uygulaması "Testing" durumunda kalırsa yenileme anahtarı 7 gün sonra geçersiz olur;
  "In production" yapılmalıdır. E-posta yapılandırılmazsa başkana CSV/PDF liste verilir.
- Ücretsiz PostgreSQL oluşturulduktan 30 gün sonra sona erer ve yedeklenmez; kalıcı kullanım için ücretli veritabanı gerekir.
- 15 dakika istek gelmeyen servis uyur; sonraki ilk açılış yaklaşık bir dakika sürer.

Kök dizindeki `Dockerfile` arayüzü derleyip API ile aynı servisten sunar; başka bir Docker barındırıcısında (Koyeb vb.)
aynı ortam değişkenleriyle çalışır.

## Belgeler

- Kullanım kılavuzları (ekran görüntülü): [`docs/kullanim-kilavuzlari/`](docs/kullanim-kilavuzlari/) — Dekanlık, Bölüm Başkanı, Öğretim Elemanı, Yardımcı, Sistem Admini
- Son kontrollerde yapılan düzeltmeler: [`docs/Duzeltme_Aciklamalari.pdf`](docs/Duzeltme_Aciklamalari.pdf)
- Yedekleme ve geri yükleme: [`docs/yedekleme-ve-geri-yukleme.md`](docs/yedekleme-ve-geri-yukleme.md)
- Proje kuralları (yönergeden türetilen iş kuralları): [`docs/proje-kurallari.md`](docs/proje-kurallari.md)
- Tanıtım videosu senaryosu ve teslim e-postası taslağı: [`docs/teslim/`](docs/teslim/)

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
