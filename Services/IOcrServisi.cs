namespace StajYönetimSistemi.Services
{
    public record YapilandirilmisAdres(
        string? Mahalle,
        string? CaddeSokak,
        string? BinaNo,
        string? DaireNo,
        string? Ilce,
        string? Il);

    public record OcrEkBulgu(string Seviye, string Alan, string Aciklama);

    public class Ek16OkunanVeri
    {
        public string HamMetin { get; set; } = string.Empty;

        // Öğrenci Bilgileri (PDF §4.3)
        public string? AdSoyad { get; set; }
        public string? TcKimlik { get; set; }
        public string? Uyruk { get; set; }
        public string? OgrenciNo { get; set; }
        public string? DogumTarihi { get; set; }
        public string? IkametgahAdresi { get; set; }
        public YapilandirilmisAdres? OgrenciAdresParcalari { get; set; }
        public string? Bolum { get; set; }
        public string? OgretimYariyili { get; set; }
        public string? OgretimYili { get; set; }
        public string? Eposta { get; set; }
        public string? TelefonNo { get; set; }
        public string? SaglikYardimiStatusu { get; set; }

        // Staj ve Kurum Bilgileri (PDF §6.1 - §6.3)
        public string? KurumAdi { get; set; }
        public string? KurumYetkili { get; set; }
        public string? KurumAdresi { get; set; }
        public YapilandirilmisAdres? KurumAdresParcalari { get; set; }
        public string? KurumTelefon { get; set; }
        public string? KurumEposta { get; set; }
        public DateTime? BelgedekiTeslimTarihi { get; set; }
        public DateTime? BelgedekiBaslangicTarihi { get; set; }
        public DateTime? BelgedekiBitisTarihi { get; set; }
        public int? BelgedekiStajGunu { get; set; }
        public int? MuhendisSayisi { get; set; }
        public string? MuhendisMezunBolum { get; set; }

        // Onay / Kaşe / İmza Durumları (PDF §6.4)
        public bool OgrenciOnayiDoluMu { get; set; }
        public bool DanismanOnayiDoluMu { get; set; }
        public bool IsverenImzaDoluMu { get; set; }
        public bool IsverenKaseDoluMu { get; set; }

        public List<OcrEkBulgu> EkBulgular { get; set; } = new();
    }

    public interface IOcrServisi
    {
        Task<Ek16OkunanVeri> BelgeOkuAsync(string tamDosyaYolu, string format);
    }
}