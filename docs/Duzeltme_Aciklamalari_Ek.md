# Düzeltme Açıklamaları: Ek madde

Bu ek, `Duzeltme_Aciklamalari.pdf` belgesindeki tabloya eklenen maddedir.

| Madde | Tespit edilen eksiklik | Yapılan düzeltme | Son durum |
| --- | --- | --- | --- |
| Dekanlık'ın Bölüm Paneli erişimi | Dekanlık, Bölüm Paneli'ni açıp tüm bölümlerin kadrosunu, şifre taleplerini, ders kataloğunu, Bologna aktarımını ve ders açılışlarını yönetebiliyordu. Bölüm başkanı, kendi bölümündeki bir Dekanlık hesabına geçici şifre verebiliyordu. | Bölüm Paneli işleri yetki matrisinde (AccessRules) yalnızca bölüm başkanına bağlandı. Dekanlık'ta menü bağlantısı gizlendi; adres yazılırsa Dekanlık Paneli'ne yönlendiriliyor. Dekanlık Paneli'ne "Kurumsal Hesaplar" (başkan adayına hesap açma ve isteğe bağlı başkan atama; Dekanlık, başkan, başkan adayı ve kadro bölümü olmayan hesapları düzenleme, geçici şifre verme, pasifleştirme; Sistem Admini hesapları hariç) ve "Şifre Talepleri" (aynı hesapların talepleri) sekmeleri eklendi. Rol verilmeden açılan başkan adayları listede kalır. Bölüm raporu bağlantısı Gönderilen Raporlar sekmesine taşındı. Bölüm başkanı artık başka bir kurumsal rol sahibinin hesabını yönetemiyor. | Dekanlık, Bölüm Paneli uç noktalarına 403 alıyor; Bölüm Başkanı'nın erişimi değişmedi. Doğrulama: 675 backend (xUnit) ve 224 frontend (Vitest) testi başarılı; frontend derlemesi başarılı. |
