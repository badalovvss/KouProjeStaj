using Microsoft.AspNetCore.Http;

namespace StajYönetimSistemi.Services
{
    public record DosyaDogrulamaSonucu(bool Gecerli, string? Hata, string Format, string MimeTuru);

    // Soyutlama: controller dosyanın nerede/nasıl saklandığını bilmez.
    public interface IDosyaDepolamaServisi
    {
        DosyaDogrulamaSonucu Dogrula(IFormFile dosya);
        Task<string> KaydetAsync(IFormFile dosya, string format);
        Stream? Ac(string dosyaYolu);
        void Sil(string dosyaYolu);
        string TamYolGetir(string dosyaYolu);
    }
}