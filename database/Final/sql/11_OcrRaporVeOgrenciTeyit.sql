CREATE OR ALTER PROCEDURE staj.RaporVeEslesmeGetir
    @EvrakId int
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Evrak ve Öğrenci Profil Bilgileri
    SELECT
        e.Id AS EvrakId,
        e.OgrenciId,
        e.DosyaYolu,
        e.GoogleFormUrl,
        e.Statu AS EvrakStatu,
        k.AdSoyad,
        k.Eposta,
        k.OgrenciNo,
        k.TcKimlik,
        k.Bolum,
        p.Uyruk,
        CONVERT(varchar(10), p.Dogum, 23) AS DogumTarihi,
        p.Telefon,
        p.Mahalle,
        p.CaddeSokak,
        p.BinaNo,
        p.DaireNo,
        p.Ilce,
        p.Il,
        p.TeslimYili,
        p.OncekiGun,
        p.Saglik
    FROM dbo.Evraklar e
    JOIN dbo.Kullanicilar k ON k.Id = e.OgrenciId
    LEFT JOIN staj.Profiller p ON p.OgrenciId = e.OgrenciId
    WHERE e.Id = @EvrakId;

    -- 2. Başvuru Kaydı (staj.Basvurular gerçek sütunları)
    SELECT TOP 1
        b.EvrakId,
        b.Yil,
        b.Donem,
        CONVERT(varchar(10), b.Teslim, 23) AS TeslimTarihi,
        CONVERT(varchar(10), b.Baslangic, 23) AS BaslangicTarihi,
        CONVERT(varchar(10), b.Bitis, 23) AS BitisTarihi,
        b.HaftaMaskesi,
        b.Durum,
        b.OgrenciTeyitDurumu,
        b.OgrenciTeyitNotu,
        b.RedNedeni
    FROM staj.Basvurular b
    WHERE b.EvrakId = @EvrakId AND b.ArsivZamani IS NULL;

    -- 3. OCR İnceleme Raporu (staj.Raporlar)
    SELECT TOP 1
        r.RaporId,
        r.EvrakId,
        r.Ham,
        r.Alanlar,
        r.EkBulgular,
        r.HesaplananGun,
        CONVERT(varchar(10), r.OnerilenTeslim, 23) AS OnerilenTeslim,
        r.Olusturma
    FROM staj.Raporlar r
    WHERE r.EvrakId = @EvrakId
    ORDER BY r.RaporId DESC;

    -- 4. Doğrulama Bulguları (staj.Bulgular)
    SELECT
        x.Seviye,
        x.Kod,
        x.Alan,
        x.Aciklama
    FROM staj.Bulgular x
    JOIN staj.Raporlar r ON r.RaporId = x.RaporId
    WHERE r.EvrakId = @EvrakId
    ORDER BY x.Id;

    -- 5. Alan Eşleşme Detayları (staj.EslesmeDetaylari)
    SELECT
        d.Kategori,
        d.Alan,
        d.SistemDegeri,
        d.BelgeDegeri,
        d.EslesiyorMu
    FROM staj.EslesmeDetaylari d
    JOIN staj.Raporlar r ON r.RaporId = d.RaporId
    WHERE r.EvrakId = @EvrakId
    ORDER BY d.Id;

    -- 6. İşlem Geçmişi (staj.Gecmis)
    SELECT TOP 25
        g.Olay,
        g.Neden,
        g.Zaman
    FROM staj.Gecmis g
    WHERE g.EvrakId = @EvrakId
    ORDER BY g.Id DESC;
END;
GO

IF DATABASE_PRINCIPAL_ID('staj_ogrenci') IS NOT NULL
    GRANT EXECUTE ON staj.RaporVeEslesmeGetir TO staj_ogrenci;
IF DATABASE_PRINCIPAL_ID('staj_yonetici') IS NOT NULL
    GRANT EXECUTE ON staj.RaporVeEslesmeGetir TO staj_yonetici;
GO