CREATE OR ALTER VIEW staj.vBasvuruOzet AS
SELECT e.Id AS EvrakId,e.OgrenciId,COALESCE(JSON_VALUE(b.ProfilJson,'$.adSoyad'),k.AdSoyad) AS AdSoyad,
    COALESCE(JSON_VALUE(b.ProfilJson,'$.ogrenciNo'),k.OgrenciNo) AS OgrenciNo,e.DosyaYolu,
    CASE WHEN CHARINDEX('.',REVERSE(e.DosyaYolu))>1 THEN LOWER(RIGHT(e.DosyaYolu,CHARINDEX('.',REVERSE(e.DosyaYolu))-1)) END AS Format,
    e.GoogleFormUrl,e.YuklemeZamani,b.Teslim,b.Yil,b.Donem,b.OncekiEvrakId,b.ArsivZamani,COALESCE(b.Durum,e.Statu) AS Durum,
    b.OgrenciTeyitDurumu,b.OgrenciTeyitZamani,b.OgrenciTeyitNotu,b.RedNedeni,b.RedZamani,b.ReddedenAdminId,
    CONVERT(bit,CASE WHEN b.EvrakId IS NULL THEN 0 ELSE 1 END) AS FinalKaydi,r.RaporId,r.HesaplananGun,r.OnerilenTeslim,
    (SELECT COUNT(*) FROM staj.Bulgular x WHERE x.RaporId=r.RaporId AND x.Seviye='HATA') AS HataSayisi
FROM dbo.Evraklar e JOIN dbo.Kullanicilar k ON k.Id=e.OgrenciId LEFT JOIN staj.Basvurular b ON b.EvrakId=e.Id
LEFT JOIN staj.Raporlar r ON r.EvrakId=e.Id;
GO
CREATE OR ALTER VIEW staj.vTamamlananlar AS
SELECT * FROM staj.vBasvuruOzet WHERE FinalKaydi=1 AND Durum=N'Tamamlandı' AND ArsivZamani IS NULL;
GO
CREATE OR ALTER PROCEDURE staj.AdminListe @AdminId int,@Durum nvarchar(30)=NULL,@OgrenciNo nvarchar(40)=NULL,
    @Yil smallint=NULL,@Donem nvarchar(8)=NULL,@Format varchar(5)=NULL,@IlkTeslim date=NULL,@SonTeslim date=NULL,@ArsivDahil bit=0 AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@AdminId AND Discriminator=N'Admin' AND HesapKilitliMi=0) THROW 51050,N'Yönetici gerekir.',1;
    SELECT * FROM staj.vBasvuruOzet WHERE (@ArsivDahil=1 OR ArsivZamani IS NULL) AND (@Durum IS NULL OR Durum=@Durum)
       AND (@OgrenciNo IS NULL OR OgrenciNo=@OgrenciNo) AND (@Yil IS NULL OR Yil=@Yil) AND (@Donem IS NULL OR Donem=@Donem)
       AND (@Format IS NULL OR Format=@Format) AND (@IlkTeslim IS NULL OR Teslim>=@IlkTeslim) AND (@SonTeslim IS NULL OR Teslim<=@SonTeslim)
    ORDER BY EvrakId DESC;
END;
GO
CREATE OR ALTER PROCEDURE staj.OgrenciBasvurulari @OgrenciId int AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@OgrenciId AND Discriminator=N'Ogrenci' AND HesapKilitliMi=0)
        THROW 51052,N'Etkin öğrenci hesabı gerekir.',1;
    SELECT * FROM staj.vBasvuruOzet WHERE OgrenciId=@OgrenciId AND ArsivZamani IS NULL ORDER BY EvrakId DESC;
    SELECT COUNT(*) AS OkunmamisBildirimSayisi FROM staj.Bildirimler WHERE OgrenciId=@OgrenciId AND OkunduMu=0;
END;
GO
CREATE OR ALTER PROCEDURE staj.RaporGoster @AktorId int,@EvrakId int AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @admin bit;
    SELECT @admin=CASE WHEN Discriminator=N'Admin' THEN 1 ELSE 0 END FROM dbo.Kullanicilar WHERE Id=@AktorId AND HesapKilitliMi=0;
    IF @admin IS NULL OR NOT EXISTS(SELECT 1 FROM staj.vBasvuruOzet WHERE EvrakId=@EvrakId AND (@admin=1 OR (OgrenciId=@AktorId AND ArsivZamani IS NULL)))
        THROW 51051,N'Bu rapora erişim yetkisi yok.',1;
    SELECT * FROM staj.vBasvuruOzet WHERE EvrakId=@EvrakId;
    SELECT x.Seviye,x.Kod,x.Alan,x.Aciklama FROM staj.Bulgular x JOIN staj.Raporlar r ON r.RaporId=x.RaporId WHERE r.EvrakId=@EvrakId ORDER BY x.Id;
    SELECT d.Kategori,d.Alan,d.SistemDegeri,d.BelgeDegeri,d.EslesiyorMu FROM staj.EslesmeDetaylari d JOIN staj.Raporlar r ON r.RaporId=d.RaporId WHERE r.EvrakId=@EvrakId ORDER BY d.Id;
    IF @admin=1 SELECT Ham,Alanlar,EkBulgular,Olusturma FROM staj.Raporlar WHERE EvrakId=@EvrakId;
END;
GO
CREATE ROLE staj_ogrenci AUTHORIZATION dbo;
CREATE ROLE staj_yonetici AUTHORIZATION dbo;
CREATE ROLE staj_isleyici AUTHORIZATION dbo;
GRANT EXECUTE ON staj.BasvuruKaydet TO staj_ogrenci;
GRANT EXECUTE ON staj.OgrenciBasvurulari TO staj_ogrenci;
GRANT EXECUTE ON staj.RaporGoster TO staj_ogrenci,staj_yonetici;
GRANT EXECUTE ON staj.ProfilleriAktar TO staj_yonetici;
GRANT EXECUTE ON staj.AdminListe TO staj_yonetici;
GRANT EXECUTE ON staj.Ek17Iste TO staj_yonetici;
GRANT EXECUTE ON staj.YoneticiIslemi TO staj_yonetici;
GRANT EXECUTE ON staj.BelirsizIsUzlastir TO staj_yonetici;
GRANT EXECUTE ON staj.IncelemeyiBaslat TO staj_isleyici;
GRANT EXECUTE ON staj.OcrKaydet TO staj_isleyici;
GRANT EXECUTE ON staj.IsAl TO staj_isleyici;
GRANT EXECUTE ON staj.IsSonuc TO staj_isleyici;
GO
