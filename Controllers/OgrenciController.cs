using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using StajYönetimSistemi.Data;
using StajYönetimSistemi.Filters;
using StajYönetimSistemi.Models;
using StajYönetimSistemi.Services;

namespace StajYönetimSistemi.Controllers
{
    [RolYetki("ROLE_STUDENT")]
    public class OgrenciController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly StajVeritabaniServisi _db;
        private readonly IOcrServisi _ocr;
        private readonly IWebHostEnvironment _env;

        public OgrenciController(
            ApplicationDbContext context,
            StajVeritabaniServisi db,
            IOcrServisi ocr,
            IWebHostEnvironment env)
        {
            _context = context;
            _db = db;
            _ocr = ocr;
            _env = env;
        }

        [HttpGet]
        public async Task<IActionResult> Index([FromServices] OcrRaporServisi raporServisi)
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            var evraklar = _context.Evraklar
                .Where(e => e.OgrenciId == ogrenciId)
                .OrderByDescending(e => e.Id)
                .ToList();

            var sonEvrak = evraklar.FirstOrDefault();
            if (sonEvrak != null)
            {
                ViewBag.SonEvrakId = sonEvrak.Id;
                ViewBag.BelgeAdi = string.IsNullOrWhiteSpace(sonEvrak.DosyaYolu)
                    ? $"EK-16 Başvuru #{sonEvrak.Id}"
                    : Path.GetFileName(sonEvrak.DosyaYolu);
                ViewBag.BasvuruDurumu = sonEvrak.Statu;

                var rapor = await raporServisi.RaporGetirAsync(sonEvrak.Id);
                if (rapor != null)
                {
                    ViewBag.BasvuruDurumu = rapor.BasvuruDurum;
                    ViewBag.TeyitBekliyor = rapor.BasvuruDurum == "Onaylandı" && rapor.OgrenciTeyitDurumu == "BEKLIYOR";
                    var baslangic = rapor.Satirlar.FirstOrDefault(s => s.AlanAdi == "Staj Başlangıç Tarihi")?.SistemDegeri;
                    var bitis = rapor.Satirlar.FirstOrDefault(s => s.AlanAdi == "Staj Bitiş Tarihi")?.SistemDegeri;
                    if (!string.IsNullOrWhiteSpace(baslangic) && baslangic != "—")
                        ViewBag.StajDonemi = $"{baslangic} - {bitis}";
                }
            }

            return View(evraklar);
        }

        [HttpGet]
        public IActionResult Profil()
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            var ogrenci = _context.Kullanicilar.OfType<Ogrenci>().FirstOrDefault(o => o.Id == ogrenciId);
            if (ogrenci != null)
            {
                ViewBag.AdSoyad = ogrenci.AdSoyad;
                ViewBag.Eposta = ogrenci.Eposta;
                ViewBag.OgrenciNo = ogrenci.OgrenciNo;
                ViewBag.Bolum = ogrenci.Bolum;
            }
            return View(ogrenci);
        }

        [HttpGet]
        public async Task<IActionResult> KontrolSonucu([FromServices] OcrRaporServisi raporServisi)
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            var sonEvrak = _context.Evraklar
                .Where(e => e.OgrenciId == ogrenciId)
                .OrderByDescending(e => e.Id)
                .FirstOrDefault();

            if (sonEvrak != null)
            {
                ViewBag.BelgeAdi = Path.GetFileName(sonEvrak.DosyaYolu);
                var rapor = await raporServisi.RaporGetirAsync(sonEvrak.Id);
                if (rapor != null)
                {
                    int uyumsuzSayisi = rapor.Satirlar.Count(s => !s.EslesiyorMu);
                    ViewBag.SonucMesaji = uyumsuzSayisi == 0
                        ? $"Belge alanları doğrulandı (Durum: {rapor.BasvuruDurum}). Eşleşme teyidi ve detaylar için OCR Raporunu inceleyebilirsiniz."
                        : $"{uyumsuzSayisi} adet alan uyumsuzluğu tespit edildi. Detaylar için OCR Raporunu inceleyin ve gerekirse belgenizi güncelleyin.";
                }
                else
                {
                    ViewBag.SonucMesaji = $"Belge durumu: {sonEvrak.Statu}";
                }
            }

            return View();
        }

        [HttpGet]
        public IActionResult BasvuruDurumu()
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            var sonEvrak = _context.Evraklar
                .Where(e => e.OgrenciId == ogrenciId)
                .OrderByDescending(e => e.Id)
                .FirstOrDefault();

            if (sonEvrak != null)
            {
                ViewBag.GuncelDurum = sonEvrak.Statu;
                ViewBag.BelgeAdi = Path.GetFileName(sonEvrak.DosyaYolu);
                string fiziksel = Path.Combine(_env.WebRootPath, sonEvrak.DosyaYolu.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                ViewBag.YuklenmeTarihi = System.IO.File.Exists(fiziksel)
                    ? System.IO.File.GetCreationTime(fiziksel).ToString("dd.MM.yyyy HH:mm")
                    : DateTime.Now.ToString("dd.MM.yyyy HH:mm");
            }

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> OcrRapor(int evrakId, [FromServices] OcrRaporServisi raporServisi)
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            var rapor = await raporServisi.RaporGetirAsync(evrakId);
            if (rapor == null || rapor.OgrenciId != ogrenciId)
            {
                TempData["Hata"] = "Bu belgeye ait inceleme raporuna erişim yetkiniz yok.";
                return RedirectToAction(nameof(Index));
            }
            return View(rapor);
        }

        [HttpPost]
        public async Task<IActionResult> EslesmeTeyitEt(
            int evrakId,
            bool onaylandiMi,
            string? aciklama,
            [FromServices] OcrRaporServisi raporServisi,
            [FromServices] GoogleFormServisi formServisi)
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            try
            {
                await raporServisi.OgrenciTeyitKaydetAsync(ogrenciId, evrakId, onaylandiMi, aciklama);
                if (onaylandiMi)
                {
                    string formBilgi = string.Empty;
                    var evrak = _context.Evraklar.FirstOrDefault(e => e.Id == evrakId && e.OgrenciId == ogrenciId);
                    var ogrenci = _context.Kullanicilar.OfType<Ogrenci>().FirstOrDefault(o => o.Id == ogrenciId);
                    if (evrak != null && ogrenci != null && !string.IsNullOrWhiteSpace(evrak.GoogleFormUrl))
                    {
                        var formSonuc = await formServisi.OtomatikDoldurVeGonderAsync(evrak, ogrenci);
                        formBilgi = $" Google Form durumu: {formSonuc.Mesaj}";
                    }
                    TempData["Basari"] = $"Eşleşme bilgileri teyit edildi. Staj başvurunuz 'Tamamlandı' olarak kilitlendi.{formBilgi}";
                }
                else
                {
                    TempData["Basari"] = "İtirazınız kaydedildi. Başvurunuz 'Hatalı / Eksik' durumuna alındı; belgenizi güncelleyebilirsiniz.";
                }
            }
            catch (SqlException ex)
            {
                TempData["Hata"] = ex.Message;
            }
            return RedirectToAction(nameof(OcrRapor), new { evrakId });
        }

        [HttpGet]
        public IActionResult StajBilgileri(int? evrakId)
        {
            ViewBag.EvrakId = evrakId;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> StajBilgileri(
            int evrakId,
            string kurumAdi,
            string? kurumYetkili,
            string? kurumAdres,
            string? kurumTelefon,
            string? kurumEposta,
            DateTime baslangicTarihi,
            DateTime bitisTarihi,
            string ogretimYiliDonem,
            List<string>? stajGunleri,
            int? muhendisSayisi)
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            ViewBag.EvrakId = evrakId;

            DateTime onerilenTeslim = baslangicTarihi.Date.AddDays(-30);
            ViewBag.OnerilenTeslimTarihi = onerilenTeslim.ToString("dd.MM.yyyy");

            if (DateTime.Today > onerilenTeslim)
            {
                ViewBag.TeslimUyari = $"Teslim tarihi staj başlangıcından en az 30 gün önce olmalıdır. " +
                                      $"Bu başlangıç tarihi için önerilen en geç teslim tarihi: {onerilenTeslim:dd.MM.yyyy} " +
                                      $"(veya staj başlangıcını en erken {DateTime.Today.AddDays(30):dd.MM.yyyy} seçebilirsiniz).";
                return View();
            }

            if (!StajVeritabaniServisi.OgretimDonemiDogrula(
                ogretimYiliDonem, baslangicTarihi, bitisTarihi,
                out short akademikYil, out string donem, out string? donemHata))
            {
                ViewBag.Hata = donemHata;
                return View();
            }

            byte gunMaske = StajVeritabaniServisi.GunlerdenMaskeUret(stajGunleri);

            try
            {
                await _db.BasvuruKaydetAsync(new BasvuruKayitIstegi(
                    OgrenciId: ogrenciId,
                    EvrakId: evrakId,
                    KurumAdi: kurumAdi,
                    KurumYetkili: kurumYetkili,
                    KurumAdres: kurumAdres,
                    KurumTelefon: kurumTelefon,
                    KurumEposta: kurumEposta,
                    BaslangicTarihi: baslangicTarihi,
                    BitisTarihi: bitisTarihi,
                    StajGunMaske: gunMaske,
                    AkademikYil: akademikYil,
                    Donem: donem,
                    MuhendisSayisi: muhendisSayisi));

                TempData["Basari"] = "Staj başvuru bilgileri kaydedildi.";
                return RedirectToAction(nameof(Index));
            }
            catch (SqlException ex)
            {
                ViewBag.Hata = ex.Message;
                return View();
            }
        }

        [HttpGet]
        public IActionResult EvrakYukle(int? oncekiEvrakId = null)
        {
            ViewBag.OncekiEvrakId = oncekiEvrakId;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> EvrakYukle(
            IFormFile? belge,
            DateTime baslangicTarihi,
            DateTime bitisTarihi,
            string ogretimYiliDonem,
            List<string>? stajGunleri = null,
            int? muhendisSayisi = null,
            string? googleFormUrl = null, [FromServices] OcrArkaPlanServisi? arkaPlanOcr = null,
            int? oncekiEvrakId = null)
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            ViewBag.OncekiEvrakId = oncekiEvrakId;

            if (belge == null || belge.Length == 0)
            {
                ViewBag.Hata = "Lütfen EK-16 belgesini seçiniz.";
                return View();
            }

            string uzanti = Path.GetExtension(belge.FileName).ToLowerInvariant();
            if (uzanti is not (".pdf" or ".docx" or ".jpg" or ".jpeg" or ".png"))
            {
                ViewBag.Hata = "Desteklenen dosya biçimleri: PDF, DOCX, JPG, JPEG, PNG.";
                return View();
            }

            // §4.4 Gerçek dosya bayt (magic-byte) imzası kontrolü
            if (!DosyaImzasiGecerliMi(belge, uzanti))
            {
                ViewBag.Hata = "Yüklenen dosyanın içeriği seçilen dosya uzantısıyla uyuşmuyor (geçersiz dosya imzası).";
                return View();
            }

            DateTime onerilenTeslim = baslangicTarihi.Date.AddDays(-30);
            ViewBag.OnerilenTeslimTarihi = onerilenTeslim.ToString("dd.MM.yyyy");

            if (DateTime.Today > onerilenTeslim)
            {
                ViewBag.TeslimUyari = $"Teslim tarihi staj başlangıcından en az 30 gün önce olmalıdır. " +
                                      $"Bu başlangıç tarihi için önerilen en geç teslim tarihi: {onerilenTeslim:dd.MM.yyyy} " +
                                      $"(veya staj başlangıcını en erken {DateTime.Today.AddDays(30):dd.MM.yyyy} seçebilirsiniz).";
                return View();
            }

            if (!StajVeritabaniServisi.OgretimDonemiDogrula(
                ogretimYiliDonem, baslangicTarihi, bitisTarihi,
                out short akademikYil, out string donem, out string? donemHata))
            {
                ViewBag.Hata = donemHata;
                return View();
            }

            if (!string.IsNullOrWhiteSpace(googleFormUrl) && !GecerliGoogleFormUrlMi(googleFormUrl))
            {
                ViewBag.Hata = "Lütfen geçerli bir Google Form bağlantısı (https://docs.google.com/forms/... veya https://forms.gle/...) giriniz.";
                return View();
            }

            string yuklemeKlasoru = Path.Combine(_env.WebRootPath, "uploads", "evraklar");
            Directory.CreateDirectory(yuklemeKlasoru);

            string yeniDosyaAdi = $"{Guid.NewGuid():N}{uzanti}";
            string tamYol = Path.Combine(yuklemeKlasoru, yeniDosyaAdi);

            await using (var fs = new FileStream(tamYol, FileMode.Create))
            {
                await belge.CopyToAsync(fs);
            }

            if (muhendisSayisi.HasValue && muhendisSayisi.Value < 1)
            {
                if (System.IO.File.Exists(tamYol)) System.IO.File.Delete(tamYol);
                ViewBag.Hata = "Staj yapılacak işletmede en az 1 mühendis bulunmalıdır (§6.5).";
                return View();
            }

            try
            {
                byte haftaMaskesi = StajVeritabaniServisi.GunlerdenMaskeUret(stajGunleri);
                var sinyal = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                var isGorevi = new OcrKuyrukIsi(
                    OgrenciId: ogrenciId,
                    DosyaYolu: $"/uploads/evraklar/{yeniDosyaAdi}",
                    TamDosyaYolu: tamYol,
                    Uzanti: uzanti,
                    GoogleFormUrl: googleFormUrl,
                    AkademikYil: akademikYil,
                    Donem: donem,
                    TeslimTarihi: DateTime.Today,
                    BaslangicTarihi: baslangicTarihi,
                    BitisTarihi: bitisTarihi,
                    HaftaMaskesi: haftaMaskesi,
                    OncekiEvrakId: oncekiEvrakId,
                    FormMuhendisSayisi: muhendisSayisi,
                    TamamlandiSinyali: sinyal);

                if (arkaPlanOcr != null)
                {
                    await arkaPlanOcr.KuyrugaEkleAsync(isGorevi);
                    int yeniEvrakId = await sinyal.Task;
                    TempData["Basari"] = "EK-16 belgesi arka plan OCR kuyruğunda işlendi, alan doğrulaması ve resmi tatil günü hesaplaması tamamlandı.";
                    return RedirectToAction(nameof(OcrRapor), new { evrakId = yeniEvrakId });
                }

                var okunan = await _ocr.BelgeOkuAsync(tamYol, uzanti);
                var dogrulama = Ek16BelgeDogrulamaServisi.BelgeyiDogrula(okunan, uzanti, muhendisSayisi);
                if (!dogrulama.GecerliEk16Mi)
                {
                    if (System.IO.File.Exists(tamYol)) System.IO.File.Delete(tamYol);
                    ViewBag.Hata = dogrulama.RedNedeni;
                    return View();
                }

                int fallbackId = await _db.Ek16BasvuruOlusturVeInceleAsync(
                    ogrenciId, $"/uploads/evraklar/{yeniDosyaAdi}", googleFormUrl, akademikYil, donem,
                    okunan.BelgedekiTeslimTarihi ?? DateTime.Today, baslangicTarihi, bitisTarihi,
                    haftaMaskesi, okunan, oncekiEvrakId, dogrulama.EkBulgular, muhendisSayisi);

                TempData["Basari"] = "EK-16 belgesi yüklendi, OCR analizi ve resmi tatil günü hesaplaması tamamlandı.";
                return RedirectToAction(nameof(OcrRapor), new { evrakId = fallbackId });
            }
            catch (InvalidOperationException ex)
            {
                ViewBag.Hata = ex.Message;
                return View();
            }
            catch (SqlException ex)
            {
                TempData["Hata"] = $"Başvuru / OCR doğrulama hatası: {ex.Message}";
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        public async Task<IActionResult> GoogleFormUrlGuncelle(int evrakId, string? googleFormUrl)
        {
            int ogrenciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;

            if (!string.IsNullOrWhiteSpace(googleFormUrl) && !GecerliGoogleFormUrlMi(googleFormUrl))
            {
                TempData["Hata"] = "Geçersiz Google Form bağlantısı. Bağlantı docs.google.com/forms veya forms.gle ile başlamalıdır.";
                return RedirectToAction(nameof(OcrRapor), new { evrakId });
            }

            try
            {
                await using var conn = _db.BaglantiAc();
                await conn.OpenAsync();
                await using var cmd = new SqlCommand("staj.GoogleFormGuncelle", conn)
                {
                    CommandType = System.Data.CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@OgrenciId", ogrenciId);
                cmd.Parameters.AddWithValue("@EvrakId", evrakId);
                cmd.Parameters.AddWithValue("@GoogleFormUrl", (googleFormUrl ?? string.Empty).Trim());
                await cmd.ExecuteNonQueryAsync();

                TempData["Basari"] = "Google Form bağlantısı kaydedildi.";
            }
            catch (SqlException ex)
            {
                TempData["Hata"] = ex.Message;
            }

            return RedirectToAction(nameof(OcrRapor), new { evrakId });
        }

        private static bool DosyaImzasiGecerliMi(IFormFile dosya, string uzanti)
        {
            Span<byte> header = stackalloc byte[8];
            using var stream = dosya.OpenReadStream();
            int okunan = stream.Read(header);
            if (okunan < 4) return false;

            return uzanti switch
            {
                ".pdf" => header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46, // %PDF
                ".docx" => header[0] == 0x50 && header[1] == 0x4B, // PK zip
                ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
                ".png" => okunan >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
                _ => false
            };
        }

        private static bool GecerliGoogleFormUrlMi(string url)
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
                return false;

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                return false;

            return uri.Host.Equals("docs.google.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".docs.google.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.Equals("forms.gle", StringComparison.OrdinalIgnoreCase);
        }
    }
}