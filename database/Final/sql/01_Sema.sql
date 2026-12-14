CREATE SCHEMA staj AUTHORIZATION dbo;
GO
-- Geçmiş yüklemelerin gerçek zamanı bilinmediği için yalnız yeni evraklara tarih atanır.
ALTER TABLE dbo.Evraklar ADD YuklemeZamani datetime2(3) NULL;
ALTER TABLE dbo.Evraklar ADD CONSTRAINT DF_Evrak_Yukleme DEFAULT SYSUTCDATETIME() FOR YuklemeZamani;
IF EXISTS (SELECT 1 FROM dbo.Evraklar e LEFT JOIN dbo.Kullanicilar k ON k.Id=e.OgrenciId
           WHERE k.Id IS NULL OR k.Discriminator<>N'Ogrenci')
    THROW 51000,N'Vize verisinde öğrencisi bulunmayan evrak var. Sahiplik bilgisini kontrol edin.',1;
ALTER TABLE dbo.Evraklar WITH CHECK ADD CONSTRAINT FK_Evrak_Ogrenci FOREIGN KEY(OgrenciId) REFERENCES dbo.Kullanicilar(Id);
CREATE INDEX IX_Evrak_Ogrenci ON dbo.Evraklar(OgrenciId,Id);
IF EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Eposta IS NOT NULL GROUP BY TRIM(Eposta) COLLATE Latin1_General_100_CI_AS HAVING COUNT(*)>1)
    THROW 51001,N'Birden çok eski hesap aynı e-postayı kullanıyor. Geçiş için önce kimlikleri doğrulayın.',1;
ALTER TABLE dbo.Kullanicilar ADD CONSTRAINT CK_EpostaBoy CHECK (Eposta IS NULL OR LEN(TRIM(Eposta))<=254);
ALTER TABLE dbo.Kullanicilar ADD EpostaAnahtari AS (CONVERT(nvarchar(254),TRIM(Eposta)) COLLATE Latin1_General_100_CI_AS) PERSISTED;
CREATE UNIQUE INDEX UX_Kullanici_Eposta ON dbo.Kullanicilar(EpostaAnahtari) WHERE Eposta IS NOT NULL;
GO
CREATE TABLE staj.Profiller (
    OgrenciId int PRIMARY KEY REFERENCES dbo.Kullanicilar(Id), KullaniciAdi nvarchar(100) NOT NULL UNIQUE,
    Kimlik varchar(11) NOT NULL UNIQUE, OgrenciNo nvarchar(40) NOT NULL UNIQUE, Uyruk nvarchar(80) NOT NULL,
    Dogum date NOT NULL, Telefon varchar(17) NOT NULL, Mahalle nvarchar(120) NOT NULL, CaddeSokak nvarchar(120) NOT NULL,
    BinaNo nvarchar(16) NOT NULL, DaireNo nvarchar(16) NOT NULL, Ilce nvarchar(80) NOT NULL, Il nvarchar(80) NOT NULL,
    TeslimYili smallint NOT NULL CHECK(TeslimYili BETWEEN 1900 AND 9997), OncekiGun smallint NOT NULL CHECK(OncekiGun>=0),
    Saglik nvarchar(160) NOT NULL,
    CHECK(DATALENGTH(Kimlik)=11 AND Kimlik COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
        AND ((Uyruk='TC' AND LEFT(Kimlik,1)<>'0') OR (Uyruk<>N'TC' AND LEN(TRIM(Uyruk))>0 AND LEFT(Kimlik,2)='99'))),
    CHECK(DATALENGTH(Telefon)=17 AND Telefon COLLATE Latin1_General_100_BIN2 LIKE '+90 [0-9][0-9][0-9] [0-9][0-9][0-9] [0-9][0-9] [0-9][0-9]')
);
CREATE TABLE staj.Donemler (
    Yil smallint NOT NULL, Donem nvarchar(8) NOT NULL, IlkGun date NOT NULL, SonGun date NOT NULL, PRIMARY KEY(Yil,Donem),
    CHECK(Donem IN(N'Güz',N'Bahar',N'Yaz') AND SonGun>=IlkGun AND DATEDIFF(day,IlkGun,SonGun)<=365
    AND YEAR(IlkGun) BETWEEN Yil AND Yil+1 AND YEAR(SonGun) BETWEEN Yil AND Yil+1)
);
CREATE TABLE staj.TatilYillari (Yil smallint PRIMARY KEY);
CREATE TABLE staj.Tatiller (Tarih date PRIMARY KEY, Ad nvarchar(160) NOT NULL, Pay decimal(2,1) NOT NULL CHECK(Pay IN(0.5,1.0)));
CREATE TABLE staj.Basvurular (
    EvrakId int PRIMARY KEY REFERENCES dbo.Evraklar(Id), IstekId uniqueidentifier NOT NULL UNIQUE, OncekiEvrakId int NULL REFERENCES staj.Basvurular(EvrakId),
    Yil smallint NOT NULL, Donem nvarchar(8) NOT NULL, Teslim date NOT NULL, Baslangic date NOT NULL, Bitis date NOT NULL,
    HaftaMaskesi tinyint NOT NULL CHECK(HaftaMaskesi BETWEEN 1 AND 127),
    Durum nvarchar(20) NOT NULL CHECK(Durum IN(N'Yüklendi',N'İnceleniyor',N'Hatalı / Eksik',N'Reddedildi',N'Onaylandı',N'Tamamlandı')),
    OgrenciTeyitDurumu varchar(16) NOT NULL DEFAULT 'GEREKMIYOR' CHECK(OgrenciTeyitDurumu IN('GEREKMIYOR','BEKLIYOR','TEYIT_EDILDI','ITIRAZ_EDILDI')),
    OgrenciTeyitZamani datetime2(3) NULL, OgrenciTeyitNotu nvarchar(500) NULL,
    RedNedeni nvarchar(500) NULL, RedZamani datetime2(3) NULL, ReddedenAdminId int NULL REFERENCES dbo.Kullanicilar(Id),
    ProfilJson nvarchar(max) NOT NULL CHECK(ISJSON(ProfilJson)=1), ArsivZamani datetime2(3) NULL,
    CHECK(Baslangic BETWEEN '19000101' AND Bitis AND DATEDIFF(day,Baslangic,Bitis)<=365),
    CHECK(OncekiEvrakId IS NULL OR OncekiEvrakId<>EvrakId)
);
CREATE UNIQUE INDEX UX_Basvuru_Duzeltme ON staj.Basvurular(OncekiEvrakId) WHERE OncekiEvrakId IS NOT NULL;
CREATE INDEX IX_Basvuru_Liste ON staj.Basvurular(Durum,ArsivZamani,Teslim);
CREATE TABLE staj.Raporlar (
    RaporId int IDENTITY PRIMARY KEY, EvrakId int NOT NULL UNIQUE REFERENCES staj.Basvurular(EvrakId),
    IslemId uniqueidentifier NOT NULL UNIQUE, Ham nvarchar(max) NOT NULL, Alanlar nvarchar(max) NOT NULL CHECK(ISJSON(Alanlar)=1),
    EkBulgular nvarchar(max) NOT NULL CHECK(ISJSON(EkBulgular)=1), HesaplananGun decimal(5,1) NULL, OnerilenTeslim date NOT NULL,
    Olusturma datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME()
);
CREATE TABLE staj.Bulgular (
    Id int IDENTITY PRIMARY KEY, RaporId int NOT NULL REFERENCES staj.Raporlar(RaporId),
    Seviye varchar(6) NOT NULL CHECK(Seviye IN('HATA','UYARI')), Kod varchar(50) NOT NULL, Alan nvarchar(120) NOT NULL, Aciklama nvarchar(600) NOT NULL
);
CREATE INDEX IX_Bulgular_Rapor ON staj.Bulgular(RaporId,Seviye);
CREATE TABLE staj.EslesmeDetaylari (
    Id int IDENTITY PRIMARY KEY, RaporId int NOT NULL REFERENCES staj.Raporlar(RaporId),
    Kategori varchar(16) NOT NULL CHECK(Kategori IN('OGRENCI','STAJ')), Alan nvarchar(120) NOT NULL,
    SistemDegeri nvarchar(400) NULL, BelgeDegeri nvarchar(400) NULL, EslesiyorMu bit NOT NULL
);
CREATE INDEX IX_Eslesme_Rapor ON staj.EslesmeDetaylari(RaporId,Kategori);
CREATE TABLE staj.Bildirimler (
    BildirimId bigint IDENTITY PRIMARY KEY, OgrenciId int NOT NULL REFERENCES dbo.Kullanicilar(Id),
    EvrakId int NULL REFERENCES staj.Basvurular(EvrakId),
    Tur varchar(30) NOT NULL CHECK(Tur IN('EVRAK_REDDEDILDI','ESLESME_TEYIT_BEKLIYOR','HATALI_EKSIK','TAMAMLANDI','YONETICI_ISLEMI')),
    Baslik nvarchar(160) NOT NULL, Mesaj nvarchar(1000) NOT NULL,
    OkunduMu bit NOT NULL DEFAULT 0, OkunmaZamani datetime2(3) NULL,
    Olusturma datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME()
);
CREATE INDEX IX_Bildirim_Ogrenci ON staj.Bildirimler(OgrenciId,OkunduMu,BildirimId DESC);
CREATE TABLE staj.Gecmis (
    Id bigint IDENTITY PRIMARY KEY, EvrakId int NOT NULL REFERENCES staj.Basvurular(EvrakId), Olay nvarchar(40) NOT NULL,
    AktorId int NULL REFERENCES dbo.Kullanicilar(Id), Neden nvarchar(500) NULL, Zaman datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME()
);
CREATE TABLE staj.TeslimIsleri (
    IsId bigint IDENTITY PRIMARY KEY, EvrakId int NOT NULL REFERENCES staj.Basvurular(EvrakId),
    Tur varchar(12) NOT NULL CHECK(Tur IN('GOOGLE_FORM','EK17')), UNIQUE(EvrakId,Tur), Veri nvarchar(max) NOT NULL CHECK(ISJSON(Veri)=1),
    Durum varchar(12) NOT NULL DEFAULT 'BEKLIYOR' CHECK(Durum IN('BEKLIYOR','CALISIYOR','BASARILI','BELIRSIZ','IPTAL')),
    Bilet uniqueidentifier NULL, KiraSonu datetime2(3) NULL, Deneme int NOT NULL DEFAULT 0, Bilgi nvarchar(500) NULL,
    Olusturma datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(), Bitis datetime2(3) NULL
);
CREATE INDEX IX_Teslim_Sira ON staj.TeslimIsleri(Tur,Durum,IsId);
GO
CREATE OR ALTER FUNCTION staj.FormUygun(@url nvarchar(max)) RETURNS bit AS
BEGIN
    IF @url IS NULL OR LEN(@url)>2048 OR @url LIKE N'% %' OR @url LIKE N'%\%'
       OR CHARINDEX(NCHAR(9),@url)>0 OR CHARINDEX(NCHAR(10),@url)>0 OR CHARINDEX(NCHAR(13),@url)>0 RETURN 0;
    DECLARE @adres nvarchar(2048)=LEFT(@url,CHARINDEX('?',@url+'?')-1),@kod nvarchar(2048);
    IF LEFT(@adres,18) COLLATE Latin1_General_100_BIN2=N'https://forms.gle/'
        SET @kod=SUBSTRING(@adres,19,2048);
    ELSE
    BEGIN
        DECLARE @kok nvarchar(60)=N'https://docs.google.com/forms/d/';
        IF LEFT(@adres,LEN(@kok)) COLLATE Latin1_General_100_BIN2<>@kok RETURN 0;
        SET @kod=SUBSTRING(@adres,LEN(@kok)+1,2048);
        IF LEFT(@kod,2) COLLATE Latin1_General_100_BIN2=N'e/' SET @kod=SUBSTRING(@kod,3,2048);
        IF RIGHT(@kod,9) COLLATE Latin1_General_100_BIN2<>N'/viewform' RETURN 0;
        SET @kod=LEFT(@kod,LEN(@kod)-9);
    END;
    IF LEN(@kod)>0 AND @kod COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^a-zA-Z0-9_-]%' RETURN 1;
    RETURN 0;
END;
GO
CREATE OR ALTER TRIGGER dbo.TR_Evrak_Final ON dbo.Evraklar AFTER INSERT,UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.Kullanicilar k ON k.Id=i.OgrenciId WHERE k.Discriminator<>N'Ogrenci')
        THROW 51002,N'Evrak sahibi öğrenci olmalıdır.',1;
    IF EXISTS(SELECT 1 FROM inserted i JOIN deleted d ON d.Id=i.Id JOIN staj.Basvurular b ON b.EvrakId=i.Id
              WHERE i.Statu IS NULL OR i.Statu COLLATE Latin1_General_100_BIN2<>b.Durum COLLATE Latin1_General_100_BIN2
                 OR EXISTS(SELECT i.OgrenciId,i.DosyaYolu COLLATE Latin1_General_100_BIN2,i.GoogleFormUrl COLLATE Latin1_General_100_BIN2,i.YuklemeZamani
                           EXCEPT SELECT d.OgrenciId,d.DosyaYolu COLLATE Latin1_General_100_BIN2,d.GoogleFormUrl COLLATE Latin1_General_100_BIN2,d.YuklemeZamani))
        THROW 51003,N'Final kaydını değiştirmek için ilgili yordamı kullanın.',1;
    IF EXISTS(SELECT 1 FROM inserted i WHERE i.Statu=N'Tamamlandı' AND NOT EXISTS(SELECT 1 FROM staj.Basvurular b WHERE b.EvrakId=i.Id))
        THROW 51004,N'Tamamlamak için doğrulanmış OCR raporu ve öğrenci teyidi gerekir.',1;
END;
GO
