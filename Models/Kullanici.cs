using System.ComponentModel.DataAnnotations;

namespace StajYönetimSistemi.Models
{
    public abstract class Kullanici
    {
        private int _id;
        private string _adSoyad = string.Empty;
        private string _eposta = string.Empty;
        private string _sifreHash = string.Empty;
        private int _hataliGirisSayisi;
        private bool _hesapKilitliMi;
        private DateTime? _stajBaslangicTarihi;
        private DateTime? _stajBitisTarihi;
        private string? _stajGunleri;

        [Key]
        public int Id
        {
            get => _id;
            set => _id = value;
        }

        public string AdSoyad
        {
            get => _adSoyad;
            set => _adSoyad = (value ?? string.Empty).Trim();
        }

        public string Eposta
        {
            get => _eposta;
            set => _eposta = (value ?? string.Empty).Trim().ToLowerInvariant();
        }

        public string SifreHash
        {
            get => _sifreHash;
            set => _sifreHash = value ?? string.Empty;
        }

        public int HataliGirisSayisi
        {
            get => _hataliGirisSayisi;
            set => _hataliGirisSayisi = value < 0 ? 0 : value;
        }

        public bool HesapKilitliMi
        {
            get => _hesapKilitliMi;
            set => _hesapKilitliMi = value;
        }

        public DateTime? StajBaslangicTarihi
        {
            get => _stajBaslangicTarihi;
            set => _stajBaslangicTarihi = value;
        }

        public DateTime? StajBitisTarihi
        {
            get => _stajBitisTarihi;
            set => _stajBitisTarihi = value;
        }

        public string? StajGunleri
        {
            get => _stajGunleri;
            set => _stajGunleri = value?.Trim();
        }

        public void HataliGirisKaydet(int maksDeneme = 5)
        {
            _hataliGirisSayisi++;
            if (_hataliGirisSayisi >= maksDeneme)
                _hesapKilitliMi = true;
        }

        public void BasariliGirisSifirla()
        {
            _hataliGirisSayisi = 0;
        }

        public void HesapKilidiniAc()
        {
            _hataliGirisSayisi = 0;
            _hesapKilitliMi = false;
        }
    }
}