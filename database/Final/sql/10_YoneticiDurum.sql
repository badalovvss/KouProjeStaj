CREATE OR ALTER PROCEDURE staj.YoneticiDurumGuncelle
    @AdminId int,
    @EvrakId int,
    @YeniDurum nvarchar(20),
    @Aciklama nvarchar(500) = NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;

    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id = @AdminId AND Discriminator = N'Admin' AND HesapKilitliMi = 0)
        THROW 51070, N'Etkin yönetici hesabı gerekir.', 1;

    IF @YeniDurum NOT IN (N'İnceleniyor', N'Hatalı / Eksik', N'Onaylandı')
        THROW 51071, N'Yönetici doğrudan yalnızca İnceleniyor, Hatalı / Eksik veya Onaylandı durumuna alabilir.', 1;

    BEGIN TRAN;

    DECLARE @ogrenciId int, @mevcutDurum nvarchar(20), @raporVar bit;
    SELECT @ogrenciId = e.OgrenciId,
           @mevcutDurum = b.Durum,
           @raporVar = CASE WHEN EXISTS(SELECT 1 FROM staj.Raporlar r WHERE r.EvrakId = b.EvrakId) THEN 1 ELSE 0 END
    FROM staj.Basvurular b WITH(UPDLOCK, HOLDLOCK)
    JOIN dbo.Evraklar e ON e.Id = b.EvrakId
    WHERE b.EvrakId = @EvrakId AND b.ArsivZamani IS NULL;

    IF @mevcutDurum IS NULL
        THROW 51072, N'Güncellenecek etkin başvuru kaydı bulunamadı.', 1;

    IF @mevcutDurum = N'Tamamlandı'
        THROW 51073, N'Tamamlandı statüsündeki belge kilitlidir; doğrudan değiştirilemez.', 1;

    IF @YeniDurum = N'Onaylandı' AND @raporVar = 0
        THROW 51074, N'Onaylandı statüsü için önce OCR inceleme raporu oluşturulmalıdır.', 1;

    -- Önce staj.Basvurular, ardından dbo.Evraklar güncellenir (TR_Evrak_Final 51003 uyumu)
    UPDATE staj.Basvurular
    SET Durum = @YeniDurum,
        OgrenciTeyitDurumu = CASE WHEN @YeniDurum = N'Onaylandı' THEN 'BEKLIYOR' ELSE 'GEREKMIYOR' END
    WHERE EvrakId = @EvrakId;

    UPDATE dbo.Evraklar
    SET Statu = @YeniDurum
    WHERE Id = @EvrakId;

    INSERT INTO staj.Gecmis (EvrakId, Olay, AktorId, Neden)
    VALUES (@EvrakId, CONCAT(N'Yönetici durumu güncelledi: ', @YeniDurum), @AdminId, NULLIF(TRIM(@Aciklama), N''));

    IF @YeniDurum = N'Onaylandı'
        INSERT INTO staj.Bildirimler (OgrenciId, EvrakId, Tur, Baslik, Mesaj)
        VALUES (@ogrenciId, @EvrakId, 'ESLESME_TEYIT_BEKLIYOR', N'Belgeniz onaylandı, teyit bekleniyor',
                N'Yönetici incelemesi tamamlandı. Lütfen Ek-16 eşleşme bilgilerini kontrol edip teyit ediniz.');

    COMMIT;
END;
GO
GRANT EXECUTE ON staj.YoneticiDurumGuncelle TO staj_yonetici;
GO