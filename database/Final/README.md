# Staj başvuruları • final veritabanı

Bu klasör, ekip uygulamasının mevcut SQL Server veritabanına final akışını ekler. Uygulama .NET 10 ve Microsoft.EntityFrameworkCore.SqlServer 10.0.13 kullanır. SQL betikleri SQL Server 2022 (16.x) veya üstünü ve en az 130 uyumluluk düzeyini gerektirir. Windows'taki varsayılan örnek (localdb)\MSSQLLocalDB, veritabanı StajDb'dir. Önceki MySQL vize betiklerini bu sunucuda çalıştırmayın.

## Kurulum ve doğrulama

1. .NET 10 SDK ile SQL Server Express LocalDB 2022 veya yenisini kurun. Modülü ekledikten sonra Visual Studio'da web projesini başlangıç projesi seçin.
2. Yerel kurulumda F5 uygulama açılışında Database.Migrate() çağrısını çalıştırır. Aynı işlemi arayüzü açmadan Araçlar → NuGet Paket Yöneticisi → Paket Yöneticisi Konsolu üzerinden doğru varsayılan projeyle Update-Database komutu yapar. Ortak bir sunucuya geçişten önce olağan veritabanı yedeğini alın.
3. Görünüm → SQL Server Object Explorer içinden sunucu → Databases → StajDb → New Query açın. Aşağıdaki sorguları çalıştırın.

~~~sql
SELECT SERVERPROPERTY('ProductVersion') AS MotorSurumu;
SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
SELECT name FROM sys.tables WHERE schema_id=SCHEMA_ID(N'staj') ORDER BY name;
SELECT * FROM staj.vTamamlananlar;
SELECT Tarih,GunPayi,Tatil FROM staj.StajGunleri('20261026','20261030',31) ORDER BY Tarih;
~~~

Son sorguda çalışılabilir süre 3,5 gündür. 28 Ekim 0,5 gün, 29 Ekim 0 gündür. Boş kurulumda tamamlananlar listesi ilk başvuru öğrenci tarafından teyit edilip tamamlanana kadar boştur.

İşlevsel testi Windows'ta PowerShell ile .csproj klasöründen çalıştırın. Test ayrı isimlerle üç geçici SQL Server veritabanı açar, yalnız kendi açtığı veritabanlarını kaldırır. NuGet'ten EF 10.0.13 aracını geçici klasöre yükler. Windows hesabının yerel örnekte veritabanı oluşturma yetkisi gerekir.

~~~powershell
.\database\Final\test\Test-Final.ps1
~~~

Test temiz kurulum, EF geçmişi olmayan vize kurulumu ve iki eski migration kaydı bulunan vize kurulumu için migration'ı iki kez uygular. Her senaryoda öğrenci içe aktarma, yanlış ve düzeltilmiş Ek-16, tekrar eden istek, yarım gün ve tatil çakışması, OCR raporu, alan bazlı eşleşme teyidi (ret ve onay), yönetici reddi, öğrenci bildirimleri ve reddedilen evrağı güncelleme, Form/Ek-17 kuyruğu, yönetici revizyonu ve beş denemede kilit denetlenir. Başarılı çalıştırmada her senaryo için GECTI satırı görünür.

## Veri modeli

| Nesne | Görev |
|---|---|
| dbo.Kullanicilar ve staj.Profiller | EF'nin öğrenci/yönetici ayrımı, hesap ve öğrencinin kimlik, iletişim, adres, bölüm, yıl ve sağlık bilgileri |
| dbo.Evraklar ve staj.Basvurular | Tek öğrenciye ait yüklemeler, her sürüm için seçilen günler, dönem, teslim tarihleri, dondurulmuş öğrenci profili, öğrenci teyit durumu ve yönetici ret bilgileri |
| staj.Raporlar, staj.Bulgular ve staj.EslesmeDetaylari | Bir evrak sürümü için en çok bir OCR raporu, ham cevap, alan bazında hata/uyarılar ve sistem-belge eşleşme karşılaştırma satırları |
| staj.Bildirimler | Öğrenciye düşen yönetici reddi, eşleşme teyidi bekleme, hatalı evrak ve tamamlanma bildirimleri |
| staj.Donemler, staj.TatilYillari ve staj.Tatiller | Akademik tarih sınırları, kapsamı bilinen yıllar ve tam/yarım günlük tatiller |
| staj.Gecmis ve staj.TeslimIsleri | Durum geçişleri, yönetici müdahalesi/reddi, öğrenci teyidi, Google Form yanıt referansı ve Ek-17 dosya referansı |
| staj.GirisDenemeleri | Bilinmeyen hesap, hatalı deneme, kilit ve başarılı girişin zaman damgalı kaydı |

Yükleme öncesinde `ornek/ogrenciler.json` içindeki beş sentetik kayıtla deneme yapılabilir. Bunlar vize verisindeki öğrenci numaralarını, ülke bilgisini ve tuzlanmış BCrypt özetlerini korur. Admin ekranı dosyanın UTF-8 içeriğini `@Ogrenciler` parametresiyle iletir. Örnek veriler kendiliğinden ana veritabanına eklenmez.

```mermaid
erDiagram
    Kullanicilar ||--o| Profiller : ogrenci
    Kullanicilar ||--o{ Evraklar : yukler
    Kullanicilar ||--o{ Bildirimler : alir
    Evraklar ||--o| Basvurular : final
    Basvurular ||--o| Raporlar : analiz
    Raporlar ||--o{ Bulgular : icerir
    Raporlar ||--o{ EslesmeDetaylari : karsilastirir
    Basvurular ||--o{ Gecmis : izlenir
    Basvurular ||--o{ TeslimIsleri : uretir
    Basvurular ||--o{ Bildirimler : olusturur
```

## Ekip kodundan çağrı sırası

| Sorumlu | Çağrı ve sonuç |
|---|---|
| Yönetici (Veri seti) | staj.ProfilleriAktar gerçek yönetici kimliği ve JSON dizisi alır. Var olan öğrenciyi e-posta üzerinden günceller, yeni hesap için C# tarafında üretilmiş BCrypt özeti ister. İçe aktarım topluca başarılı olur veya geri alınır. |
| Öğrenci yükleme servisi | staj.BasvuruKaydet öğrenci, dosya yolu, form URL'si, dönem, tarihler ve haftalık gün maskesini alır. Çıktısı EvrakId'dir. Aynı HTTP isteğinin tekrarlarında aynı IstekId kullanılmalıdır. Eski MVC yüklemesini devralmak için MevcutEvrakId; hatalı veya yönetici tarafından reddedilen belgeyi güncellemek için OncekiEvrakId verilir. |
| OCR işçisi | staj.IncelemeyiBaslat ile başlar. staj.OcrKaydet aynı işlem kimliği, ham metin, ayrıştırılmış alan nesnesi ve isteğe bağlı ek bulgu dizisini alır. Alan bazında sistem-belge karşılaştırmasını staj.EslesmeDetaylari tablosuna yazar. Hata yoksa belge `Onaylandı` statüsüne geçer ve öğrenciye eşleşme teyidi bildirimi oluşur. |
| Öğrenci eşleşme teyidi | Öğrenci staj.EslesmeGetir ile sistemdeki verisi ve belgeden okunan veriyi yan yana görür. staj.EslesmeTeyitEt ile onaylarsa (`@OnayliyorMu=1`) belge `Tamamlandı` olur ve GOOGLE_FORM işi kuyruğa alınır; itiraz ederse (`@OnayliyorMu=0`) belge `Hatalı / Eksik` olur ve yeni sürüm yüklenebilir. |
| Yönetici reddi ve bildirim | Yönetici staj.YoneticiReddet ile gerekçeli ret yapar; belge `Reddedildi` statüsüne geçer, bekleyen teslim işleri iptal edilir ve öğrenciye `EVRAK_REDDEDILDI` bildirimi düşer. Öğrenci staj.BildirimleriListele ile bildirimleri görür, staj.BildirimOkunduIsaretle ile okundu işaretler ve staj.BasvuruKaydet (`@OncekiEvrakId`) ile evrağını günceller. |
| Öğrenci ve yönetici raporları | staj.RaporGoster özet, bulgular ve eşleşme detaylarını (yöneticiye ek olarak ham OCR içeriğini) döndürür. staj.OgrenciBasvurulari öğrencinin kendi başvurularını ve okunmamış bildirim sayısını verir. staj.AdminListe dönem, biçim, durum, öğrenci numarası, tarih aralığı ve arşiv süzgeçleri sağlar. |
| Form / belge servisi | Öğrenci teyidi sonrası başvuru tamamlanınca GOOGLE_FORM işi oluşur. Yönetici staj.Ek17Iste çağırınca EK17 işi oluşur. İşçi staj.IsAl ile yükü ve bileti alır, dış işlemden sonra staj.IsSonuc ile yanıt veya dosya referansını yazar. |
| Oturum servisi | staj.GirisAdayi kullanıcı adı/e-posta üzerinden hesabı bulur. C# BCrypt.Verify çalıştırır. staj.GirisSonucu sonucunu kaydeder. BASARILI sonucunda ASP.NET Session'a dönen kimlik ve rol yazılır. Çıkışta Session.Clear() çağrılır. |

Web servisi kullanıcı kimliğini doğrulanmış oturumdan alır. SQL yordamlarına istemcinin formdan gönderdiği rolü veya yönetici kimliğini aktarmayın. Çalışma zamanı hesaplarına yalnız ihtiyaç duydukları staj_ogrenci, staj_yonetici, staj_isleyici veya staj_kimlik rolünü verin.

## Uygulama kararları

- Evrağın baytları uygulamanın dosya alanındadır. SQL dosyanın yolunu saklar ve uzantıyı denetler. Sunucu MIME, dosya imzası ve gerçek EK-16 türünü kontrol eder. OCR sonucu metin ya da görüntü servisinden gelir.
- Öğrencinin alanları, yükleme anındaki veri setiyle karşılaştırılır ve her alanın karşılaştırma sonucu staj.EslesmeDetaylari tablosuna kaydedilir. İşveren adresi mahalle, cadde/sokak, bina ve daire no, ilçe, il sırasındadır. Telefon ve e-posta zorunlu, faks isteğe bağlıdır. Öğrenci ve danışman onayı boş, işveren kaşe ve imzası dolu olmalıdır. Birden az mühendis hatadır. Bir–dört mühendis ve eksik bölüm bilgisi bir uyarıdır.
- Haftalık seçimde Pazartesi=1, Salı=2, Çarşamba=4, Perşembe=8, Cuma=16, Cumartesi=32, Pazar=64. Seçilen değerler toplanır. Tarih aralığı iki uç dahil hesaplanır. Teslim en geç başlangıçtan 30 takvim günü öncedir.
- Hazır tatil verisi 2025–2027 Türkiye takvimini kapsar. Yeni bir yıl için önce tam/yarım tatilleri girin, sonra aynı işlemde yılı TatilYillari'na ekleyin. Takvimi bulunmayan dönemde onay verilmez. Resmî yarım tatilde kalan çalışma süresi 0,5 gündür.
- Proje belgesi üniversitenin dönem başlangıç/bitiş tarihlerini vermediği için örnek sınırlar Güz için eylül–ocak, Bahar için şubat–haziran, Yaz için temmuz–ağustostur. Kurum takvimine göre staj.Donemler tablosunu güncelleyin.
- Hatalı veya reddedilen dosyanın raporu ve ret gerekçesi korunur; düzeltme/güncelleme yeni bir EvrakId alır ve `OncekiEvrakId` ile eski sürüme bağlanır. Onay, öğrenci teyidi ve tamamlanma ayrı geçmiş kayıtlarıdır. Yönetici gerekçeli düzeltmede yeni sürüm açar, silmede arşive alır. Tamamlananlar görünümü arşivlenenleri çıkarır.
- Migration mevcut vize öğrenci ve evraklarını korur. Eski belgeler doğrulanmış gibi işaretlenmez. Eski veride sahipsiz evrak veya çakışan e-posta bulunursa geçiş hata verip durur.

Takvim kaynakları: Türkiye Bankalar Birliği tatil günleri · 2026–2027 tatil listesi. Kurulum için EF Core migration uygulama.
