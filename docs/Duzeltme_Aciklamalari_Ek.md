# Düzeltme Açıklamaları: Ek madde

Bu ek, `Duzeltme_Aciklamalari.pdf` belgesindeki tabloya eklenen maddedir.

| Madde | Tespit edilen eksiklik | Yapılan düzeltme | Son durum |
| --- | --- | --- | --- |
| Dekanlık'ın Bölüm Paneli erişimi | Dekanlık, Bölüm Paneli'ni açıp tüm bölümlerin kadrosunu, şifre taleplerini, ders kataloğunu, Bologna aktarımını ve ders açılışlarını yönetebiliyordu. Bölüm başkanı, kendi bölümündeki bir Dekanlık hesabına geçici şifre verebiliyordu. | Bölüm Paneli işleri yetki matrisinde (AccessRules) yalnızca bölüm başkanına bağlandı. Dekanlık'ta menü bağlantısı gizlendi; adres yazılırsa Dekanlık Paneli'ne yönlendiriliyor. Dekanlık Paneli'ne "Başkan Hesapları" (başkan adayına hesap açma ve isteğe bağlı başkan atama, başkan hesabını düzenleme, geçici şifre, pasifleştirme) ve "Şifre Talepleri" (başkan, Dekanlık ve kadro bölümü olmayan hesapların talepleri) sekmeleri eklendi. Bölüm raporu bağlantısı Gönderilen Raporlar sekmesine taşındı. Bölüm başkanı artık başka bir kurumsal rol sahibinin hesabını yönetemiyor. | Dekanlık, Bölüm Paneli uç noktalarına 403 alıyor; Bölüm Başkanı'nın erişimi değişmedi. Doğrulama: 674 backend (xUnit) ve 222 frontend (Vitest) testi başarılı; frontend derlemesi başarılı. |
