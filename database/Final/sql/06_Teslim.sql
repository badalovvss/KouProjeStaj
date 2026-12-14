CREATE OR ALTER PROCEDURE staj.Ek17Iste @AdminId int,@EvrakId int AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@AdminId AND Discriminator=N'Admin' AND HesapKilitliMi=0)
        THROW 51040,N'Ek-17 için yönetici gerekir.',1;
    BEGIN TRAN;
    IF NOT EXISTS(SELECT 1 FROM staj.Basvurular WITH(UPDLOCK,HOLDLOCK) WHERE EvrakId=@EvrakId AND Durum=N'Tamamlandı' AND ArsivZamani IS NULL)
        THROW 51041,N'Ek-17 yalnız tamamlanan başvurudan üretilebilir.',1;
    IF NOT EXISTS(SELECT 1 FROM staj.TeslimIsleri WHERE EvrakId=@EvrakId AND Tur='EK17')
    BEGIN
        INSERT staj.TeslimIsleri(EvrakId,Tur,Veri) SELECT EvrakId,'EK17',Veri FROM staj.TeslimIsleri WHERE EvrakId=@EvrakId AND Tur='GOOGLE_FORM';
        INSERT staj.Gecmis(EvrakId,Olay,AktorId) VALUES(@EvrakId,N'Ek-17 istendi',@AdminId);
    END;
    COMMIT;
END;
GO
CREATE OR ALTER PROCEDURE staj.IsAl @Tur varchar(12) AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @Tur IS NULL OR @Tur NOT IN('GOOGLE_FORM','EK17') THROW 51042,N'Geçersiz iş türü.',1;
    DECLARE @simdi datetime2(3)=SYSUTCDATETIME(),@bilet uniqueidentifier=NEWID();
    DECLARE @alinan TABLE(IsId bigint,EvrakId int,Tur varchar(12),Bilet uniqueidentifier,Veri nvarchar(max));
    BEGIN TRAN;
    UPDATE staj.TeslimIsleri SET Durum='BELIRSIZ',Bilgi=N'İşçi süresi doldu. Dış sistemden doğrulayın.'
        WHERE Tur=@Tur AND Durum='CALISIYOR' AND KiraSonu<=@simdi;
    ;WITH siradaki AS(SELECT TOP(1) * FROM staj.TeslimIsleri WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
        WHERE Tur=@Tur AND Durum='BEKLIYOR' ORDER BY IsId)
    UPDATE siradaki SET Durum='CALISIYOR',Deneme=Deneme+1,Bilet=@bilet,KiraSonu=DATEADD(minute,10,@simdi)
       OUTPUT inserted.IsId,inserted.EvrakId,inserted.Tur,inserted.Bilet,inserted.Veri INTO @alinan;
    COMMIT;
    SELECT * FROM @alinan;
END;
GO
CREATE OR ALTER PROCEDURE staj.IsSonuc @IsId bigint,@Bilet uniqueidentifier,@Sonuc varchar(12),@Bilgi nvarchar(500) AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @Sonuc IS NULL OR @Sonuc NOT IN('BASARILI','TEKRAR','BELIRSIZ') OR NULLIF(TRIM(@Bilgi),N'') IS NULL
        THROW 51043,N'Sonuç ve dış kayıt/dosya referansı ya da hata nedeni gerekir.',1;
    BEGIN TRAN;
    IF @Sonuc='BASARILI' AND EXISTS(SELECT 1 FROM staj.TeslimIsleri WITH(UPDLOCK,HOLDLOCK) WHERE IsId=@IsId AND Bilet=@Bilet AND Durum='BASARILI' AND Bilgi=@Bilgi)
    BEGIN COMMIT; RETURN; END;
    UPDATE staj.TeslimIsleri SET Durum=CASE WHEN @Sonuc='TEKRAR' THEN 'BEKLIYOR' ELSE @Sonuc END,Bilgi=@Bilgi,
        Bitis=CASE WHEN @Sonuc='BASARILI' THEN SYSUTCDATETIME() END,KiraSonu=NULL
        WHERE IsId=@IsId AND Bilet=@Bilet AND Durum='CALISIYOR' AND KiraSonu>SYSUTCDATETIME();
    IF @@ROWCOUNT<>1 THROW 51044,N'Bilet geçersiz veya süresi doldu.',1;
    COMMIT;
END;
GO
CREATE OR ALTER PROCEDURE staj.BelirsizIsUzlastir @AdminId int,@IsId bigint,@DisSistemdeVar bit,@Kanit nvarchar(500) AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@AdminId AND Discriminator=N'Admin' AND HesapKilitliMi=0)
       OR @DisSistemdeVar IS NULL OR NULLIF(TRIM(@Kanit),N'') IS NULL THROW 51045,N'Yönetici ve kontrol sonucu gerekir.',1;
    BEGIN TRAN;
    DECLARE @evrak int;
    SELECT @evrak=EvrakId FROM staj.TeslimIsleri WITH(UPDLOCK,HOLDLOCK) WHERE IsId=@IsId AND Durum='BELIRSIZ';
    IF @evrak IS NULL THROW 51046,N'Belirsiz iş bulunamadı.',1;
    UPDATE staj.TeslimIsleri SET Durum=CASE WHEN @DisSistemdeVar=1 THEN 'BASARILI' ELSE 'BEKLIYOR' END,
        Bitis=CASE WHEN @DisSistemdeVar=1 THEN SYSUTCDATETIME() END,Bilet=NULL,KiraSonu=NULL,Bilgi=@Kanit WHERE IsId=@IsId;
    INSERT staj.Gecmis(EvrakId,Olay,AktorId,Neden) VALUES(@evrak,N'Dış teslim kontrolü',@AdminId,@Kanit);
    COMMIT;
END;
GO
-- Yeni dosya yoksa arşivler. Dosya varsa eski kaydı arşivleyip yeniden incelemeye girecek bir sürüm oluşturur.
CREATE OR ALTER PROCEDURE staj.YoneticiIslemi @AdminId int,@EvrakId int,@Neden nvarchar(500),@YeniEvrakId int OUTPUT,
    @YeniDosya nvarchar(1024)=NULL,@YeniForm nvarchar(2048)=NULL,@YeniTeslim date=NULL,@YeniBaslangic date=NULL,@YeniBitis date=NULL,
    @YeniMaske tinyint=NULL,@YeniYil smallint=NULL,@YeniDonem nvarchar(8)=NULL AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON; SET @YeniEvrakId=NULL;
    IF NULLIF(TRIM(@Neden),N'') IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@AdminId AND Discriminator=N'Admin' AND HesapKilitliMi=0)
       THROW 51047,N'Yönetici hesabı ve gerekçe gerekir.',1;
    BEGIN TRAN;
    DECLARE @ogrenci int;
    SELECT @ogrenci=e.OgrenciId,@YeniForm=COALESCE(@YeniForm,e.GoogleFormUrl),@YeniYil=COALESCE(@YeniYil,b.Yil),
           @YeniDonem=COALESCE(@YeniDonem,b.Donem),@YeniTeslim=COALESCE(@YeniTeslim,b.Teslim),@YeniBaslangic=COALESCE(@YeniBaslangic,b.Baslangic),
           @YeniBitis=COALESCE(@YeniBitis,b.Bitis),@YeniMaske=COALESCE(@YeniMaske,b.HaftaMaskesi)
    FROM staj.Basvurular b WITH(UPDLOCK,HOLDLOCK) JOIN dbo.Evraklar e ON e.Id=b.EvrakId
    WHERE b.EvrakId=@EvrakId AND b.ArsivZamani IS NULL AND b.Durum=N'Tamamlandı';
    IF @ogrenci IS NULL THROW 51048,N'Etkin tamamlanmış evrak gerekir.',1;
    IF EXISTS(SELECT 1 FROM staj.TeslimIsleri WITH(UPDLOCK,HOLDLOCK) WHERE EvrakId=@EvrakId AND Durum IN('CALISIYOR','BELIRSIZ'))
        THROW 51049,N'Önce dış sistemdeki işin sonucunu doğrulayın.',1;
    UPDATE staj.TeslimIsleri SET Durum='IPTAL' WHERE EvrakId=@EvrakId AND Durum='BEKLIYOR';
    UPDATE staj.Basvurular SET ArsivZamani=SYSUTCDATETIME() WHERE EvrakId=@EvrakId;
    INSERT staj.Gecmis(EvrakId,Olay,AktorId,Neden) VALUES(@EvrakId,CASE WHEN @YeniDosya IS NULL THEN N'Yönetici arşivledi' ELSE N'Yönetici düzeltti' END,@AdminId,@Neden);
    IF @YeniDosya IS NOT NULL
    BEGIN
        EXEC staj.BasvuruKaydet @ogrenci,@YeniDosya,@YeniForm,@YeniYil,@YeniDonem,@YeniTeslim,@YeniBaslangic,@YeniBitis,@YeniMaske,@YeniEvrakId OUTPUT;
        UPDATE staj.Basvurular SET OncekiEvrakId=@EvrakId WHERE EvrakId=@YeniEvrakId;
    END;
    COMMIT;
END;
GO
