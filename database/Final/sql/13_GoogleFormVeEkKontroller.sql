CREATE OR ALTER TRIGGER dbo.TR_Evrak_Final ON dbo.Evraklar AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.Kullanicilar k ON k.Id = i.OgrenciId WHERE k.Discriminator <> N'Ogrenci')
        THROW 51002, N'Evrak sahibi öğrenci olmalıdır.', 1;

    IF TRY_CONVERT(int, SESSION_CONTEXT(N'GoogleFormGuncelle')) = 1
        RETURN;

    IF EXISTS(SELECT 1 FROM inserted i JOIN deleted d ON d.Id = i.Id JOIN staj.Basvurular b ON b.EvrakId = i.Id
              WHERE i.Statu IS NULL OR i.Statu COLLATE Latin1_General_100_BIN2 <> b.Durum COLLATE Latin1_General_100_BIN2
                 OR EXISTS(SELECT i.OgrenciId, i.DosyaYolu COLLATE Latin1_General_100_BIN2, i.GoogleFormUrl COLLATE Latin1_General_100_BIN2, i.YuklemeZamani
                           EXCEPT SELECT d.OgrenciId, d.DosyaYolu COLLATE Latin1_General_100_BIN2, d.GoogleFormUrl COLLATE Latin1_General_100_BIN2, d.YuklemeZamani))
        THROW 51003, N'Final kaydını değiştirmek için ilgili yordamı kullanın.', 1;

    IF EXISTS(SELECT 1 FROM inserted i WHERE i.Statu = N'Tamamlandı' AND NOT EXISTS(SELECT 1 FROM staj.Basvurular b WHERE b.EvrakId = i.Id))
        THROW 51004, N'Tamamlamak için doğrulanmış OCR raporu ve öğrenci teyidi gerekir.', 1;
END;
GO

CREATE OR ALTER PROCEDURE staj.GoogleFormGuncelle
    @OgrenciId int,
    @EvrakId int,
    @GoogleFormUrl nvarchar(2048)
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;

    DECLARE @mevcutStatu nvarchar(20);
    SELECT @mevcutStatu = Statu
    FROM dbo.Evraklar
    WHERE Id = @EvrakId AND OgrenciId = @OgrenciId;

    IF @mevcutStatu IS NULL
        THROW 51090, N'Bu belge size ait değil veya sistemde bulunamadı.', 1;

    IF @mevcutStatu = N'Tamamlandı'
        THROW 51091, N'Tamamlandı statüsündeki başvurular kilitlidir; Google Form bağlantısı değiştirilemez.', 1;

    DECLARE @temizUrl nvarchar(2048) = ISNULL(TRIM(@GoogleFormUrl), N'');
    IF @temizUrl <> N'' AND staj.FormUygun(@temizUrl) = 0
        THROW 51024, N'Geçerli Google Form bağlantısı gerekir.', 1;

    BEGIN TRAN;

    EXEC sys.sp_set_session_context @key = N'GoogleFormGuncelle', @value = 1;

    UPDATE dbo.Evraklar
    SET GoogleFormUrl = @temizUrl
    WHERE Id = @EvrakId AND OgrenciId = @OgrenciId;

    EXEC sys.sp_set_session_context @key = N'GoogleFormGuncelle', @value = 0;

    IF EXISTS(SELECT 1 FROM staj.Basvurular WHERE EvrakId = @EvrakId)
    BEGIN
        INSERT INTO staj.Gecmis (EvrakId, Olay, AktorId, Neden)
        VALUES (
            @EvrakId,
            N'Google Form bağlantısı güncellendi',
            @OgrenciId,
            NULLIF(@temizUrl, N'')
        );
    END

    COMMIT;
END;
GO

IF DATABASE_PRINCIPAL_ID('staj_ogrenci') IS NOT NULL
    GRANT EXECUTE ON staj.GoogleFormGuncelle TO staj_ogrenci;
GO