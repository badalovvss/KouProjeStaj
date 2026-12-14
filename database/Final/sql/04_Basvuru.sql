CREATE OR ALTER PROCEDURE staj.BasvuruKaydet
    @OgrenciId int,@DosyaYolu nvarchar(1024),@FormUrl nvarchar(2048),@Yil smallint,@Donem nvarchar(8),
    @Teslim date,@Baslangic date,@Bitis date,@HaftaMaskesi tinyint,@EvrakId int OUTPUT,@OncekiEvrakId int=NULL,@MevcutEvrakId int=NULL,@IstekId uniqueidentifier=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @Teslim IS NULL OR @Baslangic IS NULL OR @Bitis IS NULL OR @Baslangic<'19000101' OR @Baslangic>@Bitis OR DATEDIFF(day,@Baslangic,@Bitis)>365
        THROW 51020,N'Başlangıç, bitiş ve teslim tarihini kontrol edin.',1;
    IF @Yil IS NULL OR @Yil NOT BETWEEN 1900 AND 9997 OR @Donem IS NULL OR @Donem NOT IN(N'Güz',N'Bahar',N'Yaz')
       OR @HaftaMaskesi IS NULL OR @HaftaMaskesi NOT BETWEEN 1 AND 127 THROW 51021,N'Dönem ve haftalık gün seçimi gerekir.',1;
    BEGIN TRAN;
    SET @IstekId=ISNULL(@IstekId,NEWID());
    DECLARE @kayit int;
    SELECT @kayit=EvrakId FROM staj.Basvurular WITH(UPDLOCK,HOLDLOCK) WHERE IstekId=@IstekId;
    IF @kayit IS NOT NULL
    BEGIN
        IF NOT EXISTS(SELECT 1 FROM staj.Basvurular b JOIN dbo.Evraklar e ON e.Id=b.EvrakId WHERE e.Id=@kayit
            AND e.OgrenciId=@OgrenciId AND b.Yil=@Yil AND b.Donem=@Donem AND b.Teslim=@Teslim AND b.Baslangic=@Baslangic AND b.Bitis=@Bitis
            AND b.HaftaMaskesi=@HaftaMaskesi AND ISNULL(b.OncekiEvrakId,0)=ISNULL(@OncekiEvrakId,0)
            AND ((@MevcutEvrakId IS NULL AND e.DosyaYolu COLLATE Latin1_General_100_BIN2=@DosyaYolu COLLATE Latin1_General_100_BIN2) OR e.Id=@MevcutEvrakId)
            AND (e.GoogleFormUrl COLLATE Latin1_General_100_BIN2=@FormUrl COLLATE Latin1_General_100_BIN2 OR (@MevcutEvrakId IS NOT NULL AND @FormUrl IS NULL)))
            THROW 51028,N'İstek kimliği farklı bir yüklemeye ait.',1;
        SET @EvrakId=@kayit; COMMIT; RETURN;
    END;
    IF @MevcutEvrakId IS NOT NULL
    BEGIN
        IF NOT EXISTS(SELECT 1 FROM dbo.Evraklar WITH(UPDLOCK,HOLDLOCK) WHERE Id=@MevcutEvrakId AND OgrenciId=@OgrenciId)
           OR EXISTS(SELECT 1 FROM staj.Basvurular WHERE EvrakId=@MevcutEvrakId)
            THROW 51022,N'Eski evrak bulunamadı, sahibine ait değil veya zaten final kaydı var.',1;
        IF EXISTS(SELECT 1 FROM dbo.Evraklar WHERE Id=@MevcutEvrakId AND LEN(DosyaYolu)>1024)
            THROW 51022,N'Eski dosya yolu 1024 karakteri aşıyor.',1;
        SELECT @DosyaYolu=DosyaYolu,@FormUrl=COALESCE(@FormUrl,NULLIF(GoogleFormUrl,N'Belirtilmedi')) FROM dbo.Evraklar WHERE Id=@MevcutEvrakId;
    END;
    IF NULLIF(TRIM(@DosyaYolu),N'') IS NULL OR (RIGHT(LOWER(@DosyaYolu),4) NOT IN('.pdf','.doc','.png','.jpg')
       AND RIGHT(LOWER(@DosyaYolu),5) NOT IN('.docx','.jpeg')) THROW 51023,N'Ek-16 dosya biçimi desteklenmiyor.',1;
    IF staj.FormUygun(@FormUrl)=0 THROW 51024,N'Geçerli Google Form bağlantısı gerekir.',1;
    DECLARE @oncekiDurum nvarchar(20)=NULL;
    IF @OncekiEvrakId IS NOT NULL
    BEGIN
        SELECT @oncekiDurum=b.Durum FROM staj.Basvurular b WITH(UPDLOCK,HOLDLOCK)
        JOIN dbo.Evraklar e ON e.Id=b.EvrakId
        WHERE b.EvrakId=@OncekiEvrakId AND e.OgrenciId=@OgrenciId
          AND b.Durum IN(N'Hatalı / Eksik',N'Reddedildi') AND b.ArsivZamani IS NULL;
        IF @oncekiDurum IS NULL
            THROW 51025,N'Düzeltme veya güncelleme için aynı öğrencinin hatalı ya da reddedilmiş evrakı gerekir.',1;
    END;
    DECLARE @profil nvarchar(max)=(SELECT p.* FROM staj.vOgrenci p JOIN dbo.Kullanicilar k ON k.Id=p.ogrenciId
        WHERE p.ogrenciId=@OgrenciId AND k.HesapKilitliMi=0 FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
    IF COALESCE(ISJSON(@profil,OBJECT),0)=0 THROW 51026,N'Etkin öğrenci ve içe aktarılmış profil gerekir.',1;
    IF @MevcutEvrakId IS NULL
    BEGIN
        INSERT dbo.Evraklar(OgrenciId,DosyaYolu,GoogleFormUrl,Statu) VALUES(@OgrenciId,@DosyaYolu,@FormUrl,N'Yüklendi');
        SET @EvrakId=CONVERT(int,SCOPE_IDENTITY());
    END
    ELSE
    BEGIN
        SET @EvrakId=@MevcutEvrakId;
        UPDATE dbo.Evraklar SET Statu=N'Yüklendi',GoogleFormUrl=@FormUrl WHERE Id=@EvrakId;
    END;
    INSERT staj.Basvurular(EvrakId,IstekId,OncekiEvrakId,Yil,Donem,Teslim,Baslangic,Bitis,HaftaMaskesi,Durum,ProfilJson)
        VALUES(@EvrakId,@IstekId,@OncekiEvrakId,@Yil,@Donem,@Teslim,@Baslangic,@Bitis,@HaftaMaskesi,N'Yüklendi',@profil);
    INSERT staj.Gecmis(EvrakId,Olay,AktorId) VALUES(@EvrakId,CASE WHEN @oncekiDurum=N'Reddedildi' THEN N'Reddedilen evrak güncellendi' ELSE N'Yüklendi' END,@OgrenciId);
    IF @OncekiEvrakId IS NOT NULL
    BEGIN
        UPDATE staj.Bildirimler SET OkunduMu=1,OkunmaZamani=COALESCE(OkunmaZamani,SYSUTCDATETIME())
        WHERE OgrenciId=@OgrenciId AND EvrakId=@OncekiEvrakId AND OkunduMu=0 AND Tur IN('EVRAK_REDDEDILDI','HATALI_EKSIK');
    END;
    COMMIT;
END;
GO
CREATE OR ALTER PROCEDURE staj.IncelemeyiBaslat @EvrakId int AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRAN;
    DECLARE @d nvarchar(20);
    SELECT @d=Durum FROM staj.Basvurular WITH(UPDLOCK,HOLDLOCK) WHERE EvrakId=@EvrakId AND ArsivZamani IS NULL;
    IF @d IS NULL OR @d NOT IN(N'Yüklendi',N'İnceleniyor') THROW 51027,N'İnceleme başlatılamaz.',1;
    IF @d=N'Yüklendi'
    BEGIN
        UPDATE staj.Basvurular SET Durum=N'İnceleniyor' WHERE EvrakId=@EvrakId;
        UPDATE dbo.Evraklar SET Statu=N'İnceleniyor' WHERE Id=@EvrakId;
        INSERT staj.Gecmis(EvrakId,Olay) VALUES(@EvrakId,N'İnceleniyor');
    END;
    COMMIT;
END;
GO
