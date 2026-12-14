using System.ComponentModel.DataAnnotations.Schema;

namespace StajYönetimSistemi.Models
{
    public class Evrak
    {
        private int _id;
        private int _ogrenciId;
        private string _dosyaYolu = string.Empty;
        private string _googleFormUrl = string.Empty;
        private string _statu = "Yüklendi";
        private Ogrenci? _ogrenci;
        private string? _saglikYardimKodu;
        private DateTime? _stajBaslangicTarihi;
        private DateTime? _stajBitisTarihi;
        private int? _netStajGunu;
        private int _hesaplananStajGunu;
        private string? _yurtdisiStajiMi = "Hayır";
        private string? _ogretimYariyili;
        private string? _kurumAdi;
        private string? _kurumAdresi;

        public int Id { get => _id; set => _id = value; }
        public int OgrenciId { get => _ogrenciId; set => _ogrenciId = value; }
        public string DosyaYolu { get => _dosyaYolu; set => _dosyaYolu = (value ?? string.Empty).Trim(); }
        public string GoogleFormUrl { get => _googleFormUrl; set => _googleFormUrl = (value ?? string.Empty).Trim(); }

        public string Statu
        {
            get => _statu;
            set
            {
                if (_statu == "Tamamlandı" && !string.Equals(value, "Tamamlandı", StringComparison.Ordinal))
                    return;
                _statu = string.IsNullOrWhiteSpace(value) ? "Yüklendi" : value.Trim();
            }
        }

        public void IstisnaIleStatuGuncelle(string yeniStatu)
        {
            if (!string.IsNullOrWhiteSpace(yeniStatu))
                _statu = yeniStatu.Trim();
        }

        [NotMapped] public Ogrenci? Ogrenci { get => _ogrenci; set => _ogrenci = value; }
        [NotMapped] public string? SaglikYardimKodu { get => _saglikYardimKodu; set => _saglikYardimKodu = value?.Trim(); }
        [NotMapped] public DateTime? StajBaslangicTarihi { get => _stajBaslangicTarihi; set => _stajBaslangicTarihi = value; }
        [NotMapped] public DateTime? StajBitisTarihi { get => _stajBitisTarihi; set => _stajBitisTarihi = value; }
        [NotMapped] public int? NetStajGunu { get => _netStajGunu; set => _netStajGunu = value; }
        [NotMapped] public int HesaplananStajGunu { get => _hesaplananStajGunu; set => _hesaplananStajGunu = value < 0 ? 0 : value; }
        [NotMapped] public string? YurtdisiStajiMi { get => _yurtdisiStajiMi; set => _yurtdisiStajiMi = string.IsNullOrWhiteSpace(value) ? "Hayır" : value.Trim(); }
        [NotMapped] public string? OgretimYariyili { get => _ogretimYariyili; set => _ogretimYariyili = value?.Trim(); }
        [NotMapped] public string? KurumAdi { get => _kurumAdi; set => _kurumAdi = value?.Trim(); }
        [NotMapped] public string? KurumAdresi { get => _kurumAdresi; set => _kurumAdresi = value?.Trim(); }
    }
}