using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Tesseract;

namespace StajYönetimSistemi.Services
{
    public class Ek16OcrServisi : IOcrServisi
    {
        private readonly string _tessdataYolu;

        public Ek16OcrServisi(IWebHostEnvironment env)
        {
            _tessdataYolu = Path.Combine(env.ContentRootPath, "tessdata");
        }

        public async Task<Ek16OkunanVeri> BelgeOkuAsync(string tamDosyaYolu, string format)
        {
            var ekBulgular = new List<OcrEkBulgu>();
            string metin = await Task.Run(() => MetinCikar(tamDosyaYolu, format, ekBulgular));
            return AlanlariAyristir(metin, ekBulgular);
        }

        private string MetinCikar(string yol, string format, List<OcrEkBulgu> ekBulgular)
        {
            var ext = format.ToLowerInvariant().TrimStart('.');
            if (ext == "pdf")
            {
                var sb = new StringBuilder();
                using var reader = new PdfReader(yol);
                using var pdfDoc = new PdfDocument(reader);
                for (int i = 1; i <= pdfDoc.GetNumberOfPages(); i++)
                    sb.AppendLine(PdfTextExtractor.GetTextFromPage(pdfDoc.GetPage(i)));
                return sb.ToString();
            }

            if (ext == "docx")
            {
                using var zip = ZipFile.OpenRead(yol);
                var entry = zip.GetEntry("word/document.xml");
                if (entry == null) return string.Empty;
                using var stream = entry.Open();
                var doc = XDocument.Load(stream);
                var satirlar = doc.Descendants()
                    .Where(x => x.Name.LocalName == "p")
                    .Select(p => string.Concat(p.Descendants().Where(t => t.Name.LocalName == "t").Select(t => t.Value)).Trim())
                    .Where(s => !string.IsNullOrWhiteSpace(s));
                return string.Join(Environment.NewLine, satirlar);
            }

            if (ext == "doc")
            {
                return EskiDocMetinCikar(yol, ekBulgular);
            }

            if (ext is "jpg" or "jpeg" or "png")
            {
                return GorseldenOcrIleOku(yol, ekBulgular);
            }

            return string.Empty;
        }

        private string GorseldenOcrIleOku(string resimYolu, List<OcrEkBulgu> ekBulgular)
        {
            if (!Directory.Exists(_tessdataYolu))
            {
                ekBulgular.Add(new OcrEkBulgu("HATA", "ocr.motor", "Görsel OCR/HTR veri dizini (tessdata) bulunamadı."));
                return string.Empty;
            }

            try
            {
                using var engine = new TesseractEngine(_tessdataYolu, "tur+eng", EngineMode.Default);
                engine.SetVariable("preserve_interword_spaces", "1");
                using var hamImg = Pix.LoadFromFile(resimYolu);
                using var griImg = hamImg.Depth > 8 ? hamImg.ConvertRGBToGray() : hamImg.Clone();
                using var olcekliImg = griImg.Width < 1600 ? griImg.Scale(2.0f, 2.0f) : griImg.Clone();
                using var ikiliImg = (olcekliImg.Depth == 8 ? olcekliImg.BinarizeOtsuAdaptiveThreshold(200, 200, 10, 10, 0.1f) : olcekliImg.Clone());

                // 1. Aşama: Matbu form alanları (OCR)
                using var page = engine.Process(ikiliImg, PageSegMode.Auto);
                float guven = page.GetMeanConfidence();
                string matbuMetin = page.GetText() ?? string.Empty;

                // 2. Aşama: El yazısı (HTR) seyrek alan taraması
                using var htrPage = engine.Process(ikiliImg, PageSegMode.SparseText);
                string htrMetin = htrPage.GetText() ?? string.Empty;
                float htrGuven = htrPage.GetMeanConfidence();

                var birlesikSatirlar = matbuMetin
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();

                foreach (var satir in htrMetin.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (satir.Length >= 3 && !birlesikSatirlar.Any(m => m.Contains(satir, StringComparison.OrdinalIgnoreCase)))
                        birlesikSatirlar.Add(satir);
                }

                string metin = string.Join(Environment.NewLine, birlesikSatirlar);
                float ortGuven = Math.Max(guven, htrGuven);

                ekBulgular.Add(new OcrEkBulgu("BILGI", "ocr.htr",
                    $"Görsel OCR + El Yazısı (HTR) çift aşamalı tarama tamamlandı (Güven: %{ortGuven * 100:F0})."));

                if (ortGuven < 0.45f || string.IsNullOrWhiteSpace(metin))
                {
                    ekBulgular.Add(new OcrEkBulgu("UYARI", "ocr.guven",
                        $"Görsel/el yazısı (HTR) okuma güven oranı düşük (%{ortGuven * 100:F0}). Alanları kontrol ediniz."));
                }
                return metin;
            }
            catch (Exception ex)
            {
                ekBulgular.Add(new OcrEkBulgu("HATA", "ocr.gorsel", $"Görsel OCR işlemi başarısız: {ex.Message}"));
                return string.Empty;
            }
        }

        private static string EskiDocMetinCikar(string yol, List<OcrEkBulgu> ekBulgular)
        {
            byte[] bytes = File.ReadAllBytes(yol);
            if (bytes.Length >= 2 && bytes[0] == 0x50 && bytes[1] == 0x4B)
            {
                using var zip = ZipFile.OpenRead(yol);
                var entry = zip.GetEntry("word/document.xml");
                if (entry != null)
                {
                    using var stream = entry.Open();
                    var doc = XDocument.Load(stream);
                    return string.Join(Environment.NewLine, doc.Descendants()
                        .Where(x => x.Name.LocalName == "p")
                        .Select(p => string.Concat(p.Descendants().Where(t => t.Name.LocalName == "t").Select(t => t.Value)).Trim())
                        .Where(s => !string.IsNullOrWhiteSpace(s)));
                }
            }

            var sb = new StringBuilder();
            string utf16 = Encoding.Unicode.GetString(bytes);
            foreach (Match m in Regex.Matches(utf16, @"[A-Za-zÇĞİÖŞÜçğıöşü0-9\s\.,:/\-@\(\)\+\*]{6,}"))
            {
                string parca = Regex.Replace(m.Value, @"\s+", " ").Trim();
                if (parca.Length >= 6) sb.AppendLine(parca);
            }

            if (sb.Length < 40)
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                string win1254 = Encoding.GetEncoding(1254).GetString(bytes);
                foreach (Match m in Regex.Matches(win1254, @"[A-Za-zÇĞİÖŞÜçğıöşü0-9\s\.,:/\-@\(\)\+\*]{6,}"))
                {
                    string parca = Regex.Replace(m.Value, @"\s+", " ").Trim();
                    if (parca.Length >= 6) sb.AppendLine(parca);
                }
            }

            ekBulgular.Add(new OcrEkBulgu("BILGI", "ocr.doc", "Word 97-2003 (.doc) ikili akış metin ayrıştırması tamamlandı."));
            return sb.ToString();
        }

        private static Ek16OkunanVeri AlanlariAyristir(string metin, List<OcrEkBulgu> ekBulgular)
        {
            var veri = new Ek16OkunanVeri
            {
                HamMetin = metin,
                EkBulgular = ekBulgular
            };
            if (string.IsNullOrWhiteSpace(metin)) return veri;

            // 1. Öğrenci Kimlik & İletişim Alanları
            veri.AdSoyad = DegerBul(metin, @"Ad[ıi]\s*Soyad[ıi]\s*[:\-]?\s*([^\r\n]+)");

            var uyrukHam = DegerBul(metin, @"Uyru[ğg]u\s*[:\-]?\s*(T\.?C\.?|TC|[A-ZÇĞİÖŞÜa-zçğıöşü]+)");
            veri.Uyruk = uyrukHam != null && Regex.IsMatch(uyrukHam, @"^(T\.?C\.?|Türkiye)$", RegexOptions.IgnoreCase)
                ? "TC"
                : uyrukHam;

            var kimlikMatch = Regex.Match(metin, @"\b\d{11}\b");
            veri.TcKimlik = kimlikMatch.Success ? kimlikMatch.Value : null;
            if (!KimlikGecerliMi(veri.TcKimlik, veri.Uyruk))
            {
                veri.EkBulgular.Add(new OcrEkBulgu("HATA", "ogrenci.kimlik",
                    "T.C. Kimlik No 11 haneli ve 0 ile başlamamalı; yabancı uyruklu öğrencilerde 99 ile başlamalıdır."));
            }

            var ogrNoMatch = Regex.Match(metin, @"\b\d{9}\b");
            veri.OgrenciNo = ogrNoMatch.Success ? ogrNoMatch.Value : null;

            var dogumMatch = Regex.Match(metin, @"Do[ğg]um\s*Tarihi\s*[:\-]?\s*(\d{2}\.\d{2}\.\d{4}|\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase);
            if (dogumMatch.Success && TarihCoz(dogumMatch.Groups[1].Value, out var dogumDt))
                veri.DogumTarihi = dogumDt.ToString("yyyy-MM-dd");

            veri.Bolum = DegerBul(metin, @"B[öo]l[üu]m[üu]?\s*[:\-]?\s*([^\r\n]+)");

            var epostalar = Regex.Matches(metin, @"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}");
            if (epostalar.Count > 0) veri.Eposta = epostalar[0].Value;
            if (epostalar.Count > 1) veri.KurumEposta = epostalar[1].Value;

            var telefonlar = Regex.Matches(metin, @"\+90 \d{3} \d{3} \d{2} \d{2}");
            veri.TelefonNo = telefonlar.Count > 0 ? telefonlar[0].Value : null;
            veri.KurumTelefon = telefonlar.Count > 1 ? telefonlar[1].Value : null;

            if (string.IsNullOrWhiteSpace(veri.TelefonNo))
                veri.EkBulgular.Add(new OcrEkBulgu("HATA", "ogrenci.telefon", "Öğrenci telefonu '+90 xxx xxx xx xx' formatında olmalıdır."));

            // Açık adres sırası: Mahalle, Cadde/Sokak, Bina No, Daire No, İlçe/İl
            veri.IkametgahAdresi = DegerBul(metin, @"(?:[İI]kametgah\s*Adresi|[ÖO][ğg]renci\s*Adresi|Adres)\s*[:\-]?\s*([^\r\n]+)");
            if (AdresSirasiAyristir(veri.IkametgahAdresi, out var ogrAdres, out var ogrAdresHata))
                veri.OgrenciAdresParcalari = ogrAdres;
            else
                veri.EkBulgular.Add(new OcrEkBulgu("HATA", "ogrenci.adres", ogrAdresHata!));

            var saglikHam = DegerBul(metin, @"Sa[ğg]l[ıi]k\s*Yard[ıi]m[ıi]?\s*Stat[üu]s[üu][ \t]*[:\-]?[ \t]*([^\r\n]+)");
            if (!string.IsNullOrWhiteSpace(saglikHam))
            {
                var temizSaglik = Regex.Replace(saglikHam.Trim(), @"^[1-6]\s*[\-\(\)]\s*|\)$", "").Trim();
                veri.SaglikYardimiStatusu = temizSaglik switch
                {
                    "1" => "Kendi sigortasından yararlanıyor",
                    "2" => "Ailesi üzerinden yararlanıyor",
                    "3" => "Sağlık yardımı almıyor",
                    "4" => "Genel Sağlık Sigortası (GSS) kapsamında",
                    "5" => "Yabancı uyruklu öğrenci sigortası",
                    _ => temizSaglik
                };
            }

            // 2. Staj Tarihleri & Öğretim Yılı/Dönemi
            var yilDonemMatch = Regex.Match(metin, @"\b(20\d{2}-20\d{2})\s*(G[üu]z|Bahar|Yaz)\b", RegexOptions.IgnoreCase);
            if (yilDonemMatch.Success)
            {
                veri.OgretimYili = yilDonemMatch.Groups[1].Value;
                veri.OgretimYariyili = yilDonemMatch.Groups[2].Value;
            }

            var teslimMatch = Regex.Match(metin, @"Teslim\s*Tarihi\s*[:\-]?\s*(20\d{2}-\d{2}-\d{2}|\d{2}\.\d{2}\.20\d{2})", RegexOptions.IgnoreCase);
            if (teslimMatch.Success && TarihCoz(teslimMatch.Groups[1].Value, out var teslimDt))
                veri.BelgedekiTeslimTarihi = teslimDt;

            var basMatch = Regex.Match(metin, @"(?:Staj\s*)?Ba[şs]lang[ıi][çc]\s*Tarihi\s*[:\-]?\s*(20\d{2}-\d{2}-\d{2}|\d{2}\.\d{2}\.20\d{2})", RegexOptions.IgnoreCase);
            var bitMatch = Regex.Match(metin, @"(?:Staj\s*)?Biti[şs]\s*Tarihi\s*[:\-]?\s*(20\d{2}-\d{2}-\d{2}|\d{2}\.\d{2}\.20\d{2})", RegexOptions.IgnoreCase);

            if (basMatch.Success && TarihCoz(basMatch.Groups[1].Value, out var basDt))
                veri.BelgedekiBaslangicTarihi = basDt;
            if (bitMatch.Success && TarihCoz(bitMatch.Groups[1].Value, out var bitDt))
                veri.BelgedekiBitisTarihi = bitDt;

            if (!veri.BelgedekiBaslangicTarihi.HasValue || !veri.BelgedekiBitisTarihi.HasValue)
            {
                var stajBolumu = Regex.Match(metin, @"2\.\s*STAJ.*?(?=3\.|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                var tarihAlani = stajBolumu.Success ? stajBolumu.Value : metin;
                var bulunanTarihler = new List<DateTime>();
                foreach (Match tm in Regex.Matches(tarihAlani, @"\b(20\d{2}-\d{2}-\d{2}|\d{2}\.\d{2}\.20\d{2})\b"))
                {
                    if (TarihCoz(tm.Groups[1].Value, out var dt) && dt != veri.BelgedekiTeslimTarihi && !bulunanTarihler.Contains(dt))
                        bulunanTarihler.Add(dt);
                }
                bulunanTarihler.Sort();
                if (!veri.BelgedekiBaslangicTarihi.HasValue && bulunanTarihler.Count > 0) veri.BelgedekiBaslangicTarihi = bulunanTarihler[0];
                if (!veri.BelgedekiBitisTarihi.HasValue && bulunanTarihler.Count > 1) veri.BelgedekiBitisTarihi = bulunanTarihler[1];
            }

            var gunMatch = Regex.Match(metin, @"(?:Staj\s*S[üu]resi|Toplam\s*(?:[İI][şs]\s*|Staj\s*)?G[üu]n[üu]?|G[üu]n\s*Say[ıi]s[ıi])\s*[:\-]?\s*(\d{1,3})", RegexOptions.IgnoreCase);
            if (gunMatch.Success && int.TryParse(gunMatch.Groups[1].Value, out int okunanGun))
                veri.BelgedekiStajGunu = okunanGun;

            // 3. İşveren Bilgileri & Adres Sırası
            veri.KurumAdi = DegerBul(metin, @"(?:Kurum|[İI][şs]letme|Firma|[İI][şs]veren)\s*(?:Ad[ıi]|Unvan[ıi])\s*[:\-]?\s*([^\r\n]+)");
            veri.KurumYetkili = DegerBul(metin, @"(?:Yetkili\s*Ad[ıi]\s*Soyad[ıi]|[İI][şs]veren\s*Yetkilisi)\s*[:\-]?\s*([^\r\n]+)");
            veri.KurumAdresi = DegerBul(metin, @"(?:Kurum|[İI][şs]letme|Firma|[İI][şs]veren)\s*Adresi\s*[:\-]?\s*([^\r\n]+)");

            if (AdresSirasiAyristir(veri.KurumAdresi, out var kurumAdres, out var kurumAdresHata))
                veri.KurumAdresParcalari = kurumAdres;
            else
                veri.EkBulgular.Add(new OcrEkBulgu("HATA", "isveren.adres", kurumAdresHata!));

            var muhMatch = Regex.Match(metin, @"M[üu]hendis\s*Say[ıi]s[ıi]\s*[:\-]?\s*(\d{1,4})", RegexOptions.IgnoreCase);
            if (muhMatch.Success && int.TryParse(muhMatch.Groups[1].Value, out int muhSayisi))
                veri.MuhendisSayisi = muhSayisi;

            veri.MuhendisMezunBolum = DegerBul(metin, @"Mezun\s*Oldu[ğg]u\s*B[öo]l[üu]m\s*[:\-]?\s*([^\r\n]+)");

            // 4. İmza ve Kaşe Kuralları (PDF §6.4): Öğrenci ve Danışman boş; İşveren imzalı VE kaşeli
            var ogrenciOnayAlani = DegerBul(metin, @"[ÖO][ğg]renci[ \t]*(?:Onay[ıi]|[İI]mza(?:s[ıi])?)[ \t]*[:\-]?[ \t]*([^\r\n]{0,80})");
            var danismanOnayAlani = DegerBul(metin, @"(?:Dan[ıi][şs]man|Staj[ \t]*Komisyonu)[ \t]*(?:Onay[ıi]|[İI]mza(?:s[ıi])?)[ \t]*[:\-]?[ \t]*([^\r\n]{0,80})");

            var isverenOnaySatirlari = Regex.Matches(metin, @"^.*(?:[İI][şs]veren|Kurum\s*Yetkilisi)\s*(?:Onay[ıi]|[İI]mza|Ka[şs]e).*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                .Select(m => m.Value.Trim())
                .ToList();
            string isverenOnayAlani = string.Join(" ", isverenOnaySatirlari);

            veri.OgrenciOnayiDoluMu = !string.IsNullOrWhiteSpace(ogrenciOnayAlani)
                && !Regex.IsMatch(ogrenciOnayAlani, @"^(boş|imza|tarih|\s|_|-|\.)+$", RegexOptions.IgnoreCase);

            veri.DanismanOnayiDoluMu = !string.IsNullOrWhiteSpace(danismanOnayAlani)
                && !Regex.IsMatch(danismanOnayAlani, @"^(boş|imza|tarih|\s|_|-|\.)+$", RegexOptions.IgnoreCase);

            veri.IsverenImzaDoluMu = !string.IsNullOrWhiteSpace(isverenOnayAlani)
                && Regex.IsMatch(isverenOnayAlani, @"(?:[İI]mza(?:l[ıi])?|Onayland[ıi]|Yetkili)", RegexOptions.IgnoreCase);

            veri.IsverenKaseDoluMu = !string.IsNullOrWhiteSpace(isverenOnayAlani)
                && Regex.IsMatch(isverenOnayAlani, @"(?:Ka[şs]e(?:li)?|M[üu]h[üu]r|Ltd\.?|A\.?[ŞS]\.?|Tic\.?|San\.?|Vergi)", RegexOptions.IgnoreCase);

            return veri;
        }

        public static bool KimlikGecerliMi(string? kimlik, string? uyruk)
        {
            if (string.IsNullOrWhiteSpace(kimlik) || !Regex.IsMatch(kimlik, @"^\d{11}$"))
                return false;

            bool tcMi = string.Equals(uyruk?.Trim(), "TC", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(uyruk?.Trim(), "T.C.", StringComparison.OrdinalIgnoreCase);

            return tcMi
                ? kimlik[0] != '0' && !kimlik.StartsWith("99", StringComparison.Ordinal)
                : !string.IsNullOrWhiteSpace(uyruk) && kimlik.StartsWith("99", StringComparison.Ordinal);
        }

        public static bool AdresSirasiAyristir(string? hamAdres, out YapilandirilmisAdres adres, out string? hata)
        {
            adres = new YapilandirilmisAdres(null, null, null, null, null, null);
            hata = null;

            if (string.IsNullOrWhiteSpace(hamAdres))
            {
                hata = "Açık adres boş olamaz ('Mahalle, Cadde/Sokak, Bina No, Daire No, İlçe/İl' sırasıyla yazılmalıdır).";
                return false;
            }

            var parcalar = hamAdres.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parcalar.Length < 5)
            {
                hata = "Açık adres 'Mahalle, Cadde/Sokak, Bina No, Daire No, İlçe/İl' biçiminde 5 bölümden oluşmalıdır.";
                return false;
            }

            string mahalle = parcalar[0];
            string caddeSokak = parcalar[1];
            string binaNo = Regex.Replace(parcalar[2], @"^(?:Bina\s*No|No)\s*[:\.]?\s*", "", RegexOptions.IgnoreCase).Trim();
            string daireNo = Regex.Replace(parcalar[3], @"^(?:Daire\s*No|Daire|D)\s*[:\.]?\s*", "", RegexOptions.IgnoreCase).Trim();

            var ilceIl = parcalar[4].Split(new[] { '/', '-' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            string? ilce = ilceIl.Length >= 1 ? ilceIl[0] : (parcalar.Length >= 6 ? parcalar[4] : null);
            string? il = ilceIl.Length >= 2 ? ilceIl[1] : (parcalar.Length >= 6 ? parcalar[5] : null);

            bool siraDogru =
                !string.IsNullOrWhiteSpace(mahalle) &&
                !string.IsNullOrWhiteSpace(caddeSokak) &&
                !string.IsNullOrWhiteSpace(binaNo) &&
                !string.IsNullOrWhiteSpace(daireNo) &&
                !string.IsNullOrWhiteSpace(ilce) &&
                !string.IsNullOrWhiteSpace(il);

            adres = new YapilandirilmisAdres(mahalle, caddeSokak, binaNo, daireNo, ilce, il);

            if (!siraDogru)
            {
                hata = "Açık adres sırası hatalı. Beklenen sıra: 'Mahalle, Cadde/Sokak, Bina No, Daire No, İlçe/İl'.";
                return false;
            }

            return true;
        }

        private static string? DegerBul(string metin, string desen)
        {
            var m = Regex.Match(metin, desen, RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static bool TarihCoz(string? s, out DateTime dt)
        {
            dt = default;
            if (string.IsNullOrWhiteSpace(s)) return false;
            return DateTime.TryParseExact(s.Trim(), new[] { "dd.MM.yyyy", "yyyy-MM-dd" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
        }
    }
}