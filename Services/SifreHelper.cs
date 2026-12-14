using System.Security.Cryptography;
using System.Text;

namespace StajYönetimSistemi.Services
{
    public static class SifreHelper
    {
        public static string Hashle(string duzSifre)
        {
            return BCrypt.Net.BCrypt.HashPassword(duzSifre, workFactor: 12);
        }

        public static bool Dogrula(string duzSifre, string? kayitliHash)
        {
            if (string.IsNullOrWhiteSpace(duzSifre) || string.IsNullOrWhiteSpace(kayitliHash))
                return false;

            string temizHash = kayitliHash.Trim();
            if (temizHash.StartsWith("$2a$", StringComparison.Ordinal) ||
                temizHash.StartsWith("$2b$", StringComparison.Ordinal) ||
                temizHash.StartsWith("$2y$", StringComparison.Ordinal))
            {
                try
                {
                    return BCrypt.Net.BCrypt.Verify(duzSifre, temizHash);
                }
                catch
                {
                    return false;
                }
            }

            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(duzSifre));
            string sha256Hex = Convert.ToHexString(bytes);
            return string.Equals(temizHash, sha256Hex, StringComparison.OrdinalIgnoreCase);
        }
    }
}