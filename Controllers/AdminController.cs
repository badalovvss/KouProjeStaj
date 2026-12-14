using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using StajYönetimSistemi.Data;
using StajYönetimSistemi.Filters;
using StajYönetimSistemi.Models;
using StajYönetimSistemi.Services;

namespace StajYönetimSistemi.Controllers
{
    public class AdminBasvuruListeItem
    {
        public int EvrakId { get; set; }
        public string OgrenciAdSoyad { get; set; } = string.Empty;
        public string OgrenciNo { get; set; } = string.Empty;
        public string DosyaAdi { get; set; } = string.Empty;
        public string DosyaYolu { get; set; } = string.Empty;
        public string GoogleFormUrl { get; set; } = string.Empty;
        public DateTime YuklemeTarihi { get; set; }
        public string Statu { get; set; } = string.Empty;
        public string YilDonem { get; set; } = "—";
        public string DosyaFormati { get; set; } = "—";
    }

    public class VeriSetiRapor
    {
        public string OgrenciNo { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public string CsvDurum { get; set; } = string.Empty;
        public string SistemDurum { get; set; } = string.Empty;
        public bool EslesiyorMu { get; set; }
        public string SonucMesaji { get; set; } = string.Empty;
    }

    public class KilitliHesapItem
    {
        public int Id { get; set; }
        public string Rol { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public string Eposta { get; set; } = string.Empty;
        public int HataliGirisSayisi { get; set; }
    }

    [RolYetki("ROLE_ADMIN")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly StajVeritabaniServisi _db;
        private readonly IWebHostEnvironment _env;

        public AdminController(ApplicationDbContext context, StajVeritabaniServisi db, IWebHostEnvironment env)
        {
            _context = context;
            _db = db;
            _env = env;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ViewBag.ToplamBasvuru = _context.Kullanicilar.OfType<Ogrenci>().Count();
            ViewBag.YuklenenEk16 = _context.Evraklar.Count();
            ViewBag.Tamamlanan = _context.Evraklar.Count(e => e.Statu == "Tamamlandı");
            ViewBag.KilitliHesaplar = _context.Kullanicilar
                .Where(k => k.HesapKilitliMi)
                .Select(k => new KilitliHesapItem
                {
                    Id = k.Id,
                    Rol = k is Ogrenci ? "Öğrenci" : "Yönetici",
                    AdSoyad = k.AdSoyad,
                    Eposta = k.Eposta,
                    HataliGirisSayisi = k.HataliGirisSayisi
                })
                .ToList();

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> HesapKilidiAc(int kullaniciId)
        {
            await using var conn = _db.BaglantiAc();
            await conn.OpenAsync();
            const string sql = "UPDATE dbo.Kullanicilar SET HataliGirisSayisi = 0, HesapKilitliMi = 0 WHERE Id = @Id;";
            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Id", kullaniciId);
            await cmd.ExecuteNonQueryAsync();

            TempData["Basari"] = "Kullanıcı hesabının kilidi kaldırıldı ve hatalı giriş sayacı sıfırlandı.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> AdminListe(
            string? durum,
            string? ogrenciNo,
            short? yil,
            string? donem,
            string? format,
            DateTime? teslimBaslangic,
            DateTime? teslimBitis)
        {
            ViewBag.Sekme = "Aktif";
            ViewBag.FiltreDurum = durum;
            ViewBag.FiltreOgrenciNo = ogrenciNo;
            ViewBag.FiltreYil = yil;
            ViewBag.FiltreDonem = donem;
            ViewBag.FiltreFormat = format;
            ViewBag.FiltreTeslimBaslangic = teslimBaslangic?.ToString("yyyy-MM-dd");
            ViewBag.FiltreTeslimBitis = teslimBitis?.ToString("yyyy-MM-dd");
            return View(await BasvuruListesiGetirAsync(false, durum, ogrenciNo, yil, donem, format, teslimBaslangic, teslimBitis));
        }

        [HttpGet]
        public async Task<IActionResult> Tamamlananlar(
            string? ogrenciNo,
            short? yil,
            string? donem,
            string? format,
            DateTime? teslimBaslangic,
            DateTime? teslimBitis)
        {
            ViewBag.Sekme = "Tamamlanan";
            ViewBag.FiltreOgrenciNo = ogrenciNo;
            ViewBag.FiltreYil = yil;
            ViewBag.FiltreDonem = donem;
            ViewBag.FiltreFormat = format;
            ViewBag.FiltreTeslimBaslangic = teslimBaslangic?.ToString("yyyy-MM-dd");
            ViewBag.FiltreTeslimBitis = teslimBitis?.ToString("yyyy-MM-dd");
            return View("AdminListe", await BasvuruListesiGetirAsync(true, null, ogrenciNo, yil, donem, format, teslimBaslangic, teslimBitis));
        }

        private async Task<List<AdminBasvuruListeItem>> BasvuruListesiGetirAsync(
            bool sadeceTamamlanan,
            string? durum = null,
            string? ogrenciNo = null,
            short? yil = null,
            string? donem = null,
            string? format = null,
            DateTime? teslimBaslangic = null,
            DateTime? teslimBitis = null)
        {
            var sonuc = new List<AdminBasvuruListeItem>();
            await using var conn = _db.BaglantiAc();
            await conn.OpenAsync();

            const string sql = """
                SELECT
                    e.Id,
                    k.AdSoyad,
                    k.OgrenciNo,
                    e.DosyaYolu,
                    e.GoogleFormUrl,
                    e.Statu,
                    b.Yil,
                    b.Donem,
                    b.Teslim
                FROM dbo.Evraklar e
                JOIN dbo.Kullanicilar k ON k.Id = e.OgrenciId
                LEFT JOIN staj.Basvurular b ON b.EvrakId = e.Id
                WHERE ((@SadeceTamamlanan = 1 AND e.Statu = N'Tamamlandı')
                    OR (@SadeceTamamlanan = 0 AND e.Statu <> N'Tamamlandı'))
                  AND (@Durum IS NULL OR e.Statu = @Durum)
                  AND (@Arama IS NULL OR k.OgrenciNo LIKE N'%' + @Arama + N'%' OR k.AdSoyad LIKE N'%' + @Arama + N'%')
                  AND (@Yil IS NULL OR b.Yil = @Yil)
                  AND (@Donem IS NULL OR b.Donem = @Donem)
                  AND (@TeslimBas IS NULL OR COALESCE(b.Teslim, CAST(GETDATE() AS date)) >= @TeslimBas)
                  AND (@TeslimBit IS NULL OR COALESCE(b.Teslim, CAST(GETDATE() AS date)) <= @TeslimBit)
                ORDER BY e.Id DESC;
                """;

            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@SadeceTamamlanan", sadeceTamamlanan ? 1 : 0);
            cmd.Parameters.AddWithValue("@Durum", string.IsNullOrWhiteSpace(durum) ? DBNull.Value : durum.Trim());
            cmd.Parameters.AddWithValue("@Arama", string.IsNullOrWhiteSpace(ogrenciNo) ? DBNull.Value : ogrenciNo.Trim());
            cmd.Parameters.AddWithValue("@Yil", (object?)yil ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Donem", string.IsNullOrWhiteSpace(donem) ? DBNull.Value : donem.Trim());
            cmd.Parameters.AddWithValue("@TeslimBas", teslimBaslangic.HasValue ? teslimBaslangic.Value.Date : DBNull.Value);
            cmd.Parameters.AddWithValue("@TeslimBit", teslimBitis.HasValue ? teslimBitis.Value.Date : DBNull.Value);

            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                int evrakId = r.GetInt32(0);
                string adSoyad = r.IsDBNull(1) ? "-" : r.GetString(1);
                string ogrNo = r.IsDBNull(2) ? "-" : r.GetString(2);
                string dosyaYolu = r.IsDBNull(3) ? string.Empty : r.GetString(3);
                string formUrl = r.IsDBNull(4) ? string.Empty : r.GetString(4);
                string statu = r.IsDBNull(5) ? "-" : r.GetString(5);
                short? bYil = r.IsDBNull(6) ? null : r.GetInt16(6);
                string? bDonem = r.IsDBNull(7) ? null : r.GetString(7);
                DateTime? bTeslim = r.IsDBNull(8) ? null : r.GetDateTime(8);

                string ext = Path.GetExtension(dosyaYolu).ToLowerInvariant();
                string fmtEtiket = ext switch
                {
                    ".pdf" => "PDF",
                    ".doc" => "DOC",
                    ".docx" => "DOCX",
                    ".jpg" or ".jpeg" or ".png" => "RESIM",
                    _ => "DIGER"
                };

                if (!string.IsNullOrWhiteSpace(format) &&
                    !string.Equals(fmtEtiket, format.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                DateTime yukleme = bTeslim ?? DateTime.Now;
                if (!string.IsNullOrWhiteSpace(dosyaYolu))
                {
                    string fiziksel = Path.Combine(_env.WebRootPath, dosyaYolu.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (System.IO.File.Exists(fiziksel))
                        yukleme = System.IO.File.GetCreationTime(fiziksel);
                }

                sonuc.Add(new AdminBasvuruListeItem
                {
                    EvrakId = evrakId,
                    OgrenciAdSoyad = adSoyad,
                    OgrenciNo = ogrNo,
                    DosyaAdi = string.IsNullOrWhiteSpace(dosyaYolu) ? "Belge" : Path.GetFileName(dosyaYolu),
                    DosyaYolu = dosyaYolu,
                    GoogleFormUrl = formUrl,
                    YuklemeTarihi = yukleme,
                    Statu = statu,
                    YilDonem = bYil.HasValue ? $"{bYil}-{bYil + 1} {bDonem}" : "—",
                    DosyaFormati = fmtEtiket
                });
            }

            return sonuc;
        }

        [HttpPost]
        public async Task<IActionResult> TamamlananAdminIstisna(int evrakId, string islemTuru, string? gerekce)
        {
            int adminId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            if (string.IsNullOrWhiteSpace(gerekce))
            {
                TempData["Hata"] = "Tamamlandı statüsündeki belgelerde işlem yapabilmek için yönetici gerekçesi zorunludur (§5).";
                return RedirectToAction(nameof(Tamamlananlar));
            }

            string hedefStatu = islemTuru == "Arsivle" ? "Arşivlendi" : "Hatalı / Eksik";
            string aciklama = $"[Yönetici İstisnası - {DateTime.Now:dd.MM.yyyy HH:mm}] {gerekce.Trim()}";

            try
            {
                await using var conn = _db.BaglantiAc();
                await conn.OpenAsync();
                await using (var ctxCmd = new SqlCommand("EXEC sp_set_session_context @key = N'AdminIstisna', @value = 1;", conn))
                {
                    await ctxCmd.ExecuteNonQueryAsync();
                }

                const string updSql = "UPDATE dbo.Evraklar SET Statu = @Statu WHERE Id = @EvrakId;";
                await using (var updCmd = new SqlCommand(updSql, conn))
                {
                    updCmd.Parameters.AddWithValue("@Statu", hedefStatu);
                    updCmd.Parameters.AddWithValue("@EvrakId", evrakId);
                    await updCmd.ExecuteNonQueryAsync();
                }

                const string gecmisSql = """
                    IF OBJECT_ID(N'staj.Gecmis', N'U') IS NOT NULL
                        INSERT INTO staj.Gecmis (EvrakId, EskiDurum, YeniDurum, DegistirenId, Aciklama)
                        VALUES (@EvrakId, N'Tamamlandı', @YeniDurum, @AdminId, @Aciklama);
                    """;
                await using (var gCmd = new SqlCommand(gecmisSql, conn))
                {
                    gCmd.Parameters.AddWithValue("@EvrakId", evrakId);
                    gCmd.Parameters.AddWithValue("@YeniDurum", hedefStatu);
                    gCmd.Parameters.AddWithValue("@AdminId", adminId);
                    gCmd.Parameters.AddWithValue("@Aciklama", aciklama);
                    await gCmd.ExecuteNonQueryAsync();
                }

                TempData["Basari"] = $"Yönetici istisnası uygulandı: Belge '{hedefStatu}' durumuna alındı.";
            }
            catch (SqlException ex)
            {
                TempData["Hata"] = $"Yönetici istisna hatası: {ex.Message}";
            }

            return RedirectToAction(nameof(Tamamlananlar));
        }

        [HttpPost]
        public async Task<IActionResult> EvrakDurumGuncelle(int evrakId, string yeniDurum, string? redNedeni)
        {
            int adminId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            var evrak = _context.Evraklar.FirstOrDefault(e => e.Id == evrakId);
            if (evrak == null) return RedirectToAction(nameof(AdminListe));

            if (evrak.Statu == "Tamamlandı")
            {
                TempData["Hata"] = "Tamamlandı statüsündeki belgeler kilitlidir; düzenlenemez.";
                return RedirectToAction(nameof(Tamamlananlar));
            }

            try
            {
                if (yeniDurum == "Reddedildi")
                {
                    string gerekce = string.IsNullOrWhiteSpace(redNedeni)
                        ? "Yönetici incelemesi sonucu reddedildi."
                        : redNedeni.Trim();
                    await _db.YoneticiReddetAsync(adminId, evrakId, gerekce);
                }
                else
                {
                    await _db.YoneticiDurumGuncelleAsync(adminId, evrakId, yeniDurum, redNedeni);
                }

                TempData["Basari"] = $"Başvuru durumu '{yeniDurum}' olarak güncellendi.";
            }
            catch (SqlException ex)
            {
                TempData["Hata"] = ex.Message;
            }

            return RedirectToAction(nameof(AdminListe));
        }

        [HttpPost]
        public async Task<IActionResult> EvrakSil(int evrakId)
        {
            var evrak = _context.Evraklar.FirstOrDefault(e => e.Id == evrakId);
            if (evrak == null) return RedirectToAction(nameof(AdminListe));

            if (evrak.Statu == "Tamamlandı")
            {
                TempData["Hata"] = "Tamamlandı statüsündeki belgeler kilitlidir; silinemez.";
                return RedirectToAction(nameof(Tamamlananlar));
            }

            if (!string.IsNullOrWhiteSpace(evrak.DosyaYolu))
            {
                string fizikselYol = Path.Combine(_env.WebRootPath, evrak.DosyaYolu.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (System.IO.File.Exists(fizikselYol))
                    System.IO.File.Delete(fizikselYol);
            }

            await using (var conn = _db.BaglantiAc())
            {
                await conn.OpenAsync();
                const string bagliKayitSilSql = """
                    DELETE d FROM staj.EslesmeDetaylari d JOIN staj.Raporlar r ON r.RaporId = d.RaporId WHERE r.EvrakId = @EvrakId;
                    DELETE x FROM staj.Bulgular x JOIN staj.Raporlar r ON r.RaporId = x.RaporId WHERE r.EvrakId = @EvrakId;
                    DELETE FROM staj.Raporlar WHERE EvrakId = @EvrakId;
                    DELETE FROM staj.TeslimIsleri WHERE EvrakId = @EvrakId;
                    DELETE FROM staj.Bildirimler WHERE EvrakId = @EvrakId;
                    DELETE FROM staj.Gecmis WHERE EvrakId = @EvrakId;
                    DELETE FROM staj.Basvurular WHERE EvrakId = @EvrakId;
                    """;
                await using var cmd = new SqlCommand(bagliKayitSilSql, conn);
                cmd.Parameters.AddWithValue("@EvrakId", evrakId);
                await cmd.ExecuteNonQueryAsync();
            }

            _context.Evraklar.Remove(evrak);
            await _context.SaveChangesAsync();

            TempData["Basari"] = "Başvuru kaydı sistemden silindi.";
            return RedirectToAction(nameof(AdminListe));
        }

        [HttpGet]
        public IActionResult AdminProfil()
        {
            int adminId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            var admin = _context.Kullanicilar.FirstOrDefault(k => k.Id == adminId && !(k is Ogrenci))
                        ?? _context.Kullanicilar.FirstOrDefault(k => !(k is Ogrenci));

            if (admin != null)
            {
                ViewBag.AdSoyad = admin.AdSoyad;
                ViewBag.Eposta = admin.Eposta;
            }

            return View();
        }

        [HttpGet]
        public IActionResult VeriSeti() => View("AdminVeriSeti");

        [HttpGet]
        public IActionResult AdminVeriSeti() => View();

        [HttpPost]
        public async Task<IActionResult> VeriSetiIceAktar(IFormFile? ogrenciVeriDosyasi, bool ornekKullan = false)
        {
            int adminId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            string jsonIcerik;

            try
            {
                if (ornekKullan)
                {
                    string ornekYol = Path.Combine(_env.ContentRootPath, "database", "Final", "ornek", "ogrenciler.json");
                    if (!System.IO.File.Exists(ornekYol))
                    {
                        ViewBag.Hata = "Örnek veri seti dosyası (database/Final/ornek/ogrenciler.json) bulunamadı.";
                        return View("AdminVeriSeti");
                    }
                    jsonIcerik = await System.IO.File.ReadAllTextAsync(ornekYol, Encoding.UTF8);
                }
                else
                {
                    if (ogrenciVeriDosyasi == null || ogrenciVeriDosyasi.Length == 0)
                    {
                        ViewBag.Hata = "Lütfen içe aktarmak için bir JSON dosyası seçiniz.";
                        return View("AdminVeriSeti");
                    }

                    using var reader = new StreamReader(ogrenciVeriDosyasi.OpenReadStream(), Encoding.UTF8);
                    jsonIcerik = await reader.ReadToEndAsync();
                }

                // Düz metin 'sifre' alanı verilmişse BCrypt ile hashle
                using var doc = JsonDocument.Parse(jsonIcerik);
                var liste = new List<Dictionary<string, object?>>();
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    var dict = JsonSerializer.Deserialize<Dictionary<string, object?>>(el.GetRawText()) ?? new();
                    if (!dict.ContainsKey("sifreHash") || string.IsNullOrWhiteSpace(dict["sifreHash"]?.ToString()))
                    {
                        string duzSifre = dict.TryGetValue("sifre", out var sVal) && !string.IsNullOrWhiteSpace(sVal?.ToString())
                            ? sVal.ToString()!
                            : "VizeDemo!2026";
                        dict["sifreHash"] = SifreHelper.Hashle(duzSifre);
                    }
                    liste.Add(dict);
                }

                string hazirJson = JsonSerializer.Serialize(liste);
                await _db.ProfilleriAktarAsync(adminId, hazirJson);
                ViewBag.Basari = $"{liste.Count} öğrenci kaydı veritabanına başarıyla aktarıldı / güncellendi.";
            }
            catch (Exception ex)
            {
                ViewBag.Hata = $"Veri seti içe aktarma hatası: {ex.Message}";
            }

            return View("AdminVeriSeti");
        }

        [HttpPost]
        public async Task<IActionResult> VeriSetiKarsilastir(IFormFile? veriDosyasi)
        {
            if (veriDosyasi == null || veriDosyasi.Length == 0)
            {
                ViewBag.Hata = "Lütfen karşılaştırmak için bir CSV dosyası seçiniz.";
                return View("AdminVeriSeti");
            }

            var raporlar = new List<VeriSetiRapor>();
            using var reader = new StreamReader(veriDosyasi.OpenReadStream(), Encoding.UTF8);
            bool ilkSatir = true;

            while (!reader.EndOfStream)
            {
                var satir = await reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(satir)) continue;

                var ayrac = satir.Contains(';') ? ';' : ',';
                var sutunlar = satir.Split(ayrac).Select(s => s.Trim().Trim('"')).ToArray();
                if (sutunlar.Length < 3) continue;

                if (ilkSatir && !sutunlar[0].All(char.IsDigit))
                {
                    ilkSatir = false;
                    continue;
                }
                ilkSatir = false;

                string ogrNo = sutunlar[0];
                string adSoyad = sutunlar[1];
                string csvDurum = sutunlar[2];

                var ogrenci = _context.Kullanicilar.OfType<Ogrenci>().FirstOrDefault(k => k.OgrenciNo == ogrNo);
                if (ogrenci == null)
                {
                    raporlar.Add(new VeriSetiRapor
                    {
                        OgrenciNo = ogrNo,
                        AdSoyad = adSoyad,
                        CsvDurum = csvDurum,
                        SistemDurum = "Kayıt Bulunamadı",
                        EslesiyorMu = false,
                        SonucMesaji = "Öğrenci sistemde kayıtlı değil"
                    });
                    continue;
                }

                var sonEvrak = _context.Evraklar
                    .Where(e => e.OgrenciId == ogrenci.Id)
                    .OrderByDescending(e => e.Id)
                    .FirstOrDefault();

                string sistemDurum = sonEvrak?.Statu ?? "Başvuru Yok";
                bool eslesiyor = string.Equals(csvDurum, sistemDurum, StringComparison.OrdinalIgnoreCase);

                raporlar.Add(new VeriSetiRapor
                {
                    OgrenciNo = ogrNo,
                    AdSoyad = adSoyad,
                    CsvDurum = csvDurum,
                    SistemDurum = sistemDurum,
                    EslesiyorMu = eslesiyor,
                    SonucMesaji = eslesiyor ? "Eşleşiyor" : "Uyumsuzluk Tespit Edildi"
                });
            }

            ViewBag.Rapor = raporlar;
            return View("AdminVeriSeti");
        }

        [HttpGet]
        public async Task<IActionResult> OcrRapor(int evrakId, [FromServices] OcrRaporServisi raporServisi)
        {
            var rapor = await raporServisi.RaporGetirAsync(evrakId);
            if (rapor == null)
            {
                TempData["Hata"] = "İlgili evrak için OCR inceleme kaydı bulunamadı.";
                return RedirectToAction(nameof(AdminListe));
            }
            return View(rapor);
        }

        [HttpGet]
        public async Task<IActionResult> Ek17Indir(
            int evrakId,
            [FromServices] Ek17BelgeServisi ek17Servisi,
            [FromServices] Ek17UretimServisi ek17ExcelServisi,
            string format = "xlsx")
        {
            var veri = await ek17Servisi.FormVerisiGetirAsync(evrakId);
            if (veri == null)
            {
                TempData["Hata"] = "EK-17 formu için öğrenci veya başvuru verisi bulunamadı.";
                return RedirectToAction(nameof(AdminListe));
            }

            if (string.Equals(format, "docx", StringComparison.OrdinalIgnoreCase))
            {
                byte[] docxBytes = ek17Servisi.DocxOlustur(veri);
                return File(
                    docxBytes,
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    $"EK17_{veri.OgrenciNo}_{evrakId}.docx");
            }

            DateTime.TryParseExact(veri.DogumTarihi, "dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dogumDt);
            DateTime.TryParseExact(veri.BaslangicTarihi, "dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var basDt);
            DateTime.TryParseExact(veri.BitisTarihi, "dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var bitDt);

            var evrakKaydi = new Evrak
            {
                Id = evrakId,
                HesaplananStajGunu = veri.ToplamGun,
                StajBaslangicTarihi = basDt == default ? null : basDt,
                StajBitisTarihi = bitDt == default ? null : bitDt,
                KurumAdi = veri.KurumAdi,
                KurumAdresi = veri.KurumAdres,
                YurtdisiStajiMi = "Hayır",
                Ogrenci = new Ogrenci
                {
                    AdSoyad = veri.AdSoyad,
                    TcKimlik = veri.TcKimlik,
                    Uyruk = veri.Uyruk,
                    OgrenciNo = veri.OgrenciNo,
                    Bolum = veri.Bolum,
                    DogumTarihi = dogumDt == default ? null : dogumDt,
                    SaglikYardimiStatusu = veri.SaglikStatusu
                }
            };

            string donemBaslik = string.IsNullOrWhiteSpace(veri.OgretimYiliDonem) ? "2026-2027" : veri.OgretimYiliDonem;
            byte[] xlsxBytes = ek17ExcelServisi.Ek17ExcelOlustur(new[] { evrakKaydi }, donemBaslik);
            return File(
                xlsxBytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"MF-OGR-EK-17_{veri.OgrenciNo}_{evrakId}.xlsx");
        }

        [HttpGet]
        public async Task<IActionResult> Ek17Onizle(int evrakId, [FromServices] Ek17BelgeServisi ek17Servisi)
        {
            var veri = await ek17Servisi.FormVerisiGetirAsync(evrakId);
            if (veri == null)
            {
                TempData["Hata"] = "EK-17 formu için öğrenci veya başvuru verisi bulunamadı.";
                return RedirectToAction(nameof(AdminListe));
            }
            return View(veri);
        }

        [HttpPost]
        public async Task<IActionResult> GoogleFormGonder(int evrakId, [FromServices] GoogleFormServisi formServisi)
        {
            var evrak = _context.Evraklar.FirstOrDefault(e => e.Id == evrakId);
            if (evrak == null) return RedirectToAction(nameof(Tamamlananlar));

            var ogrenci = _context.Kullanicilar.OfType<Ogrenci>().FirstOrDefault(o => o.Id == evrak.OgrenciId);
            if (ogrenci == null) return RedirectToAction(nameof(Tamamlananlar));

            var sonuc = await formServisi.OtomatikDoldurVeGonderAsync(evrak, ogrenci);
            if (sonuc.Basarili)
                TempData["Basari"] = sonuc.Mesaj;
            else
                TempData["Hata"] = sonuc.Mesaj;

            return RedirectToAction(nameof(Tamamlananlar));
        }
    }
}