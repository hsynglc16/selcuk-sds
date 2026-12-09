# Yedekleme, Veri Kurtarma ve İşlem Geri Alma

Yönerge §6: "yedekleme, veri kurtarma ve işlem geri alma mekanizmaları bulunur."

## 1. Otomatik yedek (Docker)

`docker compose up -d` komutu `backup` servisini de başlatır.
- Varsayılan olarak 24 saatte bir `pg_dump -Fc` alır ve `./backups/selcuk_sds_<tarih>.dump` dosyasına yazar.
- 14 günden eski yedekleri siler.
- Aralığı ve saklama süresini değiştirmek için `.env` dosyasına şu satırları ekleyin: `BACKUP_INTERVAL_HOURS=6`, `BACKUP_KEEP_DAYS=30`.
- Yalnızca yedek servisini başlatmak için: `docker compose up -d backup`.
- Son yedekleri görmek için: `docker logs selcuk-sds-backup`.

## 2. Elle yedek (geliştirme)

```powershell
./scripts/backup.ps1
```

## 3. Geri yükleme

> Geri yükleme mevcut veritabanının **üzerine yazar**. Önce o anki durumun yedeğini alın (`./scripts/backup.ps1`).

```powershell
# 1) Backend'i durdurun (dotnet run penceresini kapatın veya: docker compose stop backend)
# 2) Yedeği konteynere kopyalayın
docker cp backups/selcuk_sds_20261209_030000.dump selcuk-sds-postgres:/tmp/restore.dump
# 3) Geri yükleyin (--clean: mevcut nesneleri silip yeniden oluşturur)
docker exec selcuk-sds-postgres pg_restore -U sds -d selcuk_sds --clean --if-exists /tmp/restore.dump
# 4) Backend'i yeniden başlatın; bekleyen migration varsa otomatik uygulanır.
```

Yedeğin okunabildiğini doğrulamak için: `docker exec -i selcuk-sds-postgres pg_restore -l < backups/<dosya>.dump`.

## 4. İşlem geri alma (uygulama içi)

- **Not değişiklikleri:** Her değişiklik eski/yeni değer, kullanıcı, tarih ve gerekçeyle `ScoreChanges` tablosuna yazılır.
  - Sınav sihirbazı → Puanlar → "Değişiklik geçmişi" panelinden son değişiklik, gerekçe yazılarak geri alınır.
  - Geri alma işlemi de kayda geçer.
- **Bologna güncellemeleri:** Öğrenme çıktıları sürümlenir. Eski sürüm silinmez; eski dönemler eski sürüme bağlı kalır.
- **Denetim kaydı:** Kritik işlemler yalnızca ekleme yapılan `AuditLogs` tablosunda tutulur (Denetim Kayıtları sayfası).
- **Hata kaydı:** Sunucu hataları `ErrorLogs` tablosuna yazılır. Dekanlık bunları Denetim Kayıtları → Sistem Kayıtları → Hata kayıtları bölümünden izler.
