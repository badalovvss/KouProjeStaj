using System.Data;
using Microsoft.Data.SqlClient;

namespace StajYönetimSistemi.Services
{
    public record BildirimItem(
        long Id,
        int? OgrenciId,
        int? EvrakId,
        string Tur,
        string Baslik,
        string Mesaj,
        bool OkunduMu,
        string OlusturmaTarihi,
        string OgrenciAdSoyad,
        string OgrenciNo);

    public class BildirimServisi
    {
        private readonly StajVeritabaniServisi _db;

        public BildirimServisi(StajVeritabaniServisi db)
        {
            _db = db;
        }

        public async Task<List<BildirimItem>> BildirimleriGetirAsync(int kullaniciId, string rol)
        {
            var liste = new List<BildirimItem>();
            await using var conn = _db.BaglantiAc();
            await conn.OpenAsync();

            await using var cmd = new SqlCommand("staj.BildirimleriGetir", conn)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@KullaniciId", kullaniciId);
            cmd.Parameters.AddWithValue("@Rol", rol);

            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                liste.Add(new BildirimItem(
                    Id: Convert.ToInt64(r.GetValue(0)),
                    OgrenciId: r.IsDBNull(1) ? null : r.GetInt32(1),
                    EvrakId: r.IsDBNull(2) ? null : r.GetInt32(2),
                    Tur: r.IsDBNull(3) ? "" : r.GetString(3),
                    Baslik: r.IsDBNull(4) ? "" : r.GetString(4),
                    Mesaj: r.IsDBNull(5) ? "" : r.GetString(5),
                    OkunduMu: !r.IsDBNull(6) && r.GetBoolean(6),
                    OlusturmaTarihi: r.IsDBNull(7) ? "" : r.GetString(7),
                    OgrenciAdSoyad: r.IsDBNull(8) ? "" : r.GetString(8),
                    OgrenciNo: r.IsDBNull(9) ? "" : r.GetString(9)
                ));
            }
            return liste;
        }

        public async Task OkunduIsaretleAsync(int kullaniciId, string rol, long? bildirimId = null)
        {
            await using var conn = _db.BaglantiAc();
            await conn.OpenAsync();

            await using var cmd = new SqlCommand("staj.BildirimOkunduIsaretle", conn)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@KullaniciId", kullaniciId);
            cmd.Parameters.AddWithValue("@Rol", rol);
            cmd.Parameters.AddWithValue("@BildirimId", (object?)bildirimId ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}