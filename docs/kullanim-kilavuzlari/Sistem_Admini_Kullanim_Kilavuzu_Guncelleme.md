# Sistem Admini Kullanım Kılavuzu: Güncelleme

Bu ek, `Sistem_Admini_Kullanim_Kilavuzu.pdf` belgesini tamamlar. İkisi çelişirse bu ek geçerlidir.

## İlk giriş turu

Şifrenizi belirleyip sisteme ilk kez girdiğinizde kısa bir tanıtım turu açılır. Tur, hesabınızın rolüne göre
gördüğünüz panelleri sırayla tanıtır: her adımda panelin nerede olduğu, orada ne yapıldığı ve nasıl yapıldığı yazar.
Adım bir menü öğesini anlatıyorsa (ör. Dekanlık Paneli) kutucuk o düğmenin hemen altında, onu gösteren bir okla açılır
ve düğme vurgulanır. Dar ekranda menü gizliyse kutucuk ekranın ortasında açılır.
Sistem Admini rolü için tur şunları kapsar: Sistem Yönetimi (yönetici hesapları, yapay zekâ ayarları, Bologna kaynağı, sistem bilgisi, hata kayıtları) ve İşlem Kayıtları. Birden çok rolünüz varsa her rolün adımları sırayla gösterilir.

**İleri** ve **Geri** düğmeleriyle adımlar arasında geçin; son adımda **Bitir** düğmesi çıkar.
Turu kapatmak için sağ üstteki X düğmesine ya da Esc tuşuna basın. Pencerenin altındaki **Bir daha gösterme**
kutusunu işaretleyip turu kapatırsanız tercihiniz hesabınıza kaydedilir ve tur başka bir bilgisayarda da kendiliğinden
açılmaz. Kutuyu işaretlemeden kapatırsanız tur o tarayıcı sekmesinde bir daha açılmaz; bir sonraki girişte yeniden gösterilir.

Turu istediğiniz zaman sağ üstte adınıza basıp **Turu tekrar başlat** ile yeniden açabilirsiniz. Kutu kayıtlı
tercihinizle işaretli gelir; işareti kaldırıp kapatırsanız tur girişte yeniden açılmaya başlar.

Turun dışında ekranlardaki **(?)** simgelerine basarak o bölümde ne yapılacağını okuyabilirsiniz; panellerin sekmelerinde
içeriğin üstünde kısa bir ipucu satırı da bulunur.

## E-posta (SMTP) ayarı

Bölüm başkanlarının "Giriş bilgisi gönder" işlemi, SMTP tanımlıysa tek kullanımlık şifreleri e-postayla gönderir; tanımlı
değilse şifreleri başkana CSV/PDF liste olarak verir. SMTP ayarları yalnızca sunucu ortam değişkenlerinden okunur;
depoya veya veritabanına yazılmaz:

| Değişken | Açıklama |
| --- | --- |
| `Smtp__Host` | SMTP sunucusu (zorunlu) |
| `Smtp__Port` | Port (varsayılan 587) |
| `Smtp__Username`, `Smtp__Password` | Kimlik bilgileri (sunucu istiyorsa) |
| `Smtp__From` | Gönderen adresi (zorunlu) |
| `Smtp__FromName` | Gönderen adı (varsayılan "Sınav Değerlendirme Sistemi") |
| `Smtp__EnableSsl` | TLS/SSL (varsayılan açık) |
| `Smtp__LoginUrl` | E-postaya yazılacak giriş sayfası adresi (isteğe bağlı) |

**Sistem Bilgisi** sekmesindeki **E-posta (SMTP)** satırı durumu gösterir: "Yapılandırılmış" ise sunucu, gönderen ve SSL
bilgisi listelenir; kullanıcı adı ve şifre hiçbir zaman gösterilmez. Değişiklik için ortam değişkenlerini güncelleyip
uygulamayı yeniden başlatın.

**Gmail hesabıyla gönderim:** `Smtp__Host=smtp.gmail.com`, `Smtp__Port=587`, `Smtp__EnableSsl=true`; kullanıcı adı ve
gönderen Gmail adresidir. Gmail, SMTP'de hesabın normal şifresini kabul etmez: hesapta 2 adımlı doğrulamayı açıp
Google Hesabı → Güvenlik → **Uygulama şifreleri** bölümünden 16 haneli bir şifre üretin ve `Smtp__Password` olarak onu
girin. 465 portu desteklenmez; 587 kullanın. Gmail'in günlük gönderim sınırı vardır, toplu gönderimlerde bunu göz önünde
bulundurun.

**Gönderilen e-postanın metni:** Konu "Sınav Değerlendirme Sistemi – Giriş Bilgileriniz". Metin kişiye unvanı ve adıyla
hitap eder; kullanıcı adını (e-posta), tek kullanımlık şifreyi, son geçerlilik tarihini ve tanımlıysa giriş sayfası
adresini verir; ardından giriş adımlarını ve güvenlik uyarılarını sıralar. E-posta otomatik gönderilir ve yanıtlanmaz.

## Yapay Zekâ Ayarları: anahtar önceliği

**Yeni API anahtarı** alanı artık her zaman açıktır. Bu ekrandan kaydedilen anahtar önceliklidir; sunucuda
`Gemini__ApiKey` ortam değişkeni tanımlı olsa bile ekrandaki anahtar kullanılır. Böylece anahtarı sunucuya erişmeden
değiştirebilirsiniz. **Kayıtlı Anahtarı Sil** ile ekrandaki anahtarı silerseniz sistem, varsa ortam değişkenindeki anahtara
döner; o da yoksa yapay zekâ özellikleri kapanır ve sistem manuel modda çalışır. **Anahtar kaynağı** satırı hangi anahtarın
kullanıldığını gösterir. Yeni anahtarı kaydettikten sonra **Bağlantıyı Test Et** ile doğrulayın.

## Dekan ve bölüm başkanlarını getirme

**Yönetici Hesapları** sekmesindeki **Dekan ve Bölüm Başkanlarını Getir** düğmesi, Teknoloji Fakültesi dekanını ve bölüm
başkanlarını listeler. Bologna sitesi bu bilgiyi yayımlamadığı için kaynak, selcuk.edu.tr telefon rehberindeki görev
bilgisidir ("Dekan", "Bölüm Başkanı"; başkan yardımcıları ve anabilim dalı başkanları alınmaz). Hesabı olan dekan ve
başkanın adı ve e-postası görünür. Hesabı yoksa ad, unvan ve e-posta rehberden doldurulur ("Personel rehberinden
alındı"); rehberde yoksa ya da rehbere ulaşılamazsa elle girilir. **Hesap Aç** ile hesap geçici şifreyle açılır ve geçici şifre bir kez gösterilir: dekan Dekanlık rolüyle,
bölüm başkanı bölüme başkan atanarak açılır. Rehberde başkanı olan ama sistemde henüz bulunmayan bölüm de listelenir;
bu satırda hesap, Dekanlık bölümü Dekanlık Paneli → Bölümler sekmesinden ekledikten sonra açılabilir. Başkanı olan bir
bölüme ikinci başkan atanamaz; önce mevcut başkanın rolü Dekanlık Paneli'nden kaldırılmalıdır.

## Yönetici hesabı silme

Yönetici Hesapları tablosunda kendi hesabınız dışındaki her satırda **Sil** düğmesi vardır. Yalnızca yönetici hesapları (Dekanlık, Bölüm Başkanı, Sistem Admini) silinir; öğretim elemanı hesapları akademik birimde silinir.
Silme geri alınamaz; onay penceresinde **Tamam** dediğinizde hesap, rol atamaları ve şifre talepleriyle birlikte kalıcı olarak silinir. İşlem Kayıtları'nda "Kullanıcı silindi" olarak kişinin e-postasıyla kalır. Ders görevlendirmesi olan ya da Bologna aktarımı başlatmış hesaplar, geçmiş korunduğu için silinmez; bunları **Pasifleştir** ile kapatın. Kendi hesabınızı ve son etkin Sistem Admini hesabını silemezsiniz. Sistemdeki tek Dekanlık hesabını silebilir ya da Dekanlık rolünü alabilirsiniz; yeni Dekanlık hesabını bu ekrandan açarsınız (Dekanlık Paneli ve Bölüm Paneli son Dekanlık hesabını silmez).

## Personel numarası kaldırıldı

Selçuk Üniversitesi'nde personel numarası sistemi olmadığı için hesaplarda personel numarası alanı kaldırıldı. Hesap
açarken ve düzenlerken yalnızca unvan, ad soyad ve e-posta girilir; kişiyi e-posta adresi tanımlar (giriş zaten
e-postayla yapılır).

## Yapay zekâ hızı: varsayılan model ve yedek model

Yapay zekâ işlemleri (cevap anahtarı okuma, kazanım eşleme, iyileştirme önerileri) uzun sürüp "170 saniye içinde yanıt
vermedi" hatası veriyordu; neden, kullanılan modelin (gemini-3.8-flash) yoğunluk nedeniyle 50–90 saniyede yanıt vermesi ya da
"yoğun" (503) dönmesiydi. Varsayılan model artık **gemini-3.5-flash-lite** (ölçümde 1–2 saniye). Ayrıca ana model yoğunsa
ya da 60 saniye içinde yanıt vermezse istek aynı süre içinde otomatik olarak yedek modele (**gemini-3.1-flash-lite**) gönderilir;
İşlem Kayıtları'ndaki yapay zekâ kaydında yanıtı veren model görünür. Yapay Zekâ Ayarları'ndan başka bir model seçerseniz o
model ana model olur; yedek model yine devrededir.

## E-posta: Gmail API ile gönderim (canlı sistem)

Render'ın ücretsiz planı SMTP portlarını kapattığı için canlı sistemde e-posta Gmail API'siyle (HTTPS) gönderilir.
`Gmail__ClientId`, `Gmail__ClientSecret` ve `Gmail__RefreshToken` ortam değişkenleri tanımlıysa sistem SMTP yerine Gmail
API'yi kullanır; **Sistem Bilgisi → E-posta (Gmail API veya SMTP)** satırında "Yapılandırılmış" ve sunucu olarak
`gmail.googleapis.com (Gmail API, HTTPS)` görünür. E-postalar gönderen Gmail hesabının "Gönderilmiş" klasöründe de görünür.
Yenileme anahtarı iptal edilirse ya da süresi dolarsa e-posta gönderilemez ve şifreler listede gösterilir; bu durumda yeni
bir yenileme anahtarı alınıp Render'da güncellenir.

