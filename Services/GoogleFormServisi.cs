using System.Text.RegularExpressions;
using StajYönetimSistemi.Models;

namespace StajYönetimSistemi.Services
{
    public record GoogleFormGonderimSonucu(bool Basarili, string Mesaj);

    public class GoogleFormServisi
    {
        private readonly HttpClient _http;

        public GoogleFormServisi(HttpClient http) => _http = http;

        // §4.6: Google Form URL format kontrolü
        public static bool GecerliGoogleFormUrlMi(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;

            var host = uri.Host.ToLowerInvariant();
            return host == "forms.gle"
                || (host == "docs.google.com" && uri.AbsolutePath.Contains("/forms/", StringComparison.OrdinalIgnoreCase));
        }

        // §4.6: Belge "Tamamlandı" statüsüne geçtiğinde bilgileri Google Form'a otomatik kaydeder
        public async Task<GoogleFormGonderimSonucu> OtomatikDoldurVeGonderAsync(Evrak evrak, Ogrenci ogrenci)
        {
            if (!GecerliGoogleFormUrlMi(evrak.GoogleFormUrl))
                return new(false, "Geçerli bir Google Form URL'si tanımlanmamış.");

            try
            {
                // forms.gle kısa linkiyse yönlendirmeyi takip edip gerçek viewform URL'sine ulaşır
                using var yanit = await _http.GetAsync(evrak.GoogleFormUrl);
                var sonUrl = yanit.RequestMessage?.RequestUri?.ToString() ?? evrak.GoogleFormUrl!;
                var html = await yanit.Content.ReadAsStringAsync();

                // Sayfadaki entry.123456789 alan adlarını sırasıyla yakala
                var entryIdler = Regex.Matches(html, @"name=""(entry\.[0-9]+)""")
                    .Select(m => m.Groups[1].Value)
                    .Distinct()
                    .ToList();

                if (entryIdler.Count == 0)
                {
                    // FB_PUBLIC_LOAD_DATA_ içindeki sayısal alan ID'lerini yedek olarak tara
                    entryIdler = Regex.Matches(html, @"\[\[([0-9]{6,12}),")
                        .Select(m => $"entry.{m.Groups[1].Value}")
                        .Distinct()
                        .ToList();
                }

                if (entryIdler.Count == 0)
                    return new(false, "Google Form üzerindeki form alanları (entry ID) okunamadı. Form herkese açık olmayabilir.");

                var postUrl = Regex.Replace(sonUrl, @"/viewform.*$", "/formResponse", RegexOptions.IgnoreCase);
                if (!postUrl.EndsWith("/formResponse", StringComparison.OrdinalIgnoreCase))
                    postUrl = postUrl.TrimEnd('/') + "/formResponse";

                // Öğrenci ve staj bilgilerini formdaki alanlara sırayla eşle
                var degerler = new[]
                {
                    ogrenci.AdSoyad,
                    ogrenci.OgrenciNo,
                    ogrenci.TcKimlik,
                    ogrenci.Bolum,
                    ogrenci.Eposta,
                    ogrenci.TelefonNo,
                    evrak.OgretimYariyili ?? "",
                    evrak.StajBaslangicTarihi?.ToString("dd.MM.yyyy") ?? "",
                    evrak.StajBitisTarihi?.ToString("dd.MM.yyyy") ?? "",
                    evrak.HesaplananStajGunu.ToString()
                };

                var formVerisi = new List<KeyValuePair<string, string>>();
                for (int i = 0; i < Math.Min(entryIdler.Count, degerler.Length); i++)
                {
                    formVerisi.Add(new KeyValuePair<string, string>(entryIdler[i], degerler[i]));
                }

                using var icerik = new FormUrlEncodedContent(formVerisi);
                using var postYanit = await _http.PostAsync(postUrl, icerik);

                return postYanit.IsSuccessStatusCode
                    ? new(true, "Belge bilgileri Google Form'a otomatik olarak kaydedildi.")
                    : new(false, $"Google Form yanıt kodu: {(int)postYanit.StatusCode}. Form zorunlu alanları farklı olabilir.");
            }
            catch (Exception ex)
            {
                return new(false, "Google Form gönderimi sırasında bağlantı hatası: " + ex.Message);
            }
        }
    }
}