using System.Globalization;

namespace StajYönetimSistemi.Services
{
    public record Ek16DogrulamaSonucu(
        bool GecerliEk16Mi,
        string? RedNedeni,
        List<(string Seviye, string Alan, string Aciklama)> EkBulgular);

    public static class Ek16BelgeDogrulamaServisi
    {
        private static readonly string[] Ek16AnahtarKelimeler =
        [
            "EK-16", "EK 16", "EK16",
            "STAJ BAŞVURU", "STAJ BASVURU",
            "ZORUNLU STAJ", "STAJ KABUL",
            "KOCAELİ ÜNİVERSİTESİ", "KOCAELI UNIVERSITESI",
            "ÖĞRENCİ İŞLERİ", "OGRENCI ISLERI",
            "İŞVEREN", "ISVEREN", "STAJ YAPILACAK KURUM"
        ];

        public static Ek16DogrulamaSonucu BelgeyiDogrula(
            Ek16OkunanVeri ocr,
            string uzanti,
            int? formMuhendisSayisi)
        {
            var bulgular = new List<(string Seviye, string Alan, string Aciklama)>();
            string ham = (ocr.HamMetin ?? string.Empty).Trim();
            bool metinVar = !string.IsNullOrWhiteSpace(ham) &&
                            !ham.Contains("Okunabilir metin bulunamadı", StringComparison.OrdinalIgnoreCase) &&
                            ham.Length >= 25;

            // §4.4 Gerçek EK-16 belge türü kontrolü
            if (metinVar)
            {
                string buyukMetin = ham.ToUpper(new CultureInfo("tr-TR"));
                int eslesenKelime = Ek16AnahtarKelimeler.Count(k => buyukMetin.Contains(k, StringComparison.Ordinal));
                if (eslesenKelime == 0)
                {
                    return new Ek16DogrulamaSonucu(
                        GecerliEk16Mi: false,
                        RedNedeni: "Yüklenen dosya EK-16 Staj Başvuru Formu içeriğiyle uyuşmuyor. Lütfen yalnızca resmi EK-16 belgesini yükleyiniz.",
                        EkBulgular: bulgular);
                }
            }
            else if (uzanti == ".pdf")
            {
                bulgular.Add((
                    "UYARI",
                    "Taranmış PDF / OCR",
                    "PDF dosyasında seçilebilir metin katmanı bulunamadı (taranmış görüntü PDF). Alanlar manuel/yönetici kontrolü gerektirebilir."));
            }

            // §4.5 İmza ve kaşe kuralları (Öğrenci & Danışman boş, İşveren imza & kaşe dolu)
            if (ocr.OgrenciOnayiDoluMu)
            {
                bulgular.Add((
                    "HATA",
                    "Öğrenci Onay / İmza Alanı",
                    "Teslim öncesi EK-16 belgesinde öğrenci onay/imza alanı boş bırakılmalıdır."));
            }

            if (ocr.DanismanOnayiDoluMu)
            {
                bulgular.Add((
                    "HATA",
                    "Danışman / Bölüm Onay Alanı",
                    "Teslim öncesi EK-16 belgesinde danışman/bölüm onay alanı boş bırakılmalıdır."));
            }

            if (!ocr.IsverenImzaDoluMu)
            {
                bulgular.Add((
                    "HATA",
                    "İşveren Yetkili İmzası",
                    "İşveren / kurum yetkilisi imzası belgede tespit edilemedi."));
            }

            if (!ocr.IsverenKaseDoluMu)
            {
                bulgular.Add((
                    "HATA",
                    "İşveren Kaşesi",
                    "İşveren / kurum kaşesi belgede tespit edilemedi."));
            }

            // §6.5 Mühendis sayısı ve 5'ten az mühendis bölüm uyarısı
            int? etkinMuhendis = ocr.MuhendisSayisi ?? formMuhendisSayisi;
            if (!etkinMuhendis.HasValue || etkinMuhendis.Value < 1)
            {
                bulgular.Add((
                    "HATA",
                    "Mühendis Sayısı (§6.5)",
                    "Staj yapılacak işletmede en az 1 mühendis bulunmalıdır."));
            }
            else if (etkinMuhendis.Value < 5)
            {
                string mezunBilgi = string.IsNullOrWhiteSpace(ocr.MuhendisMezunBolum)
                    ? "Belgede mezun olunan bölüm bilgisi belirtilmemiş; yönetici tarafından kontrol edilmelidir."
                    : $"Belgede okunan mezun bölüm: {ocr.MuhendisMezunBolum}.";
                bulgular.Add((
                    "UYARI",
                    "Mühendis Sayısı < 5 (§6.5)",
                    $"İşletmede 5'ten az ({etkinMuhendis.Value}) mühendis bulunduğu için mühendislerin mezun olduğu bölümün öğrenci bölümüyle uyumluluğu kontrol edilmelidir. {mezunBilgi}"));
            }

            return new Ek16DogrulamaSonucu(true, null, bulgular);
        }
    }
}