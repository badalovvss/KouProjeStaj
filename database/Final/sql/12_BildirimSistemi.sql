IF COL_LENGTH('staj.Bildirimler', 'HedefRol') IS NULL
BEGIN
    ALTER TABLE staj.Bildirimler
    ADD HedefRol varchar(20) NOT NULL CONSTRAINT DF_Bildirimler_HedefRol DEFAULT 'ROLE_STUDENT';
END
GO

CREATE OR ALTER PROCEDURE staj.BildirimleriGetir
    @KullaniciId int,
    @Rol varchar(20)
AS
BEGIN
    SET NOCOUNT ON;

    IF @Rol = 'ROLE_ADMIN'
    BEGIN
        SELECT
            b.BildirimId AS Id,
            b.OgrenciId,
            b.EvrakId,
            b.Tur,
            b.Baslik,
            b.Mesaj,
            b.OkunduMu,
            CONVERT(varchar(16), b.Olusturma, 120) AS OlusturmaTarihi,
            k.AdSoyad AS OgrenciAdSoyad,
            k.OgrenciNo
        FROM staj.Bildirimler b
        LEFT JOIN dbo.Kullanicilar k ON k.Id = b.OgrenciId
        WHERE b.HedefRol = 'ROLE_ADMIN'
        ORDER BY b.OkunduMu ASC, b.BildirimId DESC;
    END
    ELSE
    BEGIN
        SELECT
            b.BildirimId AS Id,
            b.OgrenciId,
            b.EvrakId,
            b.Tur,
            b.Baslik,
            b.Mesaj,
            b.OkunduMu,
            CONVERT(varchar(16), b.Olusturma, 120) AS OlusturmaTarihi,
            k.AdSoyad AS OgrenciAdSoyad,
            k.OgrenciNo
        FROM staj.Bildirimler b
        LEFT JOIN dbo.Kullanicilar k ON k.Id = b.OgrenciId
        WHERE b.OgrenciId = @KullaniciId
          AND ISNULL(b.HedefRol, 'ROLE_STUDENT') = 'ROLE_STUDENT'
        ORDER BY b.OkunduMu ASC, b.BildirimId DESC;
    END
END;
GO

CREATE OR ALTER PROCEDURE staj.BildirimOkunduIsaretle
    @KullaniciId int,
    @Rol varchar(20),
    @BildirimId bigint = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Rol = 'ROLE_ADMIN'
    BEGIN
        UPDATE staj.Bildirimler
        SET OkunduMu = 1,
            OkunmaZamani = COALESCE(OkunmaZamani, SYSUTCDATETIME())
        WHERE HedefRol = 'ROLE_ADMIN'
          AND OkunduMu = 0
          AND (@BildirimId IS NULL OR BildirimId = @BildirimId);
    END
    ELSE
    BEGIN
        UPDATE staj.Bildirimler
        SET OkunduMu = 1,
            OkunmaZamani = COALESCE(OkunmaZamani, SYSUTCDATETIME())
        WHERE OgrenciId = @KullaniciId
          AND ISNULL(HedefRol, 'ROLE_STUDENT') = 'ROLE_STUDENT'
          AND OkunduMu = 0
          AND (@BildirimId IS NULL OR BildirimId = @BildirimId);
    END
END;
GO

CREATE OR ALTER PROCEDURE staj.OgrenciTeyitKaydet
    @OgrenciId int,
    @EvrakId int,
    @OnaylandiMi bit,
    @Aciklama nvarchar(500) = NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;

    BEGIN TRAN;

    EXEC staj.EslesmeTeyitEt
        @OgrenciId = @OgrenciId,
        @EvrakId = @EvrakId,
        @OnayliyorMu = @OnaylandiMi,
        @Not = @Aciklama;

    IF @OnaylandiMi = 1
    BEGIN
        INSERT INTO staj.Bildirimler (OgrenciId, EvrakId, Tur, Baslik, Mesaj, HedefRol)
        VALUES (
            @OgrenciId,
            @EvrakId,
            'TAMAMLANDI',
            N'Öğrenci eşleşme teyidi tamamlandı',
            N'Öğrenci EK-16 bilgilerini onayladı ve başvuru Tamamlandı olarak kilitlendi.',
            'ROLE_ADMIN'
        );
    END
    ELSE
    BEGIN
        DECLARE @itirazNotu nvarchar(500) = COALESCE(NULLIF(TRIM(@Aciklama), N''), N'Öğrenci OCR eşleşme bilgilerinde uyumsuzluk bildirdi.');
        INSERT INTO staj.Bildirimler (OgrenciId, EvrakId, Tur, Baslik, Mesaj, HedefRol)
        VALUES (
            @OgrenciId,
            @EvrakId,
            'YONETICI_ISLEMI',
            N'Öğrenci eşleşme bilgilerine itiraz etti',
            @itirazNotu,
            'ROLE_ADMIN'
        );
    END

    COMMIT;
END;
GO

IF DATABASE_PRINCIPAL_ID('staj_ogrenci') IS NOT NULL
BEGIN
    GRANT EXECUTE ON staj.BildirimleriGetir TO staj_ogrenci;
    GRANT EXECUTE ON staj.BildirimOkunduIsaretle TO staj_ogrenci;
    GRANT EXECUTE ON staj.OgrenciTeyitKaydet TO staj_ogrenci;
END
IF DATABASE_PRINCIPAL_ID('staj_yonetici') IS NOT NULL
BEGIN
    GRANT EXECUTE ON staj.BildirimleriGetir TO staj_yonetici;
    GRANT EXECUTE ON staj.BildirimOkunduIsaretle TO staj_yonetici;
END
GO