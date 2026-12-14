-- Yalnız Test-Final.ps1 tarafından oluşturulan boş deneme veritabanında çalıştırın.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT LIKE N'StajFinalTest[_]%' THROW 51100,N'Test için geçici StajFinalTest_ veritabanı gerekir.',1;
IF (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261122000000_FinalVeritabani')<>1 THROW 51101,N'Final migration uygulanmamış.',1;
IF (SELECT SUM(GunPayi) FROM staj.StajGunleri('20261026','20261030',31))<>3.5 THROW 51102,N'28 ve 29 Ekim hesabı yanlış.',1;
IF (SELECT COUNT(*) FROM staj.Tatiller WHERE Tarih='20270519')<>1 THROW 51103,N'Çakışan tatil iki kez düşülüyor.',1;
IF staj.FormUygun(N'https://docs.google.com/forms/d/e/ornek/viewform?usp=abc')<>1 OR staj.FormUygun(N'https://forms.gle/Ornek')<>1
    OR staj.FormUygun(N'https://docs.google.com.example.org/forms/d/x/viewform')<>0 THROW 51104,N'Form adresi denetimi başarısız.',1;
DECLARE @admin int,@ogr int,@hatalı int,@itiraz int,@dogru int,@tekrar int,@redSonrasi int,@islem uniqueidentifier=NEWID(),@yukleme uniqueidentifier=NEWID();
DECLARE @url nvarchar(256)=N'https://forms.gle/ProlabTest',@ham nvarchar(max)=N'Yapay OCR test çıktısı';
DECLARE @profil nvarchar(max)=N'{"kullaniciAdi":"finaltest","adSoyad":"Deneme Öğrenci","eposta":"final-ogrenci@example.invalid","telefon":"+90 000 000 00 01","kimlik":"99000000001","uyruk":"YABANCI","ogrenciNo":"026000001","dogum":"2002-01-01","mahalle":"A","caddeSokak":"B Sokak","binaNo":"3","daireNo":"4","ilce":"İzmit","il":"Kocaeli","bolum":"Yazılım","teslimYili":2026,"oncekiGun":0,"saglik":"Örnek statü","sifreHash":"$2a$10$N9qo8uLOickgx2ZMRZoMyeIjZAgcfl7p92ldGxad68LJZdL17lhWy"}';
BEGIN TRY
    BEGIN TRAN;
    INSERT dbo.Kullanicilar(Discriminator,AdSoyad,Eposta,HataliGirisSayisi,HesapKilitliMi) VALUES(N'Admin',N'Test Yönetici',N'final-admin@example.invalid',0,0);
    SET @admin=CONVERT(int,SCOPE_IDENTITY());
    DECLARE @dizi nvarchar(max)=N'['+@profil+N']';
    EXEC staj.ProfilleriAktar @admin,@dizi;
    EXEC staj.ProfilleriAktar @admin,@dizi;
    SELECT @ogr=Id FROM dbo.Kullanicilar WHERE Eposta=N'final-ogrenci@example.invalid';
    IF @ogr IS NULL OR (SELECT COUNT(*) FROM staj.Profiller WHERE OgrenciId=@ogr)<>1 THROW 51105,N'Profil içe aktarma başarısız.',1;
    -- 1) Hatalı evrak senaryosu
    EXEC staj.BasvuruKaydet @ogr,N'/uploads/ilk.png',@url,2026,N'Güz','20261001','20261026','20261030',31,@hatalı OUTPUT;
    EXEC staj.IncelemeyiBaslat @hatalı;
    DECLARE @q uniqueidentifier=NEWID();
    EXEC staj.OcrKaydet @hatalı,@q,N'Okunamadı',N'{}';
    IF NOT EXISTS(SELECT 1 FROM staj.vBasvuruOzet WHERE EvrakId=@hatalı AND Durum=N'Hatalı / Eksik' AND HataSayisi>0 AND OnerilenTeslim='20260926')
        THROW 51106,N'Eksik evrak raporu başarısız.',1;
    IF NOT EXISTS(SELECT 1 FROM staj.Bulgular b JOIN staj.Raporlar r ON r.RaporId=b.RaporId WHERE r.EvrakId=@hatalı AND Kod='TESLIM_30')
        THROW 51107,N'30 günlük teslim süresi denetlenmedi.',1;
    IF EXISTS(SELECT 1 FROM staj.TeslimIsleri WHERE EvrakId=@hatalı) THROW 51108,N'Hatalı evrak için dış teslim oluşturuldu.',1;
    -- 2) Öğrenci eşleşme itirazı senaryosu
    EXEC staj.BasvuruKaydet @ogr,N'/uploads/itiraz.pdf',@url,2026,N'Güz','20260926','20261026','20261030',31,@itiraz OUTPUT,@hatalı;
    EXEC staj.IncelemeyiBaslat @itiraz;
    DECLARE @alan nvarchar(max)=N'{"belgeTuru":"EK-16","staj":{"baslangic":"2026-10-26","bitis":"2026-10-30","teslim":"2026-09-26","ogretimYili":"2026-2027","donem":"Güz","gun":3.5},"isveren":{"unvan":"Test Ltd.","yetkili":"Yetkili","mahalle":"A","caddeSokak":"B","binaNo":"1","daireNo":"2","ilce":"İzmit","il":"Kocaeli","telefon":"+90 000 000 00 02","eposta":"firma@example.invalid","muhendisSayisi":2},"onay":{"ogrenciOnayDolu":false,"danismanOnayDolu":false,"isverenImza":true,"isverenKase":true}}';
    DECLARE @snapshot nvarchar(max)=(SELECT ProfilJson FROM staj.Basvurular WHERE EvrakId=@itiraz);
    SET @alan=JSON_MODIFY(@alan,'$.ogrenci',JSON_QUERY(@snapshot));
    DECLARE @qItiraz uniqueidentifier=NEWID();
    EXEC staj.OcrKaydet @itiraz,@qItiraz,@ham,@alan;
    IF NOT EXISTS(SELECT 1 FROM staj.vBasvuruOzet WHERE EvrakId=@itiraz AND Durum=N'Onaylandı' AND OgrenciTeyitDurumu='BEKLIYOR')
        THROW 51118,N'OCR sonrası belge öğrenci teyidini beklemedi.',1;
    IF NOT EXISTS(SELECT 1 FROM staj.EslesmeDetaylari d JOIN staj.Raporlar r ON r.RaporId=d.RaporId WHERE r.EvrakId=@itiraz AND d.EslesiyorMu=1)
        THROW 51119,N'Eşleşme detayları kaydedilmedi.',1;
    EXEC staj.EslesmeTeyitEt @ogr,@itiraz,0,N'Adresteki daire numarasını kontrol edeceğim';
    IF NOT EXISTS(SELECT 1 FROM staj.vBasvuruOzet WHERE EvrakId=@itiraz AND Durum=N'Hatalı / Eksik' AND OgrenciTeyitDurumu='ITIRAZ_EDILDI')
        THROW 51120,N'Öğrenci eşleşme itirazı başarısız.',1;
    -- 3) Düzeltme + öğrenci eşleşme teyidi ile tamamlanma senaryosu
    EXEC staj.BasvuruKaydet @ogr,N'/uploads/duzeltme.pdf',@url,2026,N'Güz','20260926','20261026','20261030',31,@dogru OUTPUT,@itiraz,NULL,@yukleme;
    EXEC staj.BasvuruKaydet @ogr,N'/uploads/duzeltme.pdf',@url,2026,N'Güz','20260926','20261026','20261030',31,@tekrar OUTPUT,@itiraz,NULL,@yukleme;
    IF @tekrar<>@dogru THROW 51109,N'Tekrar yükleme çift kayıt oluşturdu.',1;
    EXEC staj.IncelemeyiBaslat @dogru;
    EXEC staj.OcrKaydet @dogru,@islem,@ham,@alan;
    EXEC staj.OcrKaydet @dogru,@islem,@ham,@alan;
    IF EXISTS(SELECT 1 FROM staj.TeslimIsleri WHERE EvrakId=@dogru)
        THROW 51121,N'Öğrenci teyidi olmadan dış teslim işi açıldı.',1;
    EXEC staj.EslesmeTeyitEt @ogr,@dogru,1,N'Bilgilerim doğru';
    IF NOT EXISTS(SELECT 1 FROM staj.vTamamlananlar WHERE EvrakId=@dogru AND HataSayisi=0 AND HesaplananGun=3.5 AND OgrenciTeyitDurumu='TEYIT_EDILDI')
        THROW 51110,N'Öğrenci teyidi sonrası tamamlanma akışı başarısız.',1;
    IF NOT EXISTS(SELECT 1 FROM staj.Bulgular b JOIN staj.Raporlar r ON r.RaporId=b.RaporId WHERE r.EvrakId=@dogru AND Kod='MUHENDIS_BOLUM' AND Seviye='UYARI')
        THROW 51111,N'Mühendis bölümü uyarısı eksik.',1;
    IF (SELECT COUNT(*) FROM staj.Gecmis WHERE EvrakId=@dogru AND Olay IN(N'Yüklendi',N'İnceleniyor',N'Onaylandı',N'Öğrenci eşleşmeyi teyit etti',N'Tamamlandı'))<>5
        THROW 51112,N'Durum geçmişi eksik veya çift.',1;
    EXEC staj.Ek17Iste @admin,@dogru;
    EXEC staj.Ek17Iste @admin,@dogru;
    IF (SELECT COUNT(*) FROM staj.TeslimIsleri WHERE EvrakId=@dogru)<>2 THROW 51113,N'Form veya Ek-17 işi eksik ya da çift.',1;
    -- IsAl'ın normal sonuç kümesi de döner. İşi kendi biletinden izleriz.
    EXEC staj.IsAl 'GOOGLE_FORM';
    DECLARE @is bigint,@bilet uniqueidentifier;
    SELECT @is=IsId,@bilet=Bilet FROM staj.TeslimIsleri WHERE EvrakId=@dogru AND Tur='GOOGLE_FORM' AND Durum='CALISIYOR';
    IF @bilet IS NULL THROW 51114,N'İş alınamadı.',1;
    EXEC staj.IsSonuc @is,@bilet,'BASARILI',N'test-yanit-1';
    EXEC staj.IsSonuc @is,@bilet,'BASARILI',N'test-yanit-1';
    -- 4) Yönetici reddi, öğrenci bildirimi ve reddedilen evrağı güncelleme senaryosu
    EXEC staj.YoneticiReddet @admin,@dogru,N'İşveren kaşesi bulanık, yeniden tarayınız.';
    IF NOT EXISTS(SELECT 1 FROM staj.vBasvuruOzet WHERE EvrakId=@dogru AND Durum=N'Reddedildi' AND ReddedenAdminId=@admin)
       OR NOT EXISTS(SELECT 1 FROM staj.TeslimIsleri WHERE EvrakId=@dogru AND Tur='EK17' AND Durum='IPTAL')
        THROW 51122,N'Yönetici reddi veya bekleyen iş iptali başarısız.',1;
    IF NOT EXISTS(SELECT 1 FROM staj.Bildirimler WHERE OgrenciId=@ogr AND EvrakId=@dogru AND Tur='EVRAK_REDDEDILDI' AND OkunduMu=0)
        THROW 51123,N'Yönetici reddi bildirimi oluşmadı.',1;
    EXEC staj.BildirimOkunduIsaretle @ogr,NULL;
    IF EXISTS(SELECT 1 FROM staj.Bildirimler WHERE OgrenciId=@ogr AND OkunduMu=0)
        THROW 51124,N'Bildirim okundu işaretleme başarısız.',1;
    EXEC staj.BasvuruKaydet @ogr,N'/uploads/guncellenmis.pdf',@url,2026,N'Güz','20260926','20261026','20261030',31,@redSonrasi OUTPUT,@dogru;
    IF NOT EXISTS(SELECT 1 FROM staj.Basvurular WHERE EvrakId=@redSonrasi AND OncekiEvrakId=@dogru AND Durum=N'Yüklendi')
        THROW 51125,N'Reddedilen evrağı güncelleme başarısız.',1;
    -- 5) Tamamlanan evrak üzerinde yönetici revizyonu
    EXEC staj.IncelemeyiBaslat @redSonrasi;
    DECLARE @qSon uniqueidentifier=NEWID();
    EXEC staj.OcrKaydet @redSonrasi,@qSon,@ham,@alan;
    EXEC staj.EslesmeTeyitEt @ogr,@redSonrasi,1;
    DECLARE @yeni int;
    EXEC staj.YoneticiIslemi @admin,@redSonrasi,N'Deneme düzeltmesi',@yeni OUTPUT,N'/uploads/revizyon.docx';
    IF EXISTS(SELECT 1 FROM staj.vTamamlananlar WHERE EvrakId=@redSonrasi)
       OR NOT EXISTS(SELECT 1 FROM staj.Basvurular WHERE EvrakId=@yeni AND OncekiEvrakId=@redSonrasi AND Durum=N'Yüklendi')
        THROW 51115,N'Yönetici düzeltmesi başarısız.',1;
    -- 6) Beş başarısız girişte kilit
    DECLARE @hash nvarchar(120)=(SELECT SifreHash FROM dbo.Kullanicilar WHERE Id=@ogr),@i int=0;
    WHILE @i<5
    BEGIN
        EXEC staj.GirisSonucu N'finaltest',@hash,0;
        SET @i+=1;
    END;
    IF NOT EXISTS(SELECT 1 FROM dbo.Kullanicilar WHERE Id=@ogr AND HataliGirisSayisi=5 AND HesapKilitliMi=1)
       OR (SELECT COUNT(*) FROM staj.GirisDenemeleri WHERE KullaniciId=@ogr)<>5 THROW 51116,N'Beş başarısız giriş denetimi başarısız.',1;
    ROLLBACK;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK;
    THROW;
END CATCH;
BEGIN TRY
    EXEC staj.Ek17Iste -1,-1;
    THROW 51117,N'Yetkisiz çağrı reddedilmedi.',1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER()<>51040 THROW;
END CATCH;
SELECT N'Final veritabanı denetimleri geçti' AS Sonuc, CONVERT(nvarchar(40),SERVERPROPERTY('ProductVersion')) AS SqlServerSurumu;
