using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using StajYönetimSistemi.Models;

namespace StajYönetimSistemi.Services
{
    public record GoogleFormGonderimSonucu(bool Basarili, string Mesaj);

    public class GoogleFormServisi
    {
        private readonly HttpClient _http;
        private readonly Ek17BelgeServisi _ek17BelgeServisi;

        public GoogleFormServisi(HttpClient http, Ek17BelgeServisi ek17BelgeServisi)
        {
            _http = http;
            _ek17BelgeServisi = ek17BelgeServisi;
        }

        public static bool GecerliGoogleFormUrlMi(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;

            var host = uri.Host.ToLowerInvariant();
            return host == "forms.gle"
                || (host == "docs.google.com" && uri.AbsolutePath.Contains("/forms/", StringComparison.OrdinalIgnoreCase));
        }

        public async Task<GoogleFormGonderimSonucu> OtomatikDoldurVeGonderAsync(Evrak evrak, Ogrenci ogrenci)
        {
            if (!GecerliGoogleFormUrlMi(evrak.GoogleFormUrl))
                return new(false, "Geçerli bir Google Form URL'si tanımlanmamış.");

            try
            {
                var ek17 = await _ek17BelgeServisi.FormVerisiGetirAsync(evrak.Id);

                string adSoyad = (ek17?.AdSoyad ?? ogrenci.AdSoyad ?? string.Empty).Trim();
                int sonBosluk = adSoyad.LastIndexOf(' ');
                string adi = sonBosluk > 0 ? adSoyad[..sonBosluk].Trim() : adSoyad;
                string soyadi = sonBosluk > 0 ? adSoyad[(sonBosluk + 1)..].Trim() : string.Empty;

                string tc = ek17?.TcKimlik ?? ogrenci.TcKimlik ?? string.Empty;
                string uyruk = string.IsNullOrWhiteSpace(ek17?.Uyruk) ? (ogrenci.Uyruk ?? "T.C.") : ek17.Uyruk;
                string tcUyruk = uyruk.Equals("T.C.", StringComparison.OrdinalIgnoreCase) || uyruk.Equals("TC", StringComparison.OrdinalIgnoreCase)
                    ? tc
                    : $"{tc} ({uyruk})";

                string dogumTarihi = !string.IsNullOrWhiteSpace(ek17?.DogumTarihi)
                    ? ek17.DogumTarihi
                    : (ogrenci.DogumTarihi?.ToString("dd.MM.yyyy") ?? string.Empty);

                string saglikStatusu = !string.IsNullOrWhiteSpace(ek17?.SaglikStatusu)
                    ? ek17.SaglikStatusu
                    : (ogrenci.SaglikYardimiStatusu ?? string.Empty);

                string baslangicTarihi = !string.IsNullOrWhiteSpace(ek17?.BaslangicTarihi)
                    ? ek17.BaslangicTarihi
                    : (evrak.StajBaslangicTarihi?.ToString("dd.MM.yyyy") ?? string.Empty);

                string bitisTarihi = !string.IsNullOrWhiteSpace(ek17?.BitisTarihi)
                    ? ek17.BitisTarihi
                    : (evrak.StajBitisTarihi?.ToString("dd.MM.yyyy") ?? string.Empty);

                string toplamGun = (ek17 != null && ek17.ToplamGun > 0 ? ek17.ToplamGun : evrak.HesaplananStajGunu).ToString();
                string devamEtmedigiGunler = "0";
                string yurtdisiStajiMi = string.IsNullOrWhiteSpace(evrak.YurtdisiStajiMi) ? "Hayır" : evrak.YurtdisiStajiMi;

                string kurumAdi = !string.IsNullOrWhiteSpace(ek17?.KurumAdi) ? ek17.KurumAdi : (evrak.KurumAdi ?? string.Empty);
                string kurumAdres = !string.IsNullOrWhiteSpace(ek17?.KurumAdres) ? ek17.KurumAdres : (evrak.KurumAdresi ?? string.Empty);
                string isletmeAdAdres = string.Join(" - ", new[] { kurumAdi, kurumAdres }.Where(x => !string.IsNullOrWhiteSpace(x)));

                string ogrenciNo = !string.IsNullOrWhiteSpace(ek17?.OgrenciNo) ? ek17.OgrenciNo : (ogrenci.OgrenciNo ?? string.Empty);
                string iletisimNo = !string.IsNullOrWhiteSpace(ek17?.Telefon) ? ek17.Telefon : (ogrenci.TelefonNo ?? string.Empty);
                string eposta = !string.IsNullOrWhiteSpace(ek17?.Eposta) ? ek17.Eposta : (ogrenci.Eposta ?? string.Empty);

                using var yanit = await _http.GetAsync(evrak.GoogleFormUrl);
                var sonUrl = yanit.RequestMessage?.RequestUri?.ToString() ?? evrak.GoogleFormUrl!;
                var html = await yanit.Content.ReadAsStringAsync();

                var etiketliAlanlar = BaslikliEntryIdleriCoz(html);
                var siraliEntryIdler = Regex.Matches(html, @"name=""(entry\.[0-9]+)""")
                    .Select(m => m.Groups[1].Value)
                    .Distinct()
                    .ToList();

                if (siraliEntryIdler.Count == 0 && etiketliAlanlar.Count > 0)
                    siraliEntryIdler = etiketliAlanlar.Select(x => x.EntryId).Distinct().ToList();

                if (siraliEntryIdler.Count == 0)
                    return new(false, "Google Form üzerindeki form alanları (entry ID) okunamadı. Form herkese açık olmayabilir.");

                var postUrl = Regex.Replace(sonUrl, @"/viewform.*$", "/formResponse", RegexOptions.IgnoreCase);
                if (!postUrl.EndsWith("/formResponse", StringComparison.OrdinalIgnoreCase))
                    postUrl = postUrl.TrimEnd('/') + "/formResponse";

                var sutunHaritasi = new (string[] Anahtarlar, string Deger)[]
                {
                    (["ISLETME", "KURUM"], isletmeAdAdres),
                    (["E-POSTA", "EPOSTA", "MAIL", "EMAIL"], eposta),
                    (["TELEFON", "ILETISIM", "GSM", "CEP"], iletisimNo),
                    (["OGRENCI NO", "OGRENCI NUMARA"], ogrenciNo),
                    (["T.C", "TC", "KIMLIK", "UYRUK"], tcUyruk),
                    (["DOGUM"], dogumTarihi),
                    (["SAGLIK"], saglikStatusu),
                    (["BASLANGIC"], baslangicTarihi),
                    (["BITIS"], bitisTarihi),
                    (["DEVAM ETMEDIGI"], devamEtmedigiGunler),
                    (["YAPTIGI GUN", "STAJ GUN", "TOPLAM GUN", "GUN SAYISI"], toplamGun),
                    (["YURTDISI"], yurtdisiStajiMi)
                };

                var formVerisi = new List<KeyValuePair<string, string>>();
                var kullanilanEntryler = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (etiketliAlanlar.Count > 0)
                {
                    foreach (var (entryId, baslik) in etiketliAlanlar)
                    {
                        string norm = MetinNormallestir(baslik);
                        var kelimeler = Regex.Split(norm, @"[^A-Z0-9]+").Where(w => w.Length > 0).ToHashSet();
                        string? eslesenDeger = null;

                        foreach (var (anahtarlar, deger) in sutunHaritasi)
                        {
                            if (anahtarlar.Any(k => norm.Contains(k, StringComparison.Ordinal)))
                            {
                                eslesenDeger = deger;
                                break;
                            }
                        }

                        if (eslesenDeger == null)
                        {
                            bool adVar = kelimeler.Contains("ADI") || kelimeler.Contains("AD");
                            bool soyadVar = kelimeler.Contains("SOYADI") || kelimeler.Contains("SOYAD");

                            if (adVar && soyadVar)
                                eslesenDeger = adSoyad;
                            else if (soyadVar)
                                eslesenDeger = soyadi;
                            else if (adVar)
                                eslesenDeger = adi;
                        }

                        if (eslesenDeger != null && kullanilanEntryler.Add(entryId))
                            formVerisi.Add(new KeyValuePair<string, string>(entryId, eslesenDeger));
                    }
                }

                if (formVerisi.Count == 0)
                {
                    var yedekSirali = new[]
                    {
                        adi, soyadi, tcUyruk, dogumTarihi, saglikStatusu,
                        baslangicTarihi, bitisTarihi, toplamGun, devamEtmedigiGunler,
                        yurtdisiStajiMi, isletmeAdAdres, ogrenciNo, iletisimNo, eposta
                    };
                    for (int i = 0; i < Math.Min(siraliEntryIdler.Count, yedekSirali.Length); i++)
                    {
                        formVerisi.Add(new KeyValuePair<string, string>(siraliEntryIdler[i], yedekSirali[i]));
                    }
                }

                using var icerik = new FormUrlEncodedContent(formVerisi);
                using var postYanit = await _http.PostAsync(postUrl, icerik);

                return postYanit.IsSuccessStatusCode
                    ? new(true, "EK-17 bilgileri ile Öğrenci No, Telefon ve E-posta alanları Google Form'a otomatik olarak kaydedildi.")
                    : new(false, $"Google Form yanıt kodu: {(int)postYanit.StatusCode}. Form zorunlu alanları farklı olabilir.");
            }
            catch (Exception ex)
            {
                return new(false, "Google Form gönderimi sırasında bağlantı hatası: " + ex.Message);
            }
        }

        private static List<(string EntryId, string Baslik)> BaslikliEntryIdleriCoz(string html)
        {
            var sonuc = new List<(string EntryId, string Baslik)>();
            var match = Regex.Match(html, @"FB_PUBLIC_LOAD_DATA_\s*=\s*(\[[\s\S]*?\]);\s*</script>");
            if (!match.Success) return sonuc;

            try
            {
                using var doc = JsonDocument.Parse(match.Groups[1].Value);
                if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() < 2)
                    return sonuc;

                var formGovde = doc.RootElement[1];
                if (formGovde.ValueKind != JsonValueKind.Array || formGovde.GetArrayLength() < 2)
                    return sonuc;

                var sorular = formGovde[1];
                if (sorular.ValueKind != JsonValueKind.Array)
                    return sonuc;

                foreach (var soru in sorular.EnumerateArray())
                {
                    if (soru.ValueKind != JsonValueKind.Array || soru.GetArrayLength() < 5)
                        continue;

                    string baslik = soru[1].ValueKind == JsonValueKind.String ? (soru[1].GetString() ?? string.Empty) : string.Empty;
                    var altAlanlar = soru[4];
                    if (altAlanlar.ValueKind != JsonValueKind.Array || altAlanlar.GetArrayLength() == 0)
                        continue;

                    var ilkAlan = altAlanlar[0];
                    if (ilkAlan.ValueKind == JsonValueKind.Array && ilkAlan.GetArrayLength() > 0 && ilkAlan[0].TryGetInt64(out long id))
                    {
                        sonuc.Add(($"entry.{id}", baslik));
                    }
                }
            }
            catch { }

            return sonuc;
        }

        private static string MetinNormallestir(string metin)
        {
            var tr = new CultureInfo("tr-TR");
            return metin.ToUpper(tr)
                .Replace('İ', 'I').Replace('Ş', 'S').Replace('Ğ', 'G')
                .Replace('Ü', 'U').Replace('Ö', 'O').Replace('Ç', 'C');
        }
    }
}