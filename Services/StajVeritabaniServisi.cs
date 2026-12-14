using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace StajYönetimSistemi.Services
{
    public record OgrenciKayitIstegi(
        string KullaniciAdi,
        string AdSoyad,
        string Eposta,
        string SifreHash,
        string Kimlik,
        string Uyruk,
        string OgrenciNo,
        DateTime DogumTarihi,
        string Telefon,
        string Mahalle,
        string CaddeSokak,
        string BinaNo,
        string DaireNo,
        string Ilce,
        string Il,
        string Bolum,
        short TeslimYili,
        short OncekiGun,
        string Saglik);

    public record GirisSonucu(bool Basarili, int? KullaniciId, string? Rol, string? HataMesaji);

    public record BasvuruKayitIstegi(
        int OgrenciId,
        int EvrakId,
        string KurumAdi,
        string? KurumYetkili,
        string? KurumAdres,
        string? KurumTelefon,
        string? KurumEposta,
        DateTime BaslangicTarihi,
        DateTime BitisTarihi,
        byte StajGunMaske,
        short AkademikYil,
        string Donem,
        int? MuhendisSayisi);

    public record Ek17Verisi(
        string AdSoyad,
        string TcKimlik,
        string OgrenciNo,
        string Bolum,
        string Telefon,
        string DogumTarihi,
        string SaglikStatusu,
        string KurumAdi,
        string BaslangicTarihi,
        string BitisTarihi,
        int ToplamGun);

    public class StajVeritabaniServisi
    {
        private readonly string _baglantiCumlesi;

        public StajVeritabaniServisi(IConfiguration configuration)
        {
            _baglantiCumlesi = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("DefaultConnection bağlantı cümlesi bulunamadı.");
        }

        public SqlConnection BaglantiAc() => new(_baglantiCumlesi);

        public async Task OgrenciKaydetAsync(OgrenciKayitIstegi k)
        {
            string normalizeUyruk = k.Uyruk.Trim().Equals("T.C.", StringComparison.OrdinalIgnoreCase)
                || k.Uyruk.Trim().Equals("TC", StringComparison.OrdinalIgnoreCase)
                || k.Uyruk.Trim().Equals("Türkiye", StringComparison.OrdinalIgnoreCase)
                ? "TC"
                : k.Uyruk.Trim();

            await using var conn = BaglantiAc();
            await conn.OpenAsync();
            await using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            try
            {
                const string kullaniciSql = """
                    INSERT INTO dbo.Kullanicilar
                        (Discriminator, AdSoyad, Eposta, SifreHash, HataliGirisSayisi, HesapKilitliMi, OgrenciNo, TcKimlik, Bolum)
                    OUTPUT INSERTED.Id
                    VALUES
                        (N'Ogrenci', @AdSoyad, @Eposta, @SifreHash, 0, 0, @OgrenciNo, @Kimlik, @Bolum);
                    """;

                int yeniId;
                await using (var cmd1 = new SqlCommand(kullaniciSql, conn, tx))
                {
                    cmd1.Parameters.AddWithValue("@AdSoyad", k.AdSoyad.Trim());
                    cmd1.Parameters.AddWithValue("@Eposta", k.Eposta.Trim());
                    cmd1.Parameters.AddWithValue("@SifreHash", k.SifreHash);
                    cmd1.Parameters.AddWithValue("@OgrenciNo", k.OgrenciNo.Trim());
                    cmd1.Parameters.AddWithValue("@Kimlik", k.Kimlik.Trim());
                    cmd1.Parameters.AddWithValue("@Bolum", k.Bolum.Trim());
                    yeniId = (int)(await cmd1.ExecuteScalarAsync()
                        ?? throw new InvalidOperationException("Kullanıcı ID alınamadı."));
                }

                const string profilSql = """
                    INSERT INTO staj.Profiller
                        (OgrenciId, KullaniciAdi, Kimlik, OgrenciNo, Uyruk, Dogum, Telefon,
                         Mahalle, CaddeSokak, BinaNo, DaireNo, Ilce, Il, TeslimYili, OncekiGun, Saglik)
                    VALUES
                        (@OgrenciId, @KullaniciAdi, @Kimlik, @OgrenciNo, @Uyruk, @Dogum, @Telefon,
                         @Mahalle, @CaddeSokak, @BinaNo, @DaireNo, @Ilce, @Il, @TeslimYili, @OncekiGun, @Saglik);
                    """;

                await using (var cmd2 = new SqlCommand(profilSql, conn, tx))
                {
                    cmd2.Parameters.AddWithValue("@OgrenciId", yeniId);
                    cmd2.Parameters.AddWithValue("@KullaniciAdi", k.KullaniciAdi.Trim());
                    cmd2.Parameters.AddWithValue("@Kimlik", k.Kimlik.Trim());
                    cmd2.Parameters.AddWithValue("@OgrenciNo", k.OgrenciNo.Trim());
                    cmd2.Parameters.AddWithValue("@Uyruk", normalizeUyruk);
                    cmd2.Parameters.AddWithValue("@Dogum", k.DogumTarihi.Date);
                    cmd2.Parameters.AddWithValue("@Telefon", k.Telefon.Trim());
                    cmd2.Parameters.AddWithValue("@Mahalle", k.Mahalle.Trim());
                    cmd2.Parameters.AddWithValue("@CaddeSokak", k.CaddeSokak.Trim());
                    cmd2.Parameters.AddWithValue("@BinaNo", k.BinaNo.Trim());
                    cmd2.Parameters.AddWithValue("@DaireNo", k.DaireNo.Trim());
                    cmd2.Parameters.AddWithValue("@Ilce", k.Ilce.Trim());
                    cmd2.Parameters.AddWithValue("@Il", k.Il.Trim());
                    cmd2.Parameters.AddWithValue("@TeslimYili", k.TeslimYili);
                    cmd2.Parameters.AddWithValue("@OncekiGun", k.OncekiGun);
                    cmd2.Parameters.AddWithValue("@Saglik", k.Saglik.Trim());
                    await cmd2.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        public async Task<GirisSonucu> GirisDogrulaAsync(string tanimlayiciGirdi, string duzSifre)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();

            string tanimlayici = tanimlayiciGirdi.Trim();

            const string sql = """
                SELECT TOP 1 k.Id, k.Discriminator, k.SifreHash, k.HataliGirisSayisi, k.HesapKilitliMi
                FROM dbo.Kullanicilar k
                LEFT JOIN staj.Profiller p ON p.OgrenciId = k.Id
                WHERE k.EpostaAnahtari = @Tanimlayici COLLATE Latin1_General_100_CI_AS
                   OR p.KullaniciAdi = @Tanimlayici
                   OR (k.Discriminator = N'Admin' AND @Tanimlayici = N'admin_demo' AND k.EpostaAnahtari = N'admin@example.invalid');
                """;

            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Tanimlayici", tanimlayici);

            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync())
            {
                await r.CloseAsync();
                await GirisLogYazAsync(conn, null, tanimlayici, "BULUNAMADI");
                return new GirisSonucu(false, null, null, "Kullanıcı adı/e-posta veya şifre hatalı.");
            }

            int id = r.GetInt32(0);
            string rol = r.GetString(1);
            string kayitliHash = r.IsDBNull(2) ? "" : r.GetString(2);
            int hataliSayisi = r.GetInt32(3);
            bool kilitli = r.GetBoolean(4);
            await r.CloseAsync();

            if (kilitli)
            {
                await GirisLogYazAsync(conn, id, tanimlayici, "KILITLI");
                return new GirisSonucu(false, null, null, "Hesabınız 5 hatalı giriş denemesi nedeniyle kilitlenmiştir.");
            }

            if (!SifreHelper.Dogrula(duzSifre, kayitliHash))
            {
                int yeniHata = hataliSayisi + 1;
                bool simdiKilitle = yeniHata >= 5;
                const string updHata = """
                    UPDATE dbo.Kullanicilar
                    SET HataliGirisSayisi = @Hata, HesapKilitliMi = @Kilit
                    WHERE Id = @Id;
                    """;
                await using var uCmd = new SqlCommand(updHata, conn);
                uCmd.Parameters.AddWithValue("@Hata", yeniHata);
                uCmd.Parameters.AddWithValue("@Kilit", simdiKilitle);
                uCmd.Parameters.AddWithValue("@Id", id);
                await uCmd.ExecuteNonQueryAsync();

                await GirisLogYazAsync(conn, id, tanimlayici, simdiKilitle ? "KILITLI" : "HATALI");

                int kalan = Math.Max(0, 5 - yeniHata);
                return new GirisSonucu(false, null, null,
                    simdiKilitle
                        ? "5 kez hatalı şifre girildi. Hesabınız güvenlik nedeniyle kilitlendi."
                        : $"Kullanıcı adı/e-posta veya şifre hatalı. (Kalan deneme hakkı: {kalan})");
            }

            const string resetSql = "UPDATE dbo.Kullanicilar SET HataliGirisSayisi = 0 WHERE Id = @Id;";
            await using (var rCmd = new SqlCommand(resetSql, conn))
            {
                rCmd.Parameters.AddWithValue("@Id", id);
                await rCmd.ExecuteNonQueryAsync();
            }

            await GirisLogYazAsync(conn, id, tanimlayici, "BASARILI");
            return new GirisSonucu(true, id, rol, null);
        }

        private static async Task GirisLogYazAsync(SqlConnection conn, int? kullaniciId, string tanimlayici, string sonuc)
        {
            const string logSql = """
                IF OBJECT_ID(N'staj.GirisDenemeleri', N'U') IS NOT NULL
                    INSERT INTO staj.GirisDenemeleri (KullaniciId, Tanimlayici, Sonuc)
                    VALUES (@KullaniciId, @Tanimlayici, @Sonuc);
                """;
            await using var logCmd = new SqlCommand(logSql, conn);
            logCmd.Parameters.AddWithValue("@KullaniciId", (object?)kullaniciId ?? DBNull.Value);
            logCmd.Parameters.AddWithValue("@Tanimlayici", tanimlayici);
            logCmd.Parameters.AddWithValue("@Sonuc", sonuc);
            await logCmd.ExecuteNonQueryAsync();
        }

        public async Task ProfilleriAktarAsync(int adminId, string ogrencilerJson)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("staj.ProfilleriAktar", conn)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@AdminId", adminId);
            cmd.Parameters.AddWithValue("@Ogrenciler", ogrencilerJson);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<int> Ek16BasvuruOlusturVeInceleAsync(
            int ogrenciId,
            string dosyaYolu,
            string? googleFormUrl,
            short akademikYil,
            string donem,
            DateTime teslimTarihi,
            DateTime baslangicTarihi,
            DateTime bitisTarihi,
            byte haftaMaskesi,
            Ek16OkunanVeri ocr,
            int? oncekiEvrakId = null,
            List<(string Seviye, string Alan, string Aciklama)>? ekstraBulgular = null,
            int? formMuhendisSayisi = null)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();

            int evrakId;
            await using (var cmd = new SqlCommand("staj.BasvuruKaydet", conn) { CommandType = CommandType.StoredProcedure })
            {
                cmd.Parameters.AddWithValue("@OgrenciId", ogrenciId);
                cmd.Parameters.AddWithValue("@DosyaYolu", dosyaYolu);
                cmd.Parameters.AddWithValue("@FormUrl", string.IsNullOrWhiteSpace(googleFormUrl) ? DBNull.Value : googleFormUrl.Trim());
                cmd.Parameters.AddWithValue("@Yil", akademikYil);
                cmd.Parameters.AddWithValue("@Donem", donem);
                cmd.Parameters.AddWithValue("@Teslim", teslimTarihi.Date);
                cmd.Parameters.AddWithValue("@Baslangic", baslangicTarihi.Date);
                cmd.Parameters.AddWithValue("@Bitis", bitisTarihi.Date);
                cmd.Parameters.AddWithValue("@HaftaMaskesi", haftaMaskesi);
                var outParam = new SqlParameter("@EvrakId", SqlDbType.Int) { Direction = ParameterDirection.Output };
                cmd.Parameters.Add(outParam);
                cmd.Parameters.AddWithValue("@OncekiEvrakId", (object?)oncekiEvrakId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@MevcutEvrakId", DBNull.Value);
                cmd.Parameters.AddWithValue("@IstekId", Guid.NewGuid());

                await cmd.ExecuteNonQueryAsync();
                evrakId = (int)outParam.Value;
            }

            await using (var incCmd = new SqlCommand("staj.IncelemeyiBaslat", conn) { CommandType = CommandType.StoredProcedure })
            {
                incCmd.Parameters.AddWithValue("@EvrakId", evrakId);
                await incCmd.ExecuteNonQueryAsync();
            }

            await OcrKaydetIcAsync(conn, evrakId, ocr, teslimTarihi, akademikYil, donem, ekstraBulgular, formMuhendisSayisi);
            return evrakId;
        }

        public static byte GunlerdenMaskeUret(IEnumerable<string>? gunler)
        {
            if (gunler == null) return 31;
            int maske = 0;
            foreach (var g in gunler)
            {
                maske |= g.Trim() switch
                {
                    "Pazartesi" => 1,
                    "Salı" or "Sali" => 2,
                    "Çarşamba" or "Carsamba" => 4,
                    "Perşembe" or "Persembe" => 8,
                    "Cuma" => 16,
                    "Cumartesi" => 32,
                    "Pazar" => 64,
                    _ => 0
                };
            }
            return (byte)(maske == 0 ? 31 : maske);
        }

        public static bool OgretimDonemiDogrula(
            string? ogretimYiliDonem,
            DateTime baslangic,
            DateTime bitis,
            out short akademikYil,
            out string donem,
            out string? hata)
        {
            akademikYil = 0;
            donem = string.Empty;
            hata = null;

            if (string.IsNullOrWhiteSpace(ogretimYiliDonem))
            {
                hata = "Öğretim yılı ve dönemi '2025-2026 Bahar' formatında girilmelidir.";
                return false;
            }

            var m = Regex.Match(
                ogretimYiliDonem.Trim(),
                @"^(\d{4})-(\d{4})\s+(Güz|Bahar|Yaz)$",
                RegexOptions.IgnoreCase);

            if (!m.Success)
            {
                hata = "Öğretim yılı/dönemi 'YYYY-YYYY Güz|Bahar|Yaz' (ör. 2025-2026 Bahar) formatında olmalıdır.";
                return false;
            }

            short yil1 = short.Parse(m.Groups[1].Value);
            short yil2 = short.Parse(m.Groups[2].Value);
            if (yil2 != yil1 + 1)
            {
                hata = $"Öğretim yılı ardışık olmalıdır ({yil1}-{yil1 + 1} beklenirken {yil1}-{yil2} girildi).";
                return false;
            }

            var tr = new CultureInfo("tr-TR");
            donem = char.ToUpper(m.Groups[3].Value[0], tr) + m.Groups[3].Value[1..].ToLower(tr);
            akademikYil = yil1;

            (DateTime ilkSinir, DateTime sonSinir) = donem switch
            {
                "Güz" => (new DateTime(yil1, 9, 1), new DateTime(yil2, 1, 31)),
                "Bahar" => (new DateTime(yil2, 2, 1), new DateTime(yil2, 6, 30)),
                "Yaz" => (new DateTime(yil2, 7, 1), new DateTime(yil2, 8, 31)),
                _ => (DateTime.MinValue, DateTime.MaxValue)
            };

            if (baslangic.Date < ilkSinir || bitis.Date > sonSinir)
            {
                hata = $"{yil1}-{yil2} {donem} dönemi için staj tarihleri {ilkSinir:dd.MM.yyyy} - {sonSinir:dd.MM.yyyy} aralığında olmalıdır.";
                return false;
            }

            return true;
        }

        public async Task BasvuruKaydetAsync(BasvuruKayitIstegi b)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();

            string dosyaYolu = "/uploads/evraklar/manuel_basvuru.pdf";
            string? formUrl = null;
            if (b.EvrakId > 0)
            {
                const string evrakSql = "SELECT DosyaYolu, GoogleFormUrl FROM dbo.Evraklar WHERE Id = @Id AND OgrenciId = @Oid;";
                await using var eCmd = new SqlCommand(evrakSql, conn);
                eCmd.Parameters.AddWithValue("@Id", b.EvrakId);
                eCmd.Parameters.AddWithValue("@Oid", b.OgrenciId);
                await using var r = await eCmd.ExecuteReaderAsync();
                if (await r.ReadAsync())
                {
                    dosyaYolu = r.IsDBNull(0) ? dosyaYolu : r.GetString(0);
                    formUrl = r.IsDBNull(1) ? null : r.GetString(1);
                }
            }

            await using var cmd = new SqlCommand("staj.BasvuruKaydet", conn) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.AddWithValue("@OgrenciId", b.OgrenciId);
            cmd.Parameters.AddWithValue("@DosyaYolu", dosyaYolu);
            cmd.Parameters.AddWithValue("@FormUrl", string.IsNullOrWhiteSpace(formUrl) ? DBNull.Value : formUrl);
            cmd.Parameters.AddWithValue("@Yil", b.AkademikYil);
            cmd.Parameters.AddWithValue("@Donem", b.Donem);
            cmd.Parameters.AddWithValue("@Teslim", DateTime.Today);
            cmd.Parameters.AddWithValue("@Baslangic", b.BaslangicTarihi.Date);
            cmd.Parameters.AddWithValue("@Bitis", b.BitisTarihi.Date);
            cmd.Parameters.AddWithValue("@HaftaMaskesi", b.StajGunMaske);
            var outParam = new SqlParameter("@EvrakId", SqlDbType.Int) { Direction = ParameterDirection.Output };
            cmd.Parameters.Add(outParam);
            cmd.Parameters.AddWithValue("@OncekiEvrakId", DBNull.Value);
            cmd.Parameters.AddWithValue("@MevcutEvrakId", b.EvrakId > 0 ? b.EvrakId : DBNull.Value);
            cmd.Parameters.AddWithValue("@IstekId", Guid.NewGuid());
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task OcrKaydetAsync(int evrakId, Ek16OkunanVeri ocr, DateTime teslimTarihi, short yil, string donem)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();
            await OcrKaydetIcAsync(conn, evrakId, ocr, teslimTarihi, yil, donem);
        }

        private static async Task OcrKaydetIcAsync(SqlConnection conn, int evrakId, Ek16OkunanVeri ocr, DateTime teslimTarihi, short yil, string donem, List<(string Seviye, string Alan, string Aciklama)>? ekstraBulgular = null, int? formMuhendisSayisi = null)
        {
            short profilTeslimYili = yil;
            short profilOncekiGun = 0;
            const string profilBilgiSql = """
                SELECT p.TeslimYili, p.OncekiGun
                FROM staj.Profiller p
                JOIN dbo.Evraklar e ON e.OgrenciId = p.OgrenciId
                WHERE e.Id = @EvrakId;
                """;
            await using (var pCmd = new SqlCommand(profilBilgiSql, conn))
            {
                pCmd.Parameters.AddWithValue("@EvrakId", evrakId);
                await using var pr = await pCmd.ExecuteReaderAsync();
                if (await pr.ReadAsync())
                {
                    profilTeslimYili = pr.GetInt16(0);
                    profilOncekiGun = pr.GetInt16(1);
                }
            }

            var alanlarObj = new
            {
                belgeTuru = "EK-16",
                ogrenci = new
                {
                    adSoyad = ocr.AdSoyad,
                    kimlik = ocr.TcKimlik,
                    uyruk = ocr.Uyruk,
                    ogrenciNo = ocr.OgrenciNo,
                    eposta = ocr.Eposta,
                    telefon = ocr.TelefonNo,
                    dogum = ocr.DogumTarihi,
                    mahalle = ocr.OgrenciAdresParcalari?.Mahalle,
                    caddeSokak = ocr.OgrenciAdresParcalari?.CaddeSokak,
                    binaNo = ocr.OgrenciAdresParcalari?.BinaNo,
                    daireNo = ocr.OgrenciAdresParcalari?.DaireNo,
                    ilce = ocr.OgrenciAdresParcalari?.Ilce,
                    il = ocr.OgrenciAdresParcalari?.Il,
                    bolum = ocr.Bolum,
                    teslimYili = (int)profilTeslimYili,
                    oncekiGun = (int)profilOncekiGun,
                    saglik = ocr.SaglikYardimiStatusu
                },
                staj = new
                {
                    teslim = teslimTarihi.ToString("yyyy-MM-dd"),
                    baslangic = ocr.BelgedekiBaslangicTarihi?.ToString("yyyy-MM-dd"),
                    bitis = ocr.BelgedekiBitisTarihi?.ToString("yyyy-MM-dd"),
                    ogretimYili = ocr.OgretimYili ?? $"{yil}-{yil + 1}",
                    donem = ocr.OgretimYariyili ?? donem,
                    gun = ocr.BelgedekiStajGunu
                },
                isveren = new
                {
                    unvan = ocr.KurumAdi,
                    yetkili = ocr.KurumYetkili,
                    mahalle = ocr.KurumAdresParcalari?.Mahalle,
                    caddeSokak = ocr.KurumAdresParcalari?.CaddeSokak,
                    binaNo = ocr.KurumAdresParcalari?.BinaNo,
                    daireNo = ocr.KurumAdresParcalari?.DaireNo,
                    ilce = ocr.KurumAdresParcalari?.Ilce,
                    il = ocr.KurumAdresParcalari?.Il,
                    telefon = ocr.KurumTelefon,
                    eposta = ocr.KurumEposta,
                    muhendisSayisi = ocr.MuhendisSayisi ?? formMuhendisSayisi,
                    mezunBolum = ocr.MuhendisMezunBolum
                },
                onay = new
                {
                    ogrenciOnayDolu = ocr.OgrenciOnayiDoluMu,
                    danismanOnayDolu = ocr.DanismanOnayiDoluMu,
                    isverenImza = ocr.IsverenImzaDoluMu,
                    isverenKase = ocr.IsverenKaseDoluMu
                }
            };

            var birlesikBulgular = ocr.EkBulgular
                .Select(b => new { seviye = b.Seviye, alan = b.Alan, aciklama = b.Aciklama })
                .ToList();
            if (ekstraBulgular != null)
            {
                foreach (var eb in ekstraBulgular)
                {
                    if (!birlesikBulgular.Any(x => x.alan == eb.Alan && x.aciklama == eb.Aciklama))
                        birlesikBulgular.Add(new { seviye = eb.Seviye, alan = eb.Alan, aciklama = eb.Aciklama });
                }
            }
            var ekBulgularJson = JsonSerializer.Serialize(birlesikBulgular);
            var alanlarJson = JsonSerializer.Serialize(alanlarObj);
            var hamMetin = string.IsNullOrWhiteSpace(ocr.HamMetin) ? "(Okunabilir metin bulunamadı)" : ocr.HamMetin;

            await using var cmd = new SqlCommand("staj.OcrKaydet", conn) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.AddWithValue("@EvrakId", evrakId);
            cmd.Parameters.AddWithValue("@IslemId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("@Ham", hamMetin);
            cmd.Parameters.AddWithValue("@Alanlar", alanlarJson);
            cmd.Parameters.AddWithValue("@EkBulgular", ekBulgularJson);

            await cmd.ExecuteNonQueryAsync();
        }

        public async Task YoneticiDurumGuncelleAsync(int adminId, int evrakId, string yeniDurum, string? aciklama = null)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("staj.YoneticiDurumGuncelle", conn) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.AddWithValue("@AdminId", adminId);
            cmd.Parameters.AddWithValue("@EvrakId", evrakId);
            cmd.Parameters.AddWithValue("@YeniDurum", yeniDurum);
            cmd.Parameters.AddWithValue("@Aciklama", (object?)aciklama ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task YoneticiReddetAsync(int adminId, int evrakId, string redNedeni)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("staj.YoneticiReddet", conn) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.AddWithValue("@AdminId", adminId);
            cmd.Parameters.AddWithValue("@EvrakId", evrakId);
            cmd.Parameters.AddWithValue("@RedNedeni", redNedeni);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<Ek17Verisi?> Ek17VerileriniDoldurAsync(int evrakId)
        {
            await using var conn = BaglantiAc();
            await conn.OpenAsync();

            const string sql = """
                SELECT
                    k.AdSoyad,
                    p.Kimlik,
                    p.OgrenciNo,
                    k.Bolum,
                    p.Telefon,
                    CONVERT(varchar(10), p.Dogum, 104) AS Dogum,
                    p.Saglik,
                    COALESCE(JSON_VALUE(r.Alanlar, '$.isveren.unvan'), N'') AS KurumAdi,
                    CONVERT(varchar(10), b.Baslangic, 104) AS Baslangic,
                    CONVERT(varchar(10), b.Bitis, 104) AS Bitis,
                    CAST(COALESCE(r.HesaplananGun, 0) AS int) AS ToplamGun
                FROM staj.Basvurular b
                JOIN dbo.Evraklar e ON e.Id = b.EvrakId
                JOIN dbo.Kullanicilar k ON k.Id = e.OgrenciId
                JOIN staj.Profiller p ON p.OgrenciId = k.Id
                LEFT JOIN staj.Raporlar r ON r.EvrakId = b.EvrakId
                WHERE b.EvrakId = @EvrakId;
                """;

            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@EvrakId", evrakId);
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;

            return new Ek17Verisi(
                AdSoyad: r.IsDBNull(0) ? "" : r.GetString(0),
                TcKimlik: r.IsDBNull(1) ? "" : r.GetString(1),
                OgrenciNo: r.IsDBNull(2) ? "" : r.GetString(2),
                Bolum: r.IsDBNull(3) ? "" : r.GetString(3),
                Telefon: r.IsDBNull(4) ? "" : r.GetString(4),
                DogumTarihi: r.IsDBNull(5) ? "" : r.GetString(5),
                SaglikStatusu: r.IsDBNull(6) ? "" : r.GetString(6),
                KurumAdi: r.IsDBNull(7) ? "" : r.GetString(7),
                BaslangicTarihi: r.IsDBNull(8) ? "" : r.GetString(8),
                BitisTarihi: r.IsDBNull(9) ? "" : r.GetString(9),
                ToplamGun: r.IsDBNull(10) ? 0 : r.GetInt32(10)
            );
        }
    }
}