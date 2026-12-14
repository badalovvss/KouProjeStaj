CREATE TABLE staj.GirisDenemeleri (
    Id bigint IDENTITY PRIMARY KEY, KullaniciId int NULL REFERENCES dbo.Kullanicilar(Id) ON DELETE SET NULL,
    Tanimlayici nvarchar(254) NOT NULL, Sonuc varchar(16) NOT NULL CHECK(Sonuc IN('BASARILI','HATALI','KILITLI','BULUNAMADI','DEGISTI')),
    Zaman datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME()
);
CREATE INDEX IX_Giris_Zaman ON staj.GirisDenemeleri(KullaniciId,Zaman);
GO
CREATE OR ALTER VIEW staj.vGiris AS
SELECT k.Id,k.Discriminator,k.SifreHash,k.HesapKilitliMi,k.HataliGirisSayisi,k.EpostaAnahtari,p.KullaniciAdi
FROM dbo.Kullanicilar k LEFT JOIN staj.Profiller p ON p.OgrenciId=k.Id;
GO
-- Bu yordamları yalnız güvenilen sunucu çağırır. BCrypt doğrulaması C# tarafındadır.
CREATE OR ALTER PROCEDURE staj.GirisAdayi @Tanimlayici nvarchar(254) AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id,SifreHash,HesapKilitliMi FROM staj.vGiris
    WHERE EpostaAnahtari=TRIM(@Tanimlayici) COLLATE Latin1_General_100_CI_AS OR KullaniciAdi=TRIM(@Tanimlayici);
END;
GO
CREATE OR ALTER PROCEDURE staj.GirisSonucu @Tanimlayici nvarchar(254),@OkunanHash nvarchar(120),@Dogrulandi bit AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    DECLARE @id int,@hash nvarchar(max),@kilit bit,@sayac int,@rol nvarchar(13),@sonuc varchar(16);
    BEGIN TRAN;
    SELECT @id=k.Id,@hash=k.SifreHash,@kilit=k.HesapKilitliMi,@sayac=k.HataliGirisSayisi,@rol=k.Discriminator
    FROM dbo.Kullanicilar k WITH(UPDLOCK,HOLDLOCK)
    LEFT JOIN staj.Profiller p ON p.OgrenciId=k.Id
    WHERE k.EpostaAnahtari=TRIM(@Tanimlayici) COLLATE Latin1_General_100_CI_AS OR p.KullaniciAdi=TRIM(@Tanimlayici);
    IF @id IS NULL SET @sonuc='BULUNAMADI';
    ELSE IF @kilit=1 SET @sonuc='KILITLI';
    ELSE IF @hash IS NULL OR @OkunanHash IS NULL OR @hash COLLATE Latin1_General_100_BIN2<>@OkunanHash COLLATE Latin1_General_100_BIN2 SET @sonuc='DEGISTI';
    ELSE IF @Dogrulandi=1
    BEGIN SET @sonuc='BASARILI'; UPDATE dbo.Kullanicilar SET HataliGirisSayisi=0 WHERE Id=@id; END
    ELSE
    BEGIN
        SET @sonuc='HATALI';
        UPDATE dbo.Kullanicilar SET HataliGirisSayisi=@sayac+1,HesapKilitliMi=CASE WHEN @sayac+1>=5 THEN 1 ELSE 0 END WHERE Id=@id;
    END;
    INSERT staj.GirisDenemeleri(KullaniciId,Tanimlayici,Sonuc) VALUES(@id,COALESCE(TRIM(@Tanimlayici),N''),@sonuc);
    COMMIT;
    SELECT @sonuc AS Sonuc,CASE WHEN @sonuc='BASARILI' THEN @id END AS KullaniciId,CASE WHEN @sonuc='BASARILI' THEN @rol END AS Rol;
END;
GO
CREATE ROLE staj_kimlik AUTHORIZATION dbo;
GRANT EXECUTE ON staj.GirisAdayi TO staj_kimlik;
GRANT EXECUTE ON staj.GirisSonucu TO staj_kimlik;
GO
