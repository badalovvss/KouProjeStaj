using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using StajYönetimSistemi.Data;
using StajYönetimSistemi.Services;

namespace StajYönetimSistemi.Controllers
{
    public class AuthController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly StajVeritabaniServisi _db;

        public AuthController(ApplicationDbContext context, StajVeritabaniServisi db)
        {
            _context = context;
            _db = db;
        }

        [HttpGet]
        public IActionResult Login(int? yetkisiz)
        {
            if (yetkisiz == 1)
                ViewBag.Hata = "Bu sayfaya erişim yetkiniz bulunmuyor. Lütfen yetkili hesabınızla giriş yapın.";
            return View("~/Views/Account/Login.cshtml");
        }

        [HttpPost]
        public async Task<IActionResult> Login(string eposta, string sifre)
        {
            if (string.IsNullOrWhiteSpace(eposta) || string.IsNullOrWhiteSpace(sifre))
            {
                ViewBag.GirilenEposta = eposta;
                ViewBag.Hata = "Kullanıcı adı/e-posta ve şifre alanları zorunludur.";
                return View("~/Views/Account/Login.cshtml");
            }

            var sonuc = await _db.GirisDogrulaAsync(eposta, sifre);

            if (!sonuc.Basarili || !sonuc.KullaniciId.HasValue)
            {
                ViewBag.GirilenEposta = eposta;
                ViewBag.Hata = sonuc.HataMesaji ?? "Giriş başarısız.";
                return View("~/Views/Account/Login.cshtml");
            }

            var kullanici = _context.Kullanicilar.FirstOrDefault(k => k.Id == sonuc.KullaniciId.Value);
            string sessionRol = sonuc.Rol == "Admin" ? "ROLE_ADMIN" : "ROLE_STUDENT";

            HttpContext.Session.SetInt32("KullaniciId", sonuc.KullaniciId.Value);
            HttpContext.Session.SetString("Rol", sessionRol);
            HttpContext.Session.SetString("OgrenciAdSoyad", kullanici?.AdSoyad ?? "Kullanıcı");

            return sessionRol == "ROLE_ADMIN"
                ? RedirectToAction("Index", "Admin")
                : RedirectToAction("Index", "Ogrenci");
        }

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Register(
            string kullaniciAdi,
            string adSoyad,
            string eposta,
            string sifre,
            string sifreTekrar,
            string kimlik,
            string uyruk,
            string ogrenciNo,
            DateTime dogumTarihi,
            string telefon,
            string mahalle,
            string caddeSokak,
            string binaNo,
            string daireNo,
            string ilce,
            string il,
            string bolum,
            short teslimYili,
            short oncekiGun,
            string saglik)
        {
            void FormuKoru()
            {
                ViewBag.KullaniciAdi = kullaniciAdi;
                ViewBag.AdSoyad = adSoyad;
                ViewBag.Eposta = eposta;
                ViewBag.Kimlik = kimlik;
                ViewBag.Uyruk = uyruk;
                ViewBag.OgrenciNo = ogrenciNo;
                ViewBag.DogumTarihi = dogumTarihi == default ? "" : dogumTarihi.ToString("yyyy-MM-dd");
                ViewBag.Telefon = telefon;
                ViewBag.Mahalle = mahalle;
                ViewBag.CaddeSokak = caddeSokak;
                ViewBag.BinaNo = binaNo;
                ViewBag.DaireNo = daireNo;
                ViewBag.Ilce = ilce;
                ViewBag.Il = il;
                ViewBag.Bolum = bolum;
                ViewBag.TeslimYili = teslimYili > 0 ? teslimYili : DateTime.Now.Year;
                ViewBag.OncekiGun = oncekiGun;
                ViewBag.Saglik = saglik;
            }

            if (string.IsNullOrWhiteSpace(kullaniciAdi) || string.IsNullOrWhiteSpace(adSoyad) ||
                string.IsNullOrWhiteSpace(eposta) || string.IsNullOrWhiteSpace(sifre))
            {
                FormuKoru();
                ViewBag.Hata = "Lütfen tüm zorunlu alanları doldurunuz.";
                return View();
            }

            if (sifre.Length < 6)
            {
                FormuKoru();
                ViewBag.Hata = "Şifreniz en az 6 karakter uzunluğunda olmalıdır.";
                return View();
            }

            if (sifre != sifreTekrar)
            {
                FormuKoru();
                ViewBag.Hata = "Girilen şifreler birbiriyle eşleşmiyor.";
                return View();
            }

            string temizKimlik = (kimlik ?? string.Empty).Trim();
            if (!Ek16OcrServisi.KimlikGecerliMi(temizKimlik, uyruk))
            {
                FormuKoru();
                ViewBag.Hata = "Kimlik numarası 11 haneli rakam olmalı; T.C. vatandaşları için 0 ile başlamamalı, yabancı uyruklular için 99 ile başlamalıdır.";
                return View();
            }

            string? formatliTelefon = TelefonNormalizeEt(telefon);
            if (formatliTelefon == null)
            {
                FormuKoru();
                ViewBag.Hata = "Telefon numarası geçerli bir Türkiye numarası olmalıdır (Örn: +90 555 123 45 67).";
                return View();
            }

            if (oncekiGun < 0)
            {
                FormuKoru();
                ViewBag.Hata = "Önceki staj gün sayısı negatif olamaz.";
                return View();
            }

            try
            {
                var istek = new OgrenciKayitIstegi(
                    KullaniciAdi: kullaniciAdi.Trim(),
                    AdSoyad: adSoyad.Trim(),
                    Eposta: eposta.Trim(),
                    SifreHash: SifreHelper.Hashle(sifre),
                    Kimlik: temizKimlik,
                    Uyruk: string.IsNullOrWhiteSpace(uyruk) ? "TC" : uyruk.Trim(),
                    OgrenciNo: (ogrenciNo ?? string.Empty).Trim(),
                    DogumTarihi: dogumTarihi,
                    Telefon: formatliTelefon,
                    Mahalle: (mahalle ?? string.Empty).Trim(),
                    CaddeSokak: (caddeSokak ?? string.Empty).Trim(),
                    BinaNo: (binaNo ?? string.Empty).Trim(),
                    DaireNo: (daireNo ?? string.Empty).Trim(),
                    Ilce: (ilce ?? string.Empty).Trim(),
                    Il: (il ?? string.Empty).Trim(),
                    Bolum: (bolum ?? string.Empty).Trim(),
                    TeslimYili: teslimYili,
                    OncekiGun: oncekiGun,
                    Saglik: (saglik ?? string.Empty).Trim());

                await _db.OgrenciKaydetAsync(istek);
                TempData["Basari"] = "Öğrenci kaydınız başarıyla oluşturuldu. Kullanıcı adınız veya e-posta adresinizle giriş yapabilirsiniz.";
                return RedirectToAction(nameof(Login));
            }
            catch (SqlException ex)
            {
                FormuKoru();
                ViewBag.Hata = ex.Number is 2601 or 2627
                    ? "Bu kullanıcı adı, e-posta adresi, kimlik numarası veya öğrenci numarası ile sistemde zaten kayıt bulunuyor."
                    : $"Kayıt doğrulama hatası: {ex.Message}";
                return View();
            }
        }

        [HttpGet]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction(nameof(Login));
        }

        private static string? TelefonNormalizeEt(string? hamTelefon)
        {
            if (string.IsNullOrWhiteSpace(hamTelefon)) return null;
            string rakamlar = Regex.Replace(hamTelefon, @"\D", "");

            if (rakamlar.Length == 11 && rakamlar.StartsWith("0"))
                rakamlar = rakamlar[1..];
            else if (rakamlar.Length == 12 && rakamlar.StartsWith("90"))
                rakamlar = rakamlar[2..];

            if (rakamlar.Length != 10) return null;
            return $"+90 {rakamlar[..3]} {rakamlar[3..6]} {rakamlar[6..8]} {rakamlar[8..10]}";
        }
    }
}