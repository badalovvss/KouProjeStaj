using Microsoft.AspNetCore.Http;

namespace StajYönetimSistemi.Services
{
    // Dosyalar wwwroot DIŞINDA (App_Data/uploads) saklanır; böylece link bilen herkes indiremez.
    // İndirme yalnızca yetki kontrolü olan controller action'ları üzerinden yapılır.
    public class YerelDosyaDepolamaServisi : IDosyaDepolamaServisi
    {
        public string TamYolGetir(string dosyaYolu) => Path.Combine(_klasor, Path.GetFileName(dosyaYolu));
        public const long MaksimumBoyut = 10 * 1024 * 1024; // 10 MB

        private static readonly Dictionary<string, string> MimeTurleri = new()
        {
            ["pdf"] = "application/pdf",
            ["doc"] = "application/msword",
            ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ["jpg"] = "image/jpeg",
            ["jpeg"] = "image/jpeg",
            ["png"] = "image/png",
        };

        // Dosyanın ilk baytları (imza). Uzantısı değiştirilmiş dosyaları yakalar.
        private static readonly Dictionary<string, byte[]> Imzalar = new()
        {
            ["pdf"] = new byte[] { 0x25, 0x50, 0x44, 0x46 },                    // %PDF
            ["doc"] = new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 },
            ["docx"] = new byte[] { 0x50, 0x4B, 0x03, 0x04 },                    // ZIP
            ["jpg"] = new byte[] { 0xFF, 0xD8, 0xFF },
            ["jpeg"] = new byte[] { 0xFF, 0xD8, 0xFF },
            ["png"] = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
        };

        private readonly string _klasor;

        public YerelDosyaDepolamaServisi(IWebHostEnvironment env)
        {
            _klasor = Path.Combine(env.ContentRootPath, "App_Data", "uploads");
            Directory.CreateDirectory(_klasor);
        }

        public DosyaDogrulamaSonucu Dogrula(IFormFile dosya)
        {
            if (dosya == null || dosya.Length == 0)
                return new(false, "Lütfen yüklenecek bir dosya seçin.", "", "");

            if (dosya.Length > MaksimumBoyut)
                return new(false, "Dosya boyutu en fazla 10 MB olabilir.", "", "");

            var format = Path.GetExtension(dosya.FileName).TrimStart('.').ToLowerInvariant();
            if (!MimeTurleri.TryGetValue(format, out var mime))
                return new(false, "Sadece Word, PDF, JPEG ve PNG formatındaki belgeler kabul edilmektedir.", "", "");

            var imza = Imzalar[format];
            var okunan = new byte[imza.Length];
            using (var s = dosya.OpenReadStream())
            {
                int toplam = 0, n;
                while (toplam < okunan.Length && (n = s.Read(okunan, toplam, okunan.Length - toplam)) > 0)
                    toplam += n;
                if (toplam < imza.Length || !okunan.SequenceEqual(imza))
                    return new(false, "Dosyanın içeriği uzantısıyla uyuşmuyor. Lütfen geçerli bir belge yükleyin.", "", "");
            }

            return new(true, null, format, mime);
        }

        public async Task<string> KaydetAsync(IFormFile dosya, string format)
        {
            // Orijinal adı diske yazmıyoruz (yol enjeksiyonu riskine karşı); sadece GUID + uzantı.
            var dosyaYolu = $"{Guid.NewGuid():N}.{format}";
            var tamYol = Path.Combine(_klasor, dosyaYolu);
            await using var stream = new FileStream(tamYol, FileMode.CreateNew);
            await dosya.CopyToAsync(stream);
            return dosyaYolu;
        }

        public Stream? Ac(string dosyaYolu)
        {
            var guvenliAd = Path.GetFileName(dosyaYolu);
            var tamYol = Path.Combine(_klasor, guvenliAd);
            return File.Exists(tamYol) ? File.OpenRead(tamYol) : null;
        }

        public void Sil(string dosyaYolu)
        {
            var tamYol = Path.Combine(_klasor, Path.GetFileName(dosyaYolu));
            if (File.Exists(tamYol)) File.Delete(tamYol);
        }
    }
}
