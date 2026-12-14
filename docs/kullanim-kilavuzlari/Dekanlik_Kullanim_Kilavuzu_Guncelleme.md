# Dekanlık Kullanım Kılavuzu: Güncelleme

Bu ek, `Dekanlik_Kullanim_Kilavuzu.pdf` belgesini tamamlar. İkisi çelişirse bu ek geçerlidir.

## İlk giriş turu

Şifrenizi belirleyip sisteme ilk kez girdiğinizde kısa bir tanıtım turu açılır. Tur, hesabınızın rolüne göre
gördüğünüz panelleri sırayla tanıtır: her adımda panelin nerede olduğu, orada ne yapıldığı ve nasıl yapıldığı yazar.
Adım bir menü öğesini anlatıyorsa (ör. Dekanlık Paneli) kutucuk o düğmenin hemen altında, onu gösteren bir okla açılır
ve düğme vurgulanır. Dar ekranda menü gizliyse kutucuk ekranın ortasında açılır.
Dekanlık rolü için tur şunları kapsar: Dekanlık Paneli (dönemler, bölümler, kurumsal roller, not politikası, optik form şablonu), Kurumsal Hesaplar, Şifre Talepleri, Gönderilen Raporlar ve İşlem Kayıtları. Birden çok rolünüz varsa her rolün adımları sırayla gösterilir.

**İleri** ve **Geri** düğmeleriyle adımlar arasında geçin; son adımda **Bitir** düğmesi çıkar.
Turu kapatmak için sağ üstteki X düğmesine ya da Esc tuşuna basın. Pencerenin altındaki **Bir daha gösterme**
kutusunu işaretleyip turu kapatırsanız tercihiniz hesabınıza kaydedilir ve tur başka bir bilgisayarda da kendiliğinden
açılmaz. Kutuyu işaretlemeden kapatırsanız tur o tarayıcı sekmesinde bir daha açılmaz; bir sonraki girişte yeniden gösterilir.

Turu istediğiniz zaman sağ üstte adınıza basıp **Turu tekrar başlat** ile yeniden açabilirsiniz. Kutu kayıtlı
tercihinizle işaretli gelir; işareti kaldırıp kapatırsanız tur girişte yeniden açılmaya başlar.

Turun dışında ekranlardaki **(?)** simgelerine basarak o bölümde ne yapılacağını okuyabilirsiniz; panellerin sekmelerinde
içeriğin üstünde kısa bir ipucu satırı da bulunur.

## Bölüm Paneli erişimi: değişikliğin özeti

Dekanlık hesabı **Bölüm Paneli'ne erişemez**. Bölüm kadrosu, bölüm şifre talepleri, ders kataloğu,
Bologna aktarımı, Bologna'dan dönem kurulumu ve ders açılışı yalnızca o bölümün **Bölüm Başkanı**'nın
işidir.

- Üst menüde "Bölüm Paneli" bağlantısı görünmez.
- Bölüm Paneli adresi (`/department...`) tarayıcıya yazılırsa Dekanlık Paneli açılır.
- Bölüm Paneli'nin kullandığı API uç noktaları Dekanlık hesabına "Bu işlem için yetkiniz yok." (403) yanıtı döner.
- Aynı kişi hem Dekanlık hem bir bölümün başkanıysa, yalnızca başkanı olduğu bölüm için Bölüm Paneli'ni kullanır.

Dekanlık'ın önceden Bölüm Paneli'nde yaptığı işler Dekanlık Paneli'ne taşındı. Dekanlık Paneli sekmeleri:
Dönemler, Bölümler, Kurumsal Roller, **Kurumsal Hesaplar**, **Şifre Talepleri**, Not Politikası, Optik Form Şablonu
ve Gönderilen Raporlar.

## Kurumsal Hesaplar (yeni sekme)

Bu sekmede Dekanlık'ın yönettiği hesaplar listelenir:

- Dekanlık hesapları,
- bölüm başkanı hesapları,
- Dekanlık'ın açtığı başkan adayları (başkanlık rolü henüz verilmemiş olsa da),
- kadro bölümü olmayan hesaplar.

Sistem Admini hesapları bu listede yer almaz; onları Sistem Admini yönetir. Diğer personeli kadro bölümünün başkanı
Bölüm Paneli'nden yönetir. Tablodaki "Rol" sütunu hesabın türünü gösterir: Dekanlık, Bölüm Başkanı (bölüm adı),
"Başkan adayı (rol verilmedi)" veya "Rol yok". Üstteki arama kutusu ad, e-posta veya personel numarasıyla süzer.

### Başkan adayına hesap açma

1. **Başkan Adayına Hesap Aç** düğmesine basın.
2. Personel No, Unvan, Ad Soyad, E-posta ve Kadro Bölümü alanlarını doldurun.
3. "Başkan olarak ata" listesinden bir bölüm seçerseniz, aday hesap açıldığı anda o bölümün başkanı olur.
   Aktif başkanı olan bölümler listede seçilemez. "Şimdi atama" seçilirse yalnızca hesap açılır; aday bu listede
   "Başkan adayı (rol verilmedi)" olarak kalır, başkanlık rolü daha sonra **Kurumsal Roller** sekmesinden verilir.
4. **Hesap Aç** düğmesine basın. 72 saat geçerli, tek kullanımlık geçici şifre bir kez gösterilir; kopyalayıp
   adaya iletin. Aday ilk girişte şifresini değiştirmek zorundadır.

### Hesap işlemleri

Her satırda şu işlemler vardır:

- **Düzenle**: personel no, unvan, ad soyad, e-posta ve kadro bölümü. Kadro bölümü boş bırakılabilir
  ("Kadro bölümü yok"); Dekanlık hesaplarında genellikle boştur.
- **Geçici Şifre**: talep beklemeden yeni geçici şifre üretir; mevcut şifre geçersiz olur. Süresi dolan bir başkan
  adayına da buradan yeni geçici şifre verilir.
- **Pasifleştir / Aktifleştir**: pasif hesap sisteme giremez. Kendi hesabınızı pasifleştiremezsiniz; sistemde en az bir
  aktif Dekanlık yetkilisi kalmalıdır.

Rolü olmayan bir hesaba kadro bölümü verilirse hesap bu listeden çıkar ve o bölümün başkanı tarafından yönetilir.
Başkanlık ve Dekanlık rolünün verilmesi ve kaldırılması **Kurumsal Roller** sekmesindedir. Bölüm başkanları kurumsal
hesapları Bölüm Paneli'nden yönetemez.

## Şifre Talepleri (yeni sekme)

Giriş ekranındaki "Şifremi Unuttum" bağlantısıyla oluşturulan talepler iki kuyruğa ayrılır:

| Talep sahibi | Talebi işleyen |
| --- | --- |
| Bölüm başkanı, Dekanlık hesabı veya başkan adayı | Dekanlık (Dekanlık Paneli → Şifre Talepleri) |
| Kadro bölümü olmayan hesap (ör. Sistem Admini) | Dekanlık (Dekanlık Paneli → Şifre Talepleri) |
| Diğer personel | Kadro bölümünün başkanı (Bölüm Paneli → Şifre Talepleri) |

1. Sekmede **Bekleyenler**, **Onaylananlar** ve **Reddedilenler** arasında geçiş yapın.
2. Bekleyen talep için **Onayla ve geçici şifre üret** düğmesine basın. Geçici şifre bir kez gösterilir; kişiye iletin.
3. Talep sahibine ulaşamıyorsanız veya talep şüpheliyse **Reddet** düğmesine basın.

İşlenmiş taleplerde işleyen kişi ve işlem zamanı görünür. Onay ve ret işlemleri işlem kayıtlarına yazılır.

## Gönderilen Raporlar: bölüm raporu

Bölüm raporu bağlantısı önceden Bölüm Paneli'ndeydi. Artık **Gönderilen Raporlar** sekmesinin üstünde bulunur:
bölümü ve dönemi seçip **Bölüm raporu (PDF / Word / Excel)** bağlantısına basın.

## Ders ekibi

Dekanlık ders sayfalarını ve ekibini görüntüler, ancak sorumlu veya yardımcı öğretim elemanı atayamaz ve
kaldıramaz. Ders açma ve ekip atama bölüm başkanının işidir.

## Yeni hata mesajları

| Ekranda görülen mesaj | Ne anlama gelir / ne yapmalı |
| --- | --- |
| Bu bölümün zaten aktif bir başkanı var. Hesabı başkan atamadan açın; atamayı mevcut başkanın rolünü kaldırdıktan sonra Kurumsal Roller'den yapın. | Seçtiğiniz bölümün başkanı var. Hesabı "Şimdi atama" ile açın, sonra Kurumsal Roller'den önce eski başkanın rolünü kaldırın, ardından yeni başkanı atayın. |
| Kurumsal hesap bulunamadı. | Hesap artık Dekanlık'ın yönettiği hesaplardan değil (ör. rolsüz hesaba kadro bölümü verildi) ya da bir Sistem Admini hesabı. Sayfayı yenileyin. |
| Bu talep kullanıcının bölüm başkanı tarafından işlenir. | Talep sahibi sıradan bir personel; talebi kadro bölümünün başkanı işler. |

## Bilinen kısıt

Aktif başkanı olmayan bir bölümde (ör. yeni açılan veya başkanı kaldırılan bölüm) Bölüm Paneli işlerini kimse
yapamaz: personel hesapları, personelin şifre talepleri, ders kataloğu, Bologna aktarımı ve ders açılışı bekler.
Bu yüzden bölüm açıldığında veya başkan değiştiğinde **Kurumsal Roller**'den hemen yeni başkan atayın.

## Zorunlu şifre değişimi

Geçici veya tek kullanımlık şifreyle giriş yaptığınızda sistem sizi **Şifre Değiştir** ekranına götürür ve yeni şifrenizi
belirlemeden başka hiçbir sayfaya geçemezsiniz. Bu zorunlu ekranda **mevcut şifre sorulmaz**: yalnızca **Yeni Şifre** ve
**Yeni Şifre (Tekrar)** alanlarını doldurursunuz. Yeni şifre en az 8 karakter olmalı, harf ve rakam içermeli ve geçici
şifreyle aynı olmamalıdır. Menüden açılan normal **Şifre Değiştir** ekranı ise mevcut şifrenizi sormaya devam eder.

## Raporlarda imza alanı

Sistemdeki tüm raporların PDF ve yazdırma görünümünün son sayfasında, içeriğin bitiminde bölünmeden tek sayfada kalan bir
**imza alanı** bulunur: imzalayanın görevi, **unvanı, adı soyadı**, boş bir **Tarih** satırı ve boş bir **İmza** alanı. Çıktı
alındıktan sonra elle imzalanır. Word olarak indirilen raporlarda da aynı alan vardır; Excel çıktılarında yoktur.

- **Fakülte Değerlendirme Raporu** görevdeki **Dekanlık** hesaplarının unvan ve adlarıyla çıkar (birden fazla hesap varsa
  her biri için ayrı alan). Unvanı ve adı doğru görünmesi için Kurumsal Hesaplar'daki kayıtları güncel tutun.
- **Bölüm Değerlendirme Raporu** bölümün görevdeki Bölüm Başkanı adıyla, ders raporları dersin sorumlu öğretim elemanı
  adıyla çıkar. Görev boşsa ad satırı elle doldurulmak üzere boş bırakılır.

## Sınav raporunda öğrenci kimlikleri

Sınav Başarı Analiz Raporu sayfasındaki **Öğrenci puanları** bölümünde **Öğrenci kimliklerini gizle** kutusu bulunur.
Kutu işaretliyken (varsayılan) liste anonimdir: öğrenciler puan sırasına göre "Öğrenci 1, Öğrenci 2…" diye görünür.
Kutunun işaretini kaldırırsanız liste sıra, öğrenci numarası, ad soyad ve puan sütunlarıyla yenilenir.
**PDF olarak kaydet / Yazdır**, **Word indir** ve **Excel indir** çıktıları ekranda seçili olan listeyle alınır; kimlikli
dosyanın adı `_Kimlikli` ile biter. Kimlikli liste kişisel veri içerir; yalnızca yetkili kişilerle paylaşın. Sayfayı
yeniden açtığınızda kutu yine işaretli (anonim) gelir.

## Kullanıcı silme

Kurumsal Hesaplar sekmesinde her hesabın yanında **Sil** düğmesi vardır (yanlış açılmış başkan adayı hesabı gibi).
Silme geri alınamaz; onay penceresinde **Tamam** dediğinizde hesap, rol atamaları ve şifre talepleriyle birlikte kalıcı olarak silinir. İşlem Kayıtları'nda "Kullanıcı silindi" olarak kişinin e-postasıyla kalır. Ders görevlendirmesi olan ya da Bologna aktarımı başlatmış hesaplar, geçmiş korunduğu için silinmez; bunları **Pasifleştir** ile kapatın. Kendi hesabınızı ve sistemdeki son etkin Dekanlık hesabını silemezsiniz.
