CREATE OR ALTER VIEW staj.vOgrenci AS
SELECT k.Id AS ogrenciId,k.AdSoyad AS adSoyad,k.Eposta AS eposta,p.Telefon AS telefon,p.Kimlik AS kimlik,p.Uyruk AS uyruk,
       p.OgrenciNo AS ogrenciNo,p.Dogum AS dogum,p.Mahalle AS mahalle,p.CaddeSokak AS caddeSokak,p.BinaNo AS binaNo,
       p.DaireNo AS daireNo,p.Ilce AS ilce,p.Il AS il,k.Bolum AS bolum,p.TeslimYili AS teslimYili,p.OncekiGun AS oncekiGun,p.Saglik AS saglik
FROM dbo.Kullanicilar k JOIN staj.Profiller p ON p.OgrenciId=k.Id WHERE k.Discriminator=N'Ogrenci';
GO
CREATE OR ALTER PROCEDURE staj.ProfilleriAktar @AdminId int,@Ogrenciler nvarchar(max) AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@AdminId AND Discriminator=N'Admin' AND HesapKilitliMi=0)
        THROW 51010,N'Etkin yönetici hesabı gerekir.',1;
    IF COALESCE(ISJSON(@Ogrenciler,ARRAY),0)=0 THROW 51011,N'Öğrenci dizisi bekleniyor.',1;
    IF NOT EXISTS(SELECT 1 FROM OPENJSON(@Ogrenciler)) OR EXISTS(SELECT 1 FROM OPENJSON(@Ogrenciler) WHERE type<>5)
        THROW 51012,N'Her öğrenci bir JSON nesnesi olmalıdır.',1;
    SELECT v.* INTO #Girdi FROM OPENJSON(@Ogrenciler) j CROSS APPLY OPENJSON(j.value) WITH(
        kullaniciAdi nvarchar(max),adSoyad nvarchar(max),eposta nvarchar(max),telefon nvarchar(max),kimlik nvarchar(max),
        uyruk nvarchar(max),ogrenciNo nvarchar(max),dogum date,mahalle nvarchar(max),caddeSokak nvarchar(max),
        binaNo nvarchar(max),daireNo nvarchar(max),ilce nvarchar(max),il nvarchar(max),bolum nvarchar(max),
        teslimYili smallint,oncekiGun smallint,saglik nvarchar(max),sifreHash nvarchar(max)
    ) v;
    IF EXISTS(SELECT 1 FROM #Girdi g CROSS APPLY (VALUES(kullaniciAdi,100),(adSoyad,200),(eposta,254),(kimlik,11),
          (ogrenciNo,40),(uyruk,80),(bolum,160),(telefon,17),(mahalle,120),(caddeSokak,120),(binaNo,16),(daireNo,16),(ilce,80),(il,80),(saglik,160)) s(Deger,Sinir)
          WHERE NULLIF(TRIM(s.Deger),N'') IS NULL OR LEN(s.Deger)>s.Sinir OR DATALENGTH(s.Deger)<>DATALENGTH(TRIM(s.Deger)))
        THROW 51013,N'Zorunlu öğrenci, iletişim veya adres alanı eksik ya da çok uzun.',1;
    IF EXISTS(SELECT 1 FROM #Girdi WHERE eposta NOT LIKE N'_%@_%._%' OR eposta LIKE N'% %' OR eposta LIKE N'%@%@%'
          OR dogum IS NULL OR dogum>CONVERT(date,SYSUTCDATETIME()) OR teslimYili IS NULL OR oncekiGun IS NULL
          OR uyruk IS NULL OR kullaniciAdi LIKE N'%@%')
        THROW 51014,N'E-posta, kullanıcı adı, uyruk, doğum tarihi, öğretim yılı veya gün sayısı geçersiz.',1;
    UPDATE #Girdi SET uyruk=N'TC' WHERE uyruk COLLATE Turkish_100_CI_AS IN (N'T.C.',N'TC',N'Türkiye',N'Türkiye Cumhuriyeti');
    IF EXISTS(SELECT 1 FROM #Girdi GROUP BY eposta COLLATE Latin1_General_100_CI_AS HAVING COUNT(*)>1)
        THROW 51015,N'Aynı e-posta dosyada birden fazla kez yer alıyor.',1;
    BEGIN TRAN;
    DECLARE @kilit int;
    EXEC @kilit=sys.sp_getapplock @Resource=N'staj.profil.aktar',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
    IF @kilit<0 THROW 51016,N'İçe aktarma sırası alınamadı.',1;
    IF EXISTS(SELECT 1 FROM #Girdi g JOIN dbo.Kullanicilar k WITH(UPDLOCK,HOLDLOCK) ON k.EpostaAnahtari=g.eposta COLLATE Latin1_General_100_CI_AS
              WHERE k.Discriminator<>N'Ogrenci' OR (NULLIF(k.OgrenciNo,N'') IS NOT NULL AND k.OgrenciNo<>g.ogrenciNo)
               OR (NULLIF(k.TcKimlik,N'') IS NOT NULL AND k.TcKimlik<>g.kimlik))
        THROW 51017,N'Var olan hesabın rolü, öğrenci numarası veya kimliği uyuşmuyor.',1;
    IF EXISTS(SELECT 1 FROM #Girdi g WHERE NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar k WITH(UPDLOCK,HOLDLOCK) WHERE k.EpostaAnahtari=g.eposta COLLATE Latin1_General_100_CI_AS)
       AND (sifreHash IS NULL OR LEN(sifreHash)<>60 OR LEFT(sifreHash,4) COLLATE Latin1_General_100_BIN2 NOT IN('$2a$','$2b$','$2y$')
        OR SUBSTRING(sifreHash,5,2) COLLATE Latin1_General_100_BIN2 NOT LIKE '[0-9][0-9]' OR TRY_CONVERT(int,SUBSTRING(sifreHash,5,2)) NOT BETWEEN 4 AND 31
        OR SUBSTRING(sifreHash,7,1)<>'$' OR RIGHT(sifreHash,53) COLLATE Latin1_General_100_BIN2 LIKE '%[^./a-zA-Z0-9]%'))
        THROW 51018,N'Yeni hesap için uygulamanın ürettiği BCrypt özeti gerekir.',1;
    INSERT dbo.Kullanicilar(Discriminator,AdSoyad,Eposta,SifreHash,HataliGirisSayisi,HesapKilitliMi,OgrenciNo,TcKimlik,Bolum)
        SELECT N'Ogrenci',g.adSoyad,g.eposta,g.sifreHash,0,0,g.ogrenciNo,g.kimlik,g.bolum FROM #Girdi g
        WHERE NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar k WITH(UPDLOCK,HOLDLOCK) WHERE k.EpostaAnahtari=g.eposta COLLATE Latin1_General_100_CI_AS);
    UPDATE k SET AdSoyad=g.adSoyad,OgrenciNo=g.ogrenciNo,TcKimlik=g.kimlik,Bolum=g.bolum
    FROM dbo.Kullanicilar k JOIN #Girdi g ON k.EpostaAnahtari=g.eposta COLLATE Latin1_General_100_CI_AS;
    SELECT k.Id OgrenciId,g.* INTO #Profil FROM #Girdi g JOIN dbo.Kullanicilar k ON k.EpostaAnahtari=g.eposta COLLATE Latin1_General_100_CI_AS;
    UPDATE p SET KullaniciAdi=g.kullaniciAdi,OgrenciNo=g.ogrenciNo,Kimlik=g.kimlik,Uyruk=g.uyruk,Dogum=g.dogum,
        Telefon=g.telefon,Mahalle=g.mahalle,CaddeSokak=g.caddeSokak,BinaNo=g.binaNo,DaireNo=g.daireNo,
        Ilce=g.ilce,Il=g.il,TeslimYili=g.teslimYili,OncekiGun=g.oncekiGun,Saglik=g.saglik
    FROM staj.Profiller p JOIN #Profil g ON p.OgrenciId=g.OgrenciId;
    INSERT staj.Profiller(OgrenciId,KullaniciAdi,OgrenciNo,Kimlik,Uyruk,Dogum,Telefon,Mahalle,CaddeSokak,BinaNo,DaireNo,Ilce,Il,TeslimYili,OncekiGun,Saglik)
        SELECT OgrenciId,kullaniciAdi,ogrenciNo,kimlik,uyruk,dogum,telefon,mahalle,caddeSokak,binaNo,daireNo,ilce,il,teslimYili,oncekiGun,saglik FROM #Profil g
        WHERE NOT EXISTS(SELECT 1 FROM staj.Profiller p WHERE p.OgrenciId=g.OgrenciId);
    COMMIT;
END;
GO
