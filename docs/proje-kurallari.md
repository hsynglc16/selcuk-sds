# Selçuk Üniversitesi Sınav Değerlendirme Sistemi (SDS) — Proje Kuralları

> Kapsam: Selçuk Üniversitesi **Teknoloji Fakültesi**. Ana kaynak: `Sinav_Basarisi_Analiz_Degerlendirme_Sistemi_Yonerge.docx`.
> Ayrıntılı tasarım: `docs/superpowers/specs/2026-12-08-sds-v2-system-design.md`.

## Zorunlu Teknoloji Yığını (Asla Değiştirme)
- **Backend:** ASP.NET Core 8 Web API (C#), Entity Framework Core 8, PostgreSQL (`Npgsql`), JWT Bearer Authentication, `ClosedXML` (.xlsx okuma/yazma), `BCrypt.Net-Next`.
- **Frontend:** React 18 + TypeScript, Vite, Tailwind CSS, TanStack Query (React Query v5), React Router v6, Lucide React, Recharts, Axios.
- **DevOps & Test:** Docker, `docker-compose.yml`, Nginx, GitHub Actions CI, `xUnit` (Backend), `Vitest` (Frontend).
- Bu listenin dışında kütüphane, servis veya araç **kullanılmaz**.

## Değişmez İş Kuralları
1. **Roller (birleşebilir):**
   - Kurumsal roller:
     - **Dekanlık** (fakülte): dönemleri açar/kapatır/arşivler, bölümleri tanımlar, bölüm başkanı atar. Not politikası, optik form şablonu ve varsayılan sınav ağırlıklarını belirler. Fakülte raporlarını ve denetim kayıtlarını izler. Ayrı bir "Sistem Yöneticisi" rolü yoktur; ilk Dekanlık hesabı seed ile oluşturulur.
     - **Bölüm Başkanı** (bölüm): bölüm derslerini yönetir, ders açar, derslere bir veya birden fazla sorumlu öğretim elemanı atar. Bölümündeki hesapları ve şifre sıfırlama taleplerini yönetir.
   - Ders atamaları (ders + dönem bazında):
     - **Sorumlu Öğretim Elemanı:** sınav, puanlama, eşleştirme ve rapor işlemlerini yapar; dersine yardımcı atar veya yetkisini kaldırır.
     - **Yardımcı Öğretim Elemanı:** atandığı ders ve dönemde sorumluyla aynı sınav, puanlama, eşleştirme ve rapor işlemlerini yapar. Başka yardımcı atayamaz, bölüm ve fakülte ayarlarını değiştiremez.
   - Bir kişi aynı anda birden fazla role veya atamaya sahip olabilir. Örneğin bölüm başkanı aynı zamanda bir dersin sorumlusu olabilir.
   - Her kullanıcının tek bir kadro bölümü vardır. Ders ataması fakülte içinden serbesttir.
   - Herkes yalnızca yetkili olduğu ders ve bölümlere erişir. Dekanlık ve bölüm başkanı kendi kapsamındaki dersleri yalnızca **okuyabilir**; not girebilmeleri için o derse ayrıca atanmış olmaları gerekir.
2. **Şifre kuralları:**
   - Şifreler yalnızca BCrypt hash'i olarak saklanır. **Tahmin edilebilir varsayılan şifre kullanılmaz.**
   - Yeni hesap açılışında ve onaylanan şifre sıfırlamada kriptografik olarak rastgele, **tek kullanımlık geçici şifre** üretilir. Bu şifre işlemi yapan yetkiliye yalnızca bir kez gösterilir ve 72 saat geçerlidir.
   - Geçici şifreyle giriş yapan kullanıcı (`MustChangePassword = true`), şifresini değiştirmeden hiçbir sayfaya erişemez.
   - Şifre sıfırlama talebi, kullanıcının kadro bölümünün başkanına düşer; Dekanlık da işleyebilir.
3. **Dönemler:** Akademik yıl + Güz/Bahar/Yaz. Yaşam döngüsü yalnızca ileri yönde ilerler: `Taslak → Aktif → Kapalı → Arşiv`.
   - Taslak: sınav girilemez.
   - Kapalı: salt okunur; yalnızca sorumlu öğretim elemanı gerekçeli not düzeltmesi yapabilir.
   - Arşiv: tamamen değişmez.
4. **Sürümleme:**
   - Not politikası, optik şablonlar, Bologna öğrenme çıktıları ve cevap anahtarları sürümlenir.
   - Değişiklik yeni bir sürüm olarak eklenir, kesinleşmiş geçmiş sonuçlar kendiliğinden değişmez.
   - Arşivdeki dönemler yeni ayarlardan etkilenmez.
5. **Optik form:**
   - Alan konumları koda sabitlenmez; veritabanındaki şablondan okunur. Yeni şablon kod değişikliği gerektirmeden tanımlanır.
   - Optik kayıtlar öğrenci numarası ve kitapçık türüne göre eşleştirilir; boş ve çift işaretler işlenir.
   - Şüpheli eşleşmeler kullanıcı onayı olmadan birleştirilmez.
6. **Değerlendirme planı:**
   - Sınav bileşenleri (ara sınav, final, bütünleme, proje, ödev, uygulama, kısa sınav) ve ağırlıkları ders bazında ayarlanabilir; varsayılan ağırlıklar not politikasından gelir. Ağırlıkların toplamı %100 olmalıdır.
   - Bütünleme, tanımlandığı bileşenin (genellikle final) yerine öğrencinin lehine geçer: `Max(Final, Bütünleme)`.
   - Dönem değerlendirmesi, plandaki zorunlu bileşenler tamamlanınca açılır. Tek finalli ve proje ağırlıklı dersler de desteklenir.
   - Harf notları `AA, BA, BB, CB, CC, DC, FF` şemasına ve politikadaki aralıklara göre hesaplanır.
7. **Denetim kaydı:**
   - Kritik işlemler, rol ve yardımcı atamaları ile not değişiklikleri yalnızca ekleme yapılan bir denetim kaydına yazılır.
   - Not değişikliği kayıtları eski/yeni değer, kullanıcı, tarih ve gerekçe içerir.
8. **Yapay zekâ:**
   - Yalnızca öneri yapar; notları kendiliğinden değiştirmez, nihai karar öğretim elemanınındır.
   - Kullanılan model ve sürümü kaydedilir.
   - Yapay zekâya gönderilen veriler kimliksizleştirilir.
9. **KVKK:**
   - Öğrenci verileri yalnızca yetkili kapsamda gösterilir.
   - Toplu raporlarda öğrenci kimlikleri gizlenir.
   - Loglara öğrenci adı veya notu yazılmaz.
   - Testlerde sentetik veri kullanılır.
