# Dekanlık Kullanım Kılavuzu: Güncelleme (Bölüm Paneli erişimi)

Bu ek, `Dekanlik_Kullanim_Kilavuzu.pdf` belgesini tamamlar. İkisi çelişirse bu ek geçerlidir.

## Değişikliğin özeti

Dekanlık hesabı **Bölüm Paneli'ne erişemez**. Bölüm kadrosu, bölüm şifre talepleri, ders kataloğu,
Bologna aktarımı, Bologna'dan dönem kurulumu ve ders açılışı yalnızca o bölümün **Bölüm Başkanı**'nın
işidir.

- Üst menüde "Bölüm Paneli" bağlantısı görünmez.
- Bölüm Paneli adresi (`/department...`) tarayıcıya yazılırsa Dekanlık Paneli açılır.
- Bölüm Paneli'nin kullandığı API uç noktaları Dekanlık hesabına "Bu işlem için yetkiniz yok." (403) yanıtı döner.
- Aynı kişi hem Dekanlık hem bir bölümün başkanıysa, yalnızca başkanı olduğu bölüm için Bölüm Paneli'ni kullanır.

Dekanlık'ın önceden Bölüm Paneli'nde yaptığı işler Dekanlık Paneli'ne taşındı. Dekanlık Paneli sekmeleri:
Dönemler, Bölümler, Kurumsal Roller, **Başkan Hesapları**, **Şifre Talepleri**, Not Politikası, Optik Form Şablonu
ve Gönderilen Raporlar.

## Başkan Hesapları (yeni sekme)

Bu sekmede başkan adaylarına hesap açılır ve mevcut bölüm başkanlarının hesapları yönetilir.

1. **Başkan Adayına Hesap Aç** düğmesine basın.
2. Personel No, Unvan, Ad Soyad, E-posta ve Kadro Bölümü alanlarını doldurun.
3. "Başkan olarak ata" listesinden bir bölüm seçerseniz, aday hesap açıldığı anda o bölümün başkanı olur.
   Aktif başkanı olan bölümler listede seçilemez. "Şimdi atama" seçilirse yalnızca hesap açılır; başkanlık rolü
   daha sonra **Kurumsal Roller** sekmesinden verilir.
4. **Hesap Aç** düğmesine basın. 72 saat geçerli, tek kullanımlık geçici şifre bir kez gösterilir; kopyalayıp
   adaya iletin. Aday ilk girişte şifresini değiştirmek zorundadır.

Tabloda aktif bölüm başkanları ve başkanı oldukları bölüm listelenir. Her satırda şu işlemler vardır:

- **Düzenle**: personel no, unvan, ad soyad, e-posta ve kadro bölümü.
- **Geçici Şifre**: talep beklemeden yeni geçici şifre üretir; mevcut şifre geçersiz olur.
- **Pasifleştir / Aktifleştir**: pasif hesap sisteme giremez. Kendi hesabınızı pasifleştiremezsiniz.

Başkanlık rolünün verilmesi ve kaldırılması **Kurumsal Roller** sekmesindedir. Başkan hesaplarını bölüm başkanları
Bölüm Paneli'nden yönetemez.

## Şifre Talepleri (yeni sekme)

Giriş ekranındaki "Şifremi Unuttum" bağlantısıyla oluşturulan talepler iki kuyruğa ayrılır:

| Talep sahibi | Talebi işleyen |
| --- | --- |
| Bölüm başkanı veya Dekanlık hesabı | Dekanlık (Dekanlık Paneli → Şifre Talepleri) |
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
| Bölüm başkanı hesabı bulunamadı. | İşlem yapılan hesabın aktif başkanlık rolü yok. Sayfayı yenileyin. |
| Bu talep kullanıcının bölüm başkanı tarafından işlenir. | Talep sahibi sıradan bir personel; talebi kadro bölümünün başkanı işler. |

## Bilinen kısıt

Aktif başkanı olmayan bir bölümde (ör. yeni açılan veya başkanı kaldırılan bölüm) Bölüm Paneli işlerini kimse
yapamaz: personel hesapları, personelin şifre talepleri, ders kataloğu, Bologna aktarımı ve ders açılışı bekler.
Bu yüzden bölüm açıldığında veya başkan değiştiğinde **Kurumsal Roller**'den hemen yeni başkan atayın.
