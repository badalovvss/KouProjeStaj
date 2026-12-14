using System.ComponentModel.DataAnnotations.Schema;

namespace StajYönetimSistemi.Models
{
    public class Ogrenci : Kullanici
    {
        private string? _uyruk = "T.C.";
        private string? _saglikYardimiStatusu;
        private DateTime? _dogumTarihi;
        private string? _telefonNo;
        private string _tcKimlik = string.Empty;
        private string _ogrenciNo = string.Empty;
        private string _bolum = string.Empty;

        [NotMapped]
        public string? Uyruk
        {
            get => _uyruk;
            set => _uyruk = string.IsNullOrWhiteSpace(value) ? "T.C." : value.Trim();
        }

        [NotMapped]
        public string? SaglikYardimiStatusu
        {
            get => _saglikYardimiStatusu;
            set => _saglikYardimiStatusu = value?.Trim();
        }

        [NotMapped]
        public DateTime? DogumTarihi
        {
            get => _dogumTarihi;
            set => _dogumTarihi = value;
        }

        [NotMapped]
        public string? TelefonNo
        {
            get => _telefonNo;
            set => _telefonNo = value?.Trim();
        }

        public string TcKimlik
        {
            get => _tcKimlik;
            set => _tcKimlik = (value ?? string.Empty).Trim();
        }

        public string OgrenciNo
        {
            get => _ogrenciNo;
            set => _ogrenciNo = (value ?? string.Empty).Trim();
        }

        public string Bolum
        {
            get => _bolum;
            set => _bolum = (value ?? string.Empty).Trim();
        }
    }
}