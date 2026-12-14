CREATE OR ALTER PROCEDURE staj.OcrKaydet
    @EvrakId int,@IslemId uniqueidentifier,@Ham nvarchar(max),@Alanlar nvarchar(max),@EkBulgular nvarchar(max)=N'[]'
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @IslemId IS NULL OR NULLIF(TRIM(@Ham),N'') IS NULL OR COALESCE(ISJSON(@Alanlar,OBJECT),0)=0 OR COALESCE(ISJSON(@EkBulgular,ARRAY),0)=0
        THROW 51030,N'OCR işlem kimliği, ham çıktı, alan nesnesi ve bulgu dizisi gerekir.',1;
    IF EXISTS(SELECT 1 FROM OPENJSON(@EkBulgular) WHERE type<>5) THROW 51031,N'Her ek bulgu nesne olmalıdır.',1;
    IF EXISTS(SELECT 1 FROM OPENJSON(@EkBulgular) j CROSS APPLY OPENJSON(j.value)
        WITH(seviye nvarchar(max),alan nvarchar(max),aciklama nvarchar(max)) x
        WHERE x.seviye IS NULL OR x.seviye NOT IN('HATA','UYARI') OR NULLIF(TRIM(x.alan),N'') IS NULL OR LEN(x.alan)>120
           OR NULLIF(TRIM(x.aciklama),N'') IS NULL OR LEN(x.aciklama)>600) THROW 51032,N'Ek bulgunun seviyesi, alanı veya açıklaması geçersiz.',1;
    BEGIN TRAN;
    DECLARE @ogrenciId int,@durum nvarchar(20),@profil nvarchar(max),@yil smallint,@donem nvarchar(8),@teslim date,@ilk date,@son date,@maske tinyint;
    SELECT @ogrenciId=e.OgrenciId,@durum=b.Durum,@profil=b.ProfilJson,@yil=b.Yil,@donem=b.Donem,@teslim=b.Teslim,@ilk=b.Baslangic,@son=b.Bitis,@maske=b.HaftaMaskesi
    FROM staj.Basvurular b WITH(UPDLOCK,HOLDLOCK) JOIN dbo.Evraklar e ON e.Id=b.EvrakId
    WHERE b.EvrakId=@EvrakId AND b.ArsivZamani IS NULL;
    IF EXISTS(SELECT 1 FROM staj.Raporlar WHERE IslemId=@IslemId)
    BEGIN
        IF NOT EXISTS(SELECT 1 FROM staj.Raporlar WHERE IslemId=@IslemId AND EvrakId=@EvrakId
           AND HASHBYTES('SHA2_256',Ham)=HASHBYTES('SHA2_256',@Ham) AND HASHBYTES('SHA2_256',Alanlar)=HASHBYTES('SHA2_256',@Alanlar)
           AND HASHBYTES('SHA2_256',EkBulgular)=HASHBYTES('SHA2_256',@EkBulgular)) THROW 51033,N'İşlem kimliği başka bir sonuca ait.',1;
        COMMIT; RETURN;
    END;
    IF @durum IS NULL OR @durum<>N'İnceleniyor' THROW 51034,N'Evrak incelemede olmalıdır.',1;
    DECLARE @bulgu TABLE(Seviye varchar(6),Kod varchar(50),Alan nvarchar(120),Aciklama nvarchar(600));
    DECLARE @eslesme TABLE(Kategori varchar(16),Alan nvarchar(120),SistemDegeri nvarchar(400),BelgeDegeri nvarchar(400),EslesiyorMu bit);
    INSERT @eslesme(Kategori,Alan,SistemDegeri,BelgeDegeri,EslesiyorMu)
    SELECT 'OGRENCI',N'ogrenci.'+p.[key],LEFT(TRIM(p.[value]),400),
        CASE WHEN a.[type] IN(1,2) THEN LEFT(NULLIF(TRIM(a.[value]),N''),400) ELSE NULL END,
        CASE WHEN a.[value] IS NOT NULL AND a.[type] IN(1,2) AND NULLIF(TRIM(a.[value]),N'') IS NOT NULL
             AND (CASE WHEN p.[key]='uyruk' AND TRIM(a.[value]) COLLATE Turkish_100_CI_AS IN(N'T.C.',N'TC',N'Türkiye',N'Türkiye Cumhuriyeti') THEN N'TC' ELSE TRIM(a.[value]) END) COLLATE Turkish_100_CI_AS=TRIM(p.[value]) COLLATE Turkish_100_CI_AS
             THEN 1 ELSE 0 END
    FROM OPENJSON(@profil) p LEFT JOIN OPENJSON(@Alanlar,'$.ogrenci') a ON a.[key]=p.[key]
    WHERE p.[key]<>'ogrenciId';
    INSERT @bulgu
    SELECT 'HATA','PROFIL',Alan,CONCAT(N'Öğrenci veri setiyle uyuşmuyor veya alan boş: ',SUBSTRING(Alan,9,120))
    FROM @eslesme WHERE Kategori='OGRENCI' AND EslesiyorMu=0;
    IF ISNULL(JSON_VALUE(@Alanlar,'$.belgeTuru'),N'') COLLATE Latin1_General_100_BIN2<>N'EK-16'
        INSERT @bulgu VALUES('HATA','BELGE_TURU',N'belgeTuru',N'Ek-16 saptanmadı.');
    IF NOT EXISTS(SELECT 1 FROM staj.Donemler WHERE Yil=@yil AND Donem=@donem AND @ilk>=IlkGun AND @son<=SonGun)
       OR TRY_CONVERT(int,JSON_VALUE(@profil,'$.teslimYili'))<>@yil
        INSERT @bulgu VALUES('HATA','DONEM',N'staj.donem',N'Staj aralığı, akademik dönem veya teslim yılı uyuşmuyor.');
    DECLARE @gun decimal(5,1),@onerilen date=DATEADD(day,-30,@ilk);
    IF EXISTS(SELECT 1 FROM staj.TatilYillari WHERE Yil=YEAR(@ilk)) AND EXISTS(SELECT 1 FROM staj.TatilYillari WHERE Yil=YEAR(@son))
    BEGIN
        SELECT @gun=COALESCE(SUM(GunPayi),0) FROM staj.StajGunleri(@ilk,@son,@maske);
        IF @gun=0 INSERT @bulgu VALUES('HATA','GUN_YOK',N'staj.gun',N'Çalışılabilir gün bulunamadı.');
    END
    ELSE INSERT @bulgu VALUES('HATA','TATIL_TAKVIMI',N'staj.gun',N'Yılın resmî tatil takvimi eksik.');
    IF @teslim>@onerilen INSERT @bulgu VALUES('HATA','TESLIM_30',N'staj.teslim',CONCAT(N'En geç önerilen teslim tarihi ',CONVERT(nvarchar(10),@onerilen,23),N'.'));
    INSERT @eslesme(Kategori,Alan,SistemDegeri,BelgeDegeri,EslesiyorMu)
    SELECT 'STAJ',N'staj.'+v.Alan,CONVERT(nvarchar(10),v.Beklenen,23),LEFT(NULLIF(TRIM(v.Okunan),N''),400),
           CASE WHEN ISNULL(v.Okunan,N'')=CONVERT(nvarchar(10),v.Beklenen,23) THEN 1 ELSE 0 END
    FROM (VALUES(N'teslim',@teslim,JSON_VALUE(@Alanlar,'$.staj.teslim')),(N'baslangic',@ilk,JSON_VALUE(@Alanlar,'$.staj.baslangic')),
         (N'bitis',@son,JSON_VALUE(@Alanlar,'$.staj.bitis'))) v(Alan,Beklenen,Okunan);
    INSERT @bulgu SELECT 'HATA','STAJ_TARIHI',Alan,N'Belgedeki tarih seçimle uyuşmuyor veya okunamadı.'
    FROM @eslesme WHERE Kategori='STAJ' AND Alan IN(N'staj.teslim',N'staj.baslangic',N'staj.bitis') AND EslesiyorMu=0;
    DECLARE @beklenenYil nvarchar(20)=CONCAT(@yil,N'-',@yil+1),@okunanYil nvarchar(400)=JSON_VALUE(@Alanlar,'$.staj.ogretimYili'),@okunanDonem nvarchar(400)=JSON_VALUE(@Alanlar,'$.staj.donem');
    INSERT @eslesme(Kategori,Alan,SistemDegeri,BelgeDegeri,EslesiyorMu) VALUES
        ('STAJ',N'staj.ogretimYili',@beklenenYil,LEFT(NULLIF(TRIM(@okunanYil),N''),400),CASE WHEN ISNULL(@okunanYil,N'')=@beklenenYil THEN 1 ELSE 0 END),
        ('STAJ',N'staj.donem',@donem,LEFT(NULLIF(TRIM(@okunanDonem),N''),400),CASE WHEN ISNULL(@okunanDonem,N'') COLLATE Turkish_100_CI_AS=@donem COLLATE Turkish_100_CI_AS THEN 1 ELSE 0 END);
    IF ISNULL(@okunanYil,N'')<>@beklenenYil OR ISNULL(@okunanDonem,N'') COLLATE Turkish_100_CI_AS<>@donem COLLATE Turkish_100_CI_AS
        INSERT @bulgu VALUES('HATA','OCR_DONEM',N'staj.donem',N'Belgedeki öğretim yılı veya yarıyıl seçimle uyuşmuyor.');
    DECLARE @beyanStr nvarchar(400)=NULLIF(TRIM(JSON_VALUE(@Alanlar,'$.staj.gun')),N''),@beyan decimal(12,4)=TRY_CONVERT(decimal(12,4),NULLIF(TRIM(JSON_VALUE(@Alanlar,'$.staj.gun')),N''));
    INSERT @eslesme(Kategori,Alan,SistemDegeri,BelgeDegeri,EslesiyorMu) VALUES
        ('STAJ',N'staj.gun',CONVERT(nvarchar(16),@gun),LEFT(@beyanStr,400),CASE WHEN @beyan IS NOT NULL AND @gun IS NOT NULL AND @gun=@beyan THEN 1 ELSE 0 END);
    IF @beyan IS NULL OR (@gun IS NOT NULL AND @gun<>@beyan)
        INSERT @bulgu VALUES('HATA','GUN_FARKI',N'staj.gun',CONCAT(N'Takvim hesabı: ',COALESCE(CONVERT(nvarchar(16),@gun),N'bekleniyor'),N'.'));
    INSERT @bulgu SELECT 'HATA','ISVEREN_ALANI',N'isveren.'+v.Alan,N'İşverenin bu alanı dolu olmalıdır.'
    FROM (VALUES(N'unvan'),(N'yetkili'),(N'mahalle'),(N'caddeSokak'),(N'binaNo'),(N'daireNo'),(N'ilce'),(N'il')) v(Alan)
    WHERE NULLIF(TRIM(JSON_VALUE(@Alanlar,N'$.isveren.'+v.Alan)),N'') IS NULL;
    DECLARE @tel nvarchar(4000)=JSON_VALUE(@Alanlar,'$.isveren.telefon'),@eposta nvarchar(4000)=JSON_VALUE(@Alanlar,'$.isveren.eposta');
    IF @tel IS NULL OR DATALENGTH(@tel)<>34 OR @tel COLLATE Latin1_General_100_BIN2 NOT LIKE N'+90 [0-9][0-9][0-9] [0-9][0-9][0-9] [0-9][0-9] [0-9][0-9]'
        INSERT @bulgu VALUES('HATA','ISVEREN_TEL',N'isveren.telefon',N'Telefon +90 xxx xxx xx xx biçiminde olmalıdır.');
    IF @eposta IS NULL OR @eposta NOT LIKE N'_%@_%._%' OR @eposta LIKE N'% %' OR @eposta LIKE N'%@%@%'
        INSERT @bulgu VALUES('HATA','ISVEREN_EPOSTA',N'isveren.eposta',N'Geçerli e-posta gerekir.');
    INSERT @bulgu SELECT 'HATA','IMZA_ONAY',v.Alan,v.Mesaj FROM (VALUES
        (N'ogrenciOnayDolu',N'false',N'Öğrenci onay alanı boş olmalıdır.'),(N'danismanOnayDolu',N'false',N'Danışman onay alanı boş olmalıdır.'),
        (N'isverenImza',N'true',N'İşveren imzası gerekir.'),(N'isverenKase',N'true',N'İşveren kaşesi gerekir.')) v(Alan,Beklenen,Mesaj)
    WHERE NOT EXISTS(SELECT 1 FROM OPENJSON(@Alanlar,'$.onay') j WHERE j.[key]=v.Alan AND j.[type]=3 AND j.[value]=v.Beklenen);
    DECLARE @m int=TRY_CONVERT(int,NULLIF(TRIM(JSON_VALUE(@Alanlar,'$.isveren.muhendisSayisi')),N''));
    IF @m IS NULL OR @m<1 INSERT @bulgu VALUES('HATA','MUHENDIS_SAYI',N'isveren.muhendisSayisi',N'En az bir mühendis gerekir.');
    ELSE IF @m<5 AND NULLIF(TRIM(JSON_VALUE(@Alanlar,'$.isveren.mezunBolum')),N'') IS NULL
        INSERT @bulgu VALUES('UYARI','MUHENDIS_BOLUM',N'isveren.mezunBolum',N'Mühendisin mezun olduğu bölümü sorunuz.');
    INSERT @bulgu SELECT seviye,'OCR_API',alan,aciklama FROM OPENJSON(@EkBulgular) WITH(seviye varchar(6),alan nvarchar(120),aciklama nvarchar(600));
    INSERT staj.Raporlar(EvrakId,IslemId,Ham,Alanlar,EkBulgular,HesaplananGun,OnerilenTeslim) VALUES(@EvrakId,@IslemId,@Ham,@Alanlar,@EkBulgular,@gun,@onerilen);
    DECLARE @rapor int=CONVERT(int,SCOPE_IDENTITY());
    INSERT staj.Bulgular(RaporId,Seviye,Kod,Alan,Aciklama) SELECT @rapor,Seviye,Kod,Alan,Aciklama FROM @bulgu;
    INSERT staj.EslesmeDetaylari(RaporId,Kategori,Alan,SistemDegeri,BelgeDegeri,EslesiyorMu)
        SELECT @rapor,Kategori,Alan,SistemDegeri,BelgeDegeri,EslesiyorMu FROM @eslesme;
    SET @durum=CASE WHEN EXISTS(SELECT 1 FROM @bulgu WHERE Seviye='HATA') THEN N'Hatalı / Eksik' ELSE N'Onaylandı' END;
    UPDATE staj.Basvurular SET Durum=@durum,
        OgrenciTeyitDurumu=CASE WHEN @durum=N'Onaylandı' THEN 'BEKLIYOR' ELSE 'GEREKMIYOR' END,
        OgrenciTeyitZamani=NULL,OgrenciTeyitNotu=NULL
    WHERE EvrakId=@EvrakId;
    UPDATE dbo.Evraklar SET Statu=@durum WHERE Id=@EvrakId;
    INSERT staj.Gecmis(EvrakId,Olay) VALUES(@EvrakId,@durum);
    IF @durum=N'Onaylandı'
        INSERT staj.Bildirimler(OgrenciId,EvrakId,Tur,Baslik,Mesaj)
        VALUES(@ogrenciId,@EvrakId,'ESLESME_TEYIT_BEKLIYOR',N'Belge eşleşmesi teyidinizi bekliyor',
               N'Yüklediğiniz Ek-16 belgesi OCR kontrolünden geçti. Lütfen eşleşen bilgileri kontrol edip teyit ediniz.');
    ELSE
        INSERT staj.Bildirimler(OgrenciId,EvrakId,Tur,Baslik,Mesaj)
        VALUES(@ogrenciId,@EvrakId,'HATALI_EKSIK',N'Belgenizde hatalı veya eksik alanlar bulundu',
               N'Yüklediğiniz Ek-16 belgesinde hata tespit edildi. Raporu inceleyerek belgenizi düzeltip yeniden yükleyebilirsiniz.');
    COMMIT;
END;
GO
