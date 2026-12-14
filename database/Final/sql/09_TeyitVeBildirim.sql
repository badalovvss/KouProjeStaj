-- Öğrenci belge eşleşme teyidi, yönetici reddi ve öğrenci bildirim yordamları
CREATE OR ALTER PROCEDURE staj.EslesmeGetir @OgrenciId int,@EvrakId int AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@OgrenciId AND Discriminator=N'Ogrenci' AND HesapKilitliMi=0)
        THROW 51060,N'Etkin öğrenci hesabı gerekir.',1;
    IF NOT EXISTS(SELECT 1 FROM staj.vBasvuruOzet WHERE EvrakId=@EvrakId AND OgrenciId=@OgrenciId AND ArsivZamani IS NULL)
        THROW 51061,N'Bu evrağın eşleşme bilgisine erişim yetkisi yok.',1;
    SELECT EvrakId,Durum,OgrenciTeyitDurumu,OgrenciTeyitZamani,OgrenciTeyitNotu,HesaplananGun,OnerilenTeslim,HataSayisi
    FROM staj.vBasvuruOzet WHERE EvrakId=@EvrakId;
    SELECT d.Kategori,d.Alan,d.SistemDegeri,d.BelgeDegeri,d.EslesiyorMu
    FROM staj.EslesmeDetaylari d JOIN staj.Raporlar r ON r.RaporId=d.RaporId
    WHERE r.EvrakId=@EvrakId ORDER BY d.Id;
END;
GO
CREATE OR ALTER PROCEDURE staj.EslesmeTeyitEt @OgrenciId int,@EvrakId int,@OnayliyorMu bit,@Not nvarchar(500)=NULL AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @OnayliyorMu IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@OgrenciId AND Discriminator=N'Ogrenci' AND HesapKilitliMi=0)
        THROW 51062,N'Etkin öğrenci hesabı ve teyit kararı gerekir.',1;
    BEGIN TRAN;
    DECLARE @durum nvarchar(20),@teyit varchar(16),@profil nvarchar(max),@maske tinyint,@rapor int,@alanlar nvarchar(max),@gun decimal(5,1);
    SELECT @durum=b.Durum,@teyit=b.OgrenciTeyitDurumu,@profil=b.ProfilJson,@maske=b.HaftaMaskesi,
           @rapor=r.RaporId,@alanlar=r.Alanlar,@gun=r.HesaplananGun
    FROM staj.Basvurular b WITH(UPDLOCK,HOLDLOCK)
    JOIN dbo.Evraklar e ON e.Id=b.EvrakId
    LEFT JOIN staj.Raporlar r ON r.EvrakId=b.EvrakId
    WHERE b.EvrakId=@EvrakId AND e.OgrenciId=@OgrenciId AND b.ArsivZamani IS NULL;
    IF @durum IS NULL THROW 51063,N'Teyit edilecek etkin başvuru bulunamadı.',1;
    IF @durum<>N'Onaylandı' OR @teyit<>'BEKLIYOR' OR @rapor IS NULL
        THROW 51064,N'Yalnız OCR onayından geçmiş ve teyit bekleyen belge teyit edilebilir.',1;
    DECLARE @temizNot nvarchar(500)=NULLIF(TRIM(@Not),N'');
    UPDATE staj.Bildirimler SET OkunduMu=1,OkunmaZamani=COALESCE(OkunmaZamani,SYSUTCDATETIME())
    WHERE OgrenciId=@OgrenciId AND EvrakId=@EvrakId AND OkunduMu=0 AND Tur='ESLESME_TEYIT_BEKLIYOR';
    IF @OnayliyorMu=1
    BEGIN
        UPDATE staj.Basvurular SET OgrenciTeyitDurumu='TEYIT_EDILDI',OgrenciTeyitZamani=SYSUTCDATETIME(),
            OgrenciTeyitNotu=@temizNot,Durum=N'Tamamlandı'
        WHERE EvrakId=@EvrakId;
        UPDATE dbo.Evraklar SET Statu=N'Tamamlandı' WHERE Id=@EvrakId;
        INSERT staj.Gecmis(EvrakId,Olay,AktorId,Neden) VALUES(@EvrakId,N'Öğrenci eşleşmeyi teyit etti',@OgrenciId,@temizNot);
        INSERT staj.Gecmis(EvrakId,Olay,AktorId) VALUES(@EvrakId,N'Tamamlandı',@OgrenciId);
        DECLARE @veri nvarchar(max)=(SELECT e.Id AS evrakId,e.GoogleFormUrl AS formUrl,JSON_QUERY(@profil) AS ogrenci,
            JSON_QUERY(@alanlar,'$.isveren') AS isveren,JSON_QUERY(@alanlar,'$.staj') AS staj,@maske AS haftaMaskesi,@gun AS hesaplananGun,@rapor AS raporId
            FROM dbo.Evraklar e WHERE e.Id=@EvrakId FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
        IF NOT EXISTS(SELECT 1 FROM staj.TeslimIsleri WHERE EvrakId=@EvrakId AND Tur='GOOGLE_FORM')
            INSERT staj.TeslimIsleri(EvrakId,Tur,Veri) VALUES(@EvrakId,'GOOGLE_FORM',@veri);
        INSERT staj.Bildirimler(OgrenciId,EvrakId,Tur,Baslik,Mesaj)
        VALUES(@OgrenciId,@EvrakId,'TAMAMLANDI',N'Başvurunuz tamamlandı',
               N'Belge eşleşmesini teyit ettiniz. Başvurunuz Tamamlandı statüsüne geçti ve Google Form aktarımı sıraya alındı.');
    END
    ELSE
    BEGIN
        UPDATE staj.Basvurular SET OgrenciTeyitDurumu='ITIRAZ_EDILDI',OgrenciTeyitZamani=SYSUTCDATETIME(),
            OgrenciTeyitNotu=@temizNot,Durum=N'Hatalı / Eksik'
        WHERE EvrakId=@EvrakId;
        UPDATE dbo.Evraklar SET Statu=N'Hatalı / Eksik' WHERE Id=@EvrakId;
        INSERT staj.Gecmis(EvrakId,Olay,AktorId,Neden)
        VALUES(@EvrakId,N'Öğrenci eşleşmeyi reddetti',@OgrenciId,COALESCE(@temizNot,N'Öğrenci belge eşleşmesini onaylamadı.'));
    END;
    COMMIT;
END;
GO
CREATE OR ALTER PROCEDURE staj.YoneticiReddet @AdminId int,@EvrakId int,@RedNedeni nvarchar(500) AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF NULLIF(TRIM(@RedNedeni),N'') IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@AdminId AND Discriminator=N'Admin' AND HesapKilitliMi=0)
        THROW 51065,N'Etkin yönetici hesabı ve ret gerekçesi gerekir.',1;
    BEGIN TRAN;
    DECLARE @ogrenciId int,@durum nvarchar(20);
    SELECT @ogrenciId=e.OgrenciId,@durum=b.Durum
    FROM staj.Basvurular b WITH(UPDLOCK,HOLDLOCK) JOIN dbo.Evraklar e ON e.Id=b.EvrakId
    WHERE b.EvrakId=@EvrakId AND b.ArsivZamani IS NULL;
    IF @ogrenciId IS NULL THROW 51066,N'Reddedilecek etkin başvuru bulunamadı.',1;
    IF @durum=N'Reddedildi' THROW 51067,N'Başvuru zaten reddedilmiş.',1;
    IF EXISTS(SELECT 1 FROM staj.TeslimIsleri WITH(UPDLOCK,HOLDLOCK) WHERE EvrakId=@EvrakId AND Durum IN('CALISIYOR','BELIRSIZ'))
        THROW 51049,N'Önce dış sistemdeki işin sonucunu doğrulayın.',1;
    UPDATE staj.TeslimIsleri SET Durum='IPTAL',Bilgi=N'Yönetici evrakı reddetti.' WHERE EvrakId=@EvrakId AND Durum='BEKLIYOR';
    DECLARE @temizNeden nvarchar(500)=TRIM(@RedNedeni);
    UPDATE staj.Basvurular SET Durum=N'Reddedildi',RedNedeni=@temizNeden,RedZamani=SYSUTCDATETIME(),ReddedenAdminId=@AdminId
    WHERE EvrakId=@EvrakId;
    UPDATE dbo.Evraklar SET Statu=N'Reddedildi' WHERE Id=@EvrakId;
    INSERT staj.Gecmis(EvrakId,Olay,AktorId,Neden) VALUES(@EvrakId,N'Yönetici reddetti',@AdminId,@temizNeden);
    INSERT staj.Bildirimler(OgrenciId,EvrakId,Tur,Baslik,Mesaj)
    VALUES(@ogrenciId,@EvrakId,'EVRAK_REDDEDILDI',N'Evrağınız yönetici tarafından reddedildi',
           CONCAT(N'Evrağınız yönetici tarafından reddedildi. Gerekçe: ',@temizNeden,N' Lütfen evrağınızı kontrol edip güncelleyiniz.'));
    COMMIT;
END;
GO
CREATE OR ALTER PROCEDURE staj.BildirimleriListele @OgrenciId int,@SadeceOkunmamis bit=0 AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@OgrenciId AND Discriminator=N'Ogrenci' AND HesapKilitliMi=0)
        THROW 51068,N'Etkin öğrenci hesabı gerekir.',1;
    SELECT n.BildirimId,n.EvrakId,b.Durum AS EvrakDurumu,n.Tur,n.Baslik,n.Mesaj,n.OkunduMu,n.OkunmaZamani,n.Olusturma
    FROM staj.Bildirimler n LEFT JOIN staj.Basvurular b ON b.EvrakId=n.EvrakId
    WHERE n.OgrenciId=@OgrenciId AND (@SadeceOkunmamis=0 OR n.OkunduMu=0)
    ORDER BY n.BildirimId DESC;
END;
GO
CREATE OR ALTER PROCEDURE staj.BildirimOkunduIsaretle @OgrenciId int,@BildirimId bigint=NULL AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@OgrenciId AND Discriminator=N'Ogrenci' AND HesapKilitliMi=0)
        THROW 51069,N'Etkin öğrenci hesabı gerekir.',1;
    UPDATE staj.Bildirimler SET OkunduMu=1,OkunmaZamani=COALESCE(OkunmaZamani,SYSUTCDATETIME())
    WHERE OgrenciId=@OgrenciId AND OkunduMu=0 AND (@BildirimId IS NULL OR BildirimId=@BildirimId);
END;
GO
GRANT EXECUTE ON staj.EslesmeGetir TO staj_ogrenci;
GRANT EXECUTE ON staj.EslesmeTeyitEt TO staj_ogrenci;
GRANT EXECUTE ON staj.BildirimleriListele TO staj_ogrenci;
GRANT EXECUTE ON staj.BildirimOkunduIsaretle TO staj_ogrenci;
GRANT EXECUTE ON staj.YoneticiReddet TO staj_yonetici;
GO
