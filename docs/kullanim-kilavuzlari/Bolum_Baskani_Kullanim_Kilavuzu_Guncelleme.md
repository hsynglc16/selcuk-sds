# Bölüm Başkanı Kullanım Kılavuzu: Güncelleme

Bu ek, `Bolum_Baskani_Kullanim_Kilavuzu.pdf` belgesini tamamlar. İkisi çelişirse bu ek geçerlidir.

## İlk giriş turu

Şifrenizi belirleyip sisteme ilk kez girdiğinizde kısa bir tanıtım turu açılır. Tur, hesabınızın rolüne göre
gördüğünüz panelleri sırayla tanıtır: her adımda panelin nerede olduğu, orada ne yapıldığı ve nasıl yapıldığı yazar.
Adım bir menü öğesini anlatıyorsa (ör. Dekanlık Paneli) kutucuk o düğmenin hemen altında, onu gösteren bir okla açılır
ve düğme vurgulanır. Dar ekranda menü gizliyse kutucuk ekranın ortasında açılır.
Bölüm Başkanı rolü için tur şunları kapsar: Bölüm Paneli (kullanıcılar, şifre talepleri, katalog dersler), ders açılışları ve gönderilen raporlar, ders de veriyorsanız görünüm seçimi ile Derslerim ve İşlem Kayıtları. Birden çok rolünüz varsa her rolün adımları sırayla gösterilir.

**İleri** ve **Geri** düğmeleriyle adımlar arasında geçin; son adımda **Bitir** düğmesi çıkar.
Turu kapatmak için sağ üstteki X düğmesine ya da Esc tuşuna basın. Pencerenin altındaki **Bir daha gösterme**
kutusunu işaretleyip turu kapatırsanız tercihiniz hesabınıza kaydedilir ve tur başka bir bilgisayarda da kendiliğinden
açılmaz. Kutuyu işaretlemeden kapatırsanız tur o tarayıcı sekmesinde bir daha açılmaz; bir sonraki girişte yeniden gösterilir.

Turu istediğiniz zaman sağ üstte adınıza basıp **Turu tekrar başlat** ile yeniden açabilirsiniz. Kutu kayıtlı
tercihinizle işaretli gelir; işareti kaldırıp kapatırsanız tur girişte yeniden açılmaya başlar.

Turun dışında ekranlardaki **(?)** simgelerine basarak o bölümde ne yapılacağını okuyabilirsiniz; panellerin sekmelerinde
içeriğin üstünde kısa bir ipucu satırı da bulunur.

## Toplu giriş bilgisi gönderme

Personele tek tek geçici şifre vermek yerine birden çok kişiye aynı anda giriş bilgisi gönderebilirsiniz.

1. **Bölüm Paneli → Kullanıcılar** sekmesini açın.
2. Satır başındaki kutularla kişileri seçin. Başlıktaki kutu görünen tüm personeli seçer; **Şifre değişikliği
   bekleyenleri seç** henüz şifresini belirlememiş olanları seçer. Pasif hesaplar, kendi hesabınız, Dekanlık ve başkan
   hesapları ile Dekanlık'ın açtığı başkan adayları seçilemez; bu hesapları Dekanlık yönetir.
3. **Giriş bilgisi gönder (N)** düğmesine basın. Açılan pencere ne olacağını söyler; **Gönder** ile onaylayın.

Her kişiye **48 saat geçerli, yalnızca bir girişte kullanılabilen** bir şifre üretilir ve kişinin önceki şifresi geçersiz
olur. Kişi bu şifreyle girdiğinde yeni şifresini belirlemeden başka sayfaya geçemez; bu ekranda mevcut şifre sorulmaz.

- **E-posta sunucusu (SMTP) tanımlıysa** şifre kişinin sistemde kayıtlı e-posta adresine gider.
- **SMTP tanımlı değilse** şifreler size liste olarak verilir. Pencereyi kapatmadan **CSV indir** (Excel'de açılır) ya da
  **Yazdır / PDF** ile kaydedin ve kişilere güvenli yoldan iletin. Şifreler yalnızca bu pencerede bir kez gösterilir.
- SMTP tanımlı olsa da e-postası **doğrulanmamış** kişilerin (Bologna'dan açılıp personel rehberinde bulunamayan, adresi
  sistemce uydurulmuş hesaplar) ve e-postası gönderilemeyenlerin şifresi listeye düşer. Bu kişilerin adresini düzeltin ya
  da **E-postaları Personel Rehberinden Güncelle** ile güncelleyin. Bu özellikten önce Bologna'dan açılmış tüm hesaplar da
  doğrulanmamış sayılır; rehber güncellemesi adresini doğruladığı kişilerin işaretini kaldırır, rehberde bulunamayanların
  şifresi listeye düşmeye devam eder.

Her verilen şifre, başarısız e-posta, tek kullanımlık şifreyle giriş ve şifrenin belirlenmesi İşlem Kayıtları'na yazılır;
şifrenin kendisi hiçbir kayda yazılmaz.

## Zorunlu şifre değişimi

Geçici veya tek kullanımlık şifreyle giriş yaptığınızda sistem sizi **Şifre Değiştir** ekranına götürür ve yeni şifrenizi
belirlemeden başka hiçbir sayfaya geçemezsiniz. Bu zorunlu ekranda **mevcut şifre sorulmaz**: yalnızca **Yeni Şifre** ve
**Yeni Şifre (Tekrar)** alanlarını doldurursunuz. Yeni şifre en az 8 karakter olmalı, harf ve rakam içermeli ve geçici
şifreyle aynı olmamalıdır. Menüden açılan normal **Şifre Değiştir** ekranı ise mevcut şifrenizi sormaya devam eder.

## Raporlarda imza alanı

Sistemdeki tüm raporların PDF ve yazdırma görünümünün son sayfasında, içeriğin bitiminde bölünmeden tek sayfada kalan bir
**imza alanı** bulunur: imzalayanın görevi, **unvanı, adı soyadı**, boş bir **Tarih** satırı ve boş bir **İmza** alanı. Çıktı
alındıktan sonra elle imzalanır. Word olarak indirilen raporlarda da aynı alan vardır; Excel çıktılarında yoktur.

- **Ders raporları** (sınav, dönem sonu, öğrenci raporu) dersin sorumlu öğretim elemanının adıyla çıkar.
- **Bölüm Değerlendirme Raporu** bölümün görevdeki **Bölüm Başkanı** adıyla çıkar. Başkanlık boşsa ad satırı elle
  doldurulmak üzere boş bırakılır.

Ders ekibindeki öğretim elemanlarının sınav analizinden açtığı **öğrenci raporu** (optik formlu, tek öğrencilik rapor)
öğretim elemanı kılavuzunda anlatılmıştır; siz de bölümünüzdeki bir dersin sınav analizinden aynı raporu açabilirsiniz.

## Sınav raporunda öğrenci kimlikleri

Sınav Başarı Analiz Raporu sayfasındaki **Öğrenci puanları** bölümünde **Öğrenci kimliklerini gizle** kutusu bulunur.
Kutu işaretliyken (varsayılan) liste anonimdir: öğrenciler puan sırasına göre "Öğrenci 1, Öğrenci 2…" diye görünür.
Kutunun işaretini kaldırırsanız liste sıra, öğrenci numarası, ad soyad ve puan sütunlarıyla yenilenir.
**PDF olarak kaydet / Yazdır**, **Word indir** ve **Excel indir** çıktıları ekranda seçili olan listeyle alınır; kimlikli
dosyanın adı `_Kimlikli` ile biter. Kimlikli liste kişisel veri içerir; yalnızca yetkili kişilerle paylaşın. Sayfayı
yeniden açtığınızda kutu yine işaretli (anonim) gelir.

## Kullanıcı silme

Bölüm Paneli'ndeki kullanıcı listesinde, kendi bölümünüzün kullanıcıları için **Sil** düğmesi vardır. Bölüm başkanı, başkan adayı ve Dekanlık hesaplarını Dekanlık Paneli veya Sistem Admini siler.
Silme geri alınamaz; onay penceresinde **Tamam** dediğinizde hesap, rol atamaları ve şifre talepleriyle birlikte kalıcı olarak silinir. İşlem Kayıtları'nda "Kullanıcı silindi" olarak kişinin e-postasıyla kalır. Ders görevlendirmesi olan ya da Bologna aktarımı başlatmış hesaplar, geçmiş korunduğu için silinmez; bunları **Pasifleştir** ile kapatın. Kendi hesabınızı ve sistemdeki son etkin Dekanlık hesabını silemezsiniz.
