using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace StajYönetimSistemi.Services
{
    public record OcrKarsilastirmaSatiri(
        string AlanAdi,
        string SistemDegeri,
        string OcrDegeri,
        bool EslesiyorMu,
        string DurumNotu);

    public record GecmisKaydiItem(
        string Olay,
        string? Neden,
        string Tarih);

    public class OcrIncelemeRaporuModel
    {
        public int EvrakId { get; set; }
        public int OgrenciId { get; set; }
        public string OgrenciAdSoyad { get; set; } = string.Empty;
        public string OgrenciNo { get; set; } = string.Empty;
        public string Bolum { get; set; } = string.Empty;
        public string DosyaYolu { get; set; } = string.Empty;
        public string GoogleFormUrl { get; set; } = string.Empty;
        public string EvrakStatu { get; set; } = string.Empty;
        public string BasvuruDurum { get; set; } = string.Empty;
        public string OgrenciTeyitDurumu { get; set; } = "GEREKMIYOR";
        public string RaporDurumu { get; set; } = "Oluşturulmadı";
        public string RaporOzeti { get; set; } = string.Empty;
        public string HamOcrMetni { get; set; } = string.Empty;
        public List<OcrEkBulgu> EkBulgular { get; set; } = new();
        public List<OcrKarsilastirmaSatiri> Satirlar { get; set; } = new();
        public List<GecmisKaydiItem> Gecmis { get; set; } = new();
    }

    public class OcrRaporServisi
    {
        private readonly StajVeritabaniServisi _db;

        public OcrRaporServisi(StajVeritabaniServisi db)
        {
            _db = db;
        }

        public async Task<OcrIncelemeRaporuModel?> RaporGetirAsync(int evrakId)
        {
            await using var conn = _db.BaglantiAc();
            await conn.OpenAsync();

            await using var cmd = new SqlCommand("staj.RaporVeEslesmeGetir", conn)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@EvrakId", evrakId);

            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;

            var model = new OcrIncelemeRaporuModel
            {
                EvrakId = r.GetInt32(r.GetOrdinal("EvrakId")),
                OgrenciId = r.GetInt32(r.GetOrdinal("OgrenciId")),
                DosyaYolu = SutunOku(r, "DosyaYolu"),
                GoogleFormUrl = SutunOku(r, "GoogleFormUrl"),
                EvrakStatu = SutunOku(r, "EvrakStatu"),
                OgrenciAdSoyad = SutunOku(r, "AdSoyad"),
                OgrenciNo = SutunOku(r, "OgrenciNo"),
                Bolum = SutunOku(r, "Bolum"),
                BasvuruDurum = SutunOku(r, "EvrakStatu")
            };

            string profEposta = SutunOku(r, "Eposta");
            string profKimlik = SutunOku(r, "TcKimlik");
            string profUyruk = SutunOku(r, "Uyruk");
            string profDogum = SutunOku(r, "DogumTarihi");
            string profTelefon = SutunOku(r, "Telefon");
            string profSaglik = SutunOku(r, "Saglik");
            string profAdres = string.Join(", ", new[]
            {
                SutunOku(r, "Mahalle"),
                SutunOku(r, "CaddeSokak"),
                SutunOku(r, "BinaNo"),
                SutunOku(r, "DaireNo"),
                $"{SutunOku(r, "Ilce")}/{SutunOku(r, "Il")}".Trim('/')
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            // 2. Sonuç Kümesi: staj.Basvurular
            string basvBaslangic = "", basvBitis = "", basvYilDonem = "", basvTeslim = "";
            if (await r.NextResultAsync() && await r.ReadAsync())
            {
                basvTeslim = SutunOku(r, "TeslimTarihi");
                basvBaslangic = SutunOku(r, "BaslangicTarihi");
                basvBitis = SutunOku(r, "BitisTarihi");
                string yilStr = SutunOku(r, "Yil");
                string donemStr = SutunOku(r, "Donem");
                if (short.TryParse(yilStr, out short y1))
                    basvYilDonem = $"{y1}-{y1 + 1} {donemStr}".Trim();

                model.BasvuruDurum = SutunOku(r, "Durum", model.EvrakStatu);
                model.OgrenciTeyitDurumu = SutunOku(r, "OgrenciTeyitDurumu", "GEREKMIYOR");
            }

            // 3. Sonuç Kümesi: staj.Raporlar
            string alanlarJson = "{}";
            string ekBulgularJson = "[]";
            string hesaplananGun = "";
            if (await r.NextResultAsync() && await r.ReadAsync())
            {
                model.RaporDurumu = "Oluşturuldu";
                model.HamOcrMetni = SutunOku(r, "Ham");
                alanlarJson = SutunOku(r, "Alanlar", "{}");
                ekBulgularJson = SutunOku(r, "EkBulgular", "[]");
                hesaplananGun = SutunOku(r, "HesaplananGun");
                string onerilenTeslim = SutunOku(r, "OnerilenTeslim");
                if (!string.IsNullOrWhiteSpace(hesaplananGun) || !string.IsNullOrWhiteSpace(onerilenTeslim))
                    model.RaporOzeti = $"Takvim Hesabı: {hesaplananGun} gün | Önerilen En Geç Teslim: {onerilenTeslim}";
            }

            // 4. Sonuç Kümesi: staj.Bulgular
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    model.EkBulgular.Add(new OcrEkBulgu(
                        SutunOku(r, "Seviye", "UYARI"),
                        SutunOku(r, "Alan", "-"),
                        SutunOku(r, "Aciklama")));
                }
            }

            // 5. Sonuç Kümesi: staj.EslesmeDetaylari (yedek olarak okunur)
            var dbEslesmeler = new List<OcrKarsilastirmaSatiri>();
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    string alan = SutunOku(r, "Alan");
                    string sysVal = SutunOku(r, "SistemDegeri", "—");
                    string docVal = SutunOku(r, "BelgeDegeri", "—");
                    bool ok = !r.IsDBNull(r.GetOrdinal("EslesiyorMu")) && r.GetBoolean(r.GetOrdinal("EslesiyorMu"));
                    dbEslesmeler.Add(new OcrKarsilastirmaSatiri(alan, sysVal, docVal, ok, ok ? "Eşleşiyor" : "Farklılık tespit edildi"));
                }
            }

            // 6. Sonuç Kümesi: staj.Gecmis
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    string olay = SutunOku(r, "Olay");
                    string neden = SutunOku(r, "Neden");
                    string tarih = "";
                    for (int i = 0; i < r.FieldCount; i++)
                    {
                        if (!r.IsDBNull(i) && r.GetValue(i) is DateTime dt)
                        {
                            tarih = dt.ToString("dd.MM.yyyy HH:mm");
                            break;
                        }
                    }
                    if (!string.IsNullOrWhiteSpace(olay))
                        model.Gecmis.Add(new GecmisKaydiItem(olay, string.IsNullOrWhiteSpace(neden) ? null : neden, tarih));
                }
            }

            if (model.EkBulgular.Count == 0)
            {
                try
                {
                    using var bDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(ekBulgularJson) ? "[]" : ekBulgularJson);
                    if (bDoc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in bDoc.RootElement.EnumerateArray())
                        {
                            string sev = item.TryGetProperty("seviye", out var p1) ? p1.GetString() ?? "UYARI" : "UYARI";
                            string aln = item.TryGetProperty("alan", out var p2) ? p2.GetString() ?? "-" : "-";
                            string ack = item.TryGetProperty("aciklama", out var p3) ? p3.GetString() ?? "" : "";
                            model.EkBulgular.Add(new OcrEkBulgu(sev, aln, ack));
                        }
                    }
                }
                catch { }
            }

            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(alanlarJson) ? "{}" : alanlarJson);
                var root = doc.RootElement;

                if (root.ValueKind == JsonValueKind.Object && root.EnumerateObject().Any())
                {
                    string ocrOgrAdres = string.Join(", ", new[]
                    {
                        JsonYolOku(root, "ogrenci", "mahalle"),
                        JsonYolOku(root, "ogrenci", "caddeSokak"),
                        JsonYolOku(root, "ogrenci", "binaNo"),
                        JsonYolOku(root, "ogrenci", "daireNo"),
                        $"{JsonYolOku(root, "ogrenci", "ilce")}/{JsonYolOku(root, "ogrenci", "il")}".Trim('/')
                    }.Where(x => !string.IsNullOrWhiteSpace(x)));

                    string ocrKurumAdres = string.Join(", ", new[]
                    {
                        JsonYolOku(root, "isveren", "mahalle"),
                        JsonYolOku(root, "isveren", "caddeSokak"),
                        JsonYolOku(root, "isveren", "binaNo"),
                        JsonYolOku(root, "isveren", "daireNo"),
                        $"{JsonYolOku(root, "isveren", "ilce")}/{JsonYolOku(root, "isveren", "il")}".Trim('/')
                    }.Where(x => !string.IsNullOrWhiteSpace(x)));

                    string ocrYilDonem = $"{JsonYolOku(root, "staj", "ogretimYili")} {JsonYolOku(root, "staj", "donem")}".Trim();

                    SatirEkle(model.Satirlar, "Öğrenci Adı Soyadı", model.OgrenciAdSoyad, JsonYolOku(root, "ogrenci", "adSoyad"));
                    SatirEkle(model.Satirlar, "T.C. / Yabancı Kimlik No", profKimlik, JsonYolOku(root, "ogrenci", "kimlik"));
                    SatirEkle(model.Satirlar, "Uyruk", profUyruk, JsonYolOku(root, "ogrenci", "uyruk"));
                    SatirEkle(model.Satirlar, "Öğrenci Numarası", model.OgrenciNo, JsonYolOku(root, "ogrenci", "ogrenciNo"));
                    SatirEkle(model.Satirlar, "Doğum Tarihi", profDogum, JsonYolOku(root, "ogrenci", "dogum"));
                    SatirEkle(model.Satirlar, "Bölüm", model.Bolum, JsonYolOku(root, "ogrenci", "bolum"));
                    SatirEkle(model.Satirlar, "Öğrenci E-posta", profEposta, JsonYolOku(root, "ogrenci", "eposta"));
                    SatirEkle(model.Satirlar, "Öğrenci Telefon", profTelefon, JsonYolOku(root, "ogrenci", "telefon"));
                    SatirEkle(model.Satirlar, "İkametgah Adresi", profAdres, ocrOgrAdres);
                    SatirEkle(model.Satirlar, "Sağlık Yardımı Statüsü", profSaglik, JsonYolOku(root, "ogrenci", "saglik"));
                    SatirEkle(model.Satirlar, "Öğretim Yılı ve Dönemi", basvYilDonem, ocrYilDonem);
                    SatirEkle(model.Satirlar, "Form Teslim Tarihi", basvTeslim, JsonYolOku(root, "staj", "teslim"));
                    SatirEkle(model.Satirlar, "Staj Başlangıç Tarihi", basvBaslangic, JsonYolOku(root, "staj", "baslangic"));
                    SatirEkle(model.Satirlar, "Staj Bitiş Tarihi", basvBitis, JsonYolOku(root, "staj", "bitis"));
                    SatirEkle(model.Satirlar, "Toplam Staj Günü", hesaplananGun, JsonYolOku(root, "staj", "gun"));
                    SatirEkle(model.Satirlar, "Kurum / İşletme Adı", "Belgeden Okunan", JsonYolOku(root, "isveren", "unvan"), bilgiSatiri: true);
                    SatirEkle(model.Satirlar, "Kurum Yetkilisi", "Belgeden Okunan", JsonYolOku(root, "isveren", "yetkili"), bilgiSatiri: true);
                    SatirEkle(model.Satirlar, "Kurum Adresi", "Belgeden Okunan", ocrKurumAdres, bilgiSatiri: true);
                    SatirEkle(model.Satirlar, "Kurum Telefon", "Belgeden Okunan", JsonYolOku(root, "isveren", "telefon"), bilgiSatiri: true);
                    SatirEkle(model.Satirlar, "Kurum E-posta", "Belgeden Okunan", JsonYolOku(root, "isveren", "eposta"), bilgiSatiri: true);
                    SatirEkle(model.Satirlar, "Mühendis Sayısı", "En az 1 mühendis", JsonYolOku(root, "isveren", "muhendisSayisi"), bilgiSatiri: true);

                    bool ogrOnay = JsonBoolOku(root, "onay", "ogrenciOnayDolu");
                    bool danOnay = JsonBoolOku(root, "onay", "danismanOnayDolu");
                    bool isvImza = JsonBoolOku(root, "onay", "isverenImza");
                    bool isvKase = JsonBoolOku(root, "onay", "isverenKase");
                    bool imzaOk = !ogrOnay && !danOnay && isvImza && isvKase;

                    model.Satirlar.Add(new OcrKarsilastirmaSatiri(
                        "İmza ve Kaşe Kuralı (§6.4)",
                        "Öğrenci & Danışman Boş; İşveren İmzalı + Kaşeli",
                        $"Öğrenci: {(ogrOnay ? "Dolu (Hatalı)" : "Boş")}, Danışman: {(danOnay ? "Dolu (Hatalı)" : "Boş")}, İşveren İmza: {(isvImza ? "Var" : "Yok")}, Kaşe: {(isvKase ? "Var" : "Yok")}",
                        imzaOk,
                        imzaOk ? "Kurala Uygun" : "İmza/Kaşe Eksik veya Hatalı"));
                }
            }
            catch { }

            if (model.Satirlar.Count == 0 && dbEslesmeler.Count > 0)
                model.Satirlar.AddRange(dbEslesmeler);

            return model;
        }

        public async Task OgrenciTeyitKaydetAsync(int ogrenciId, int evrakId, bool onaylandiMi, string? aciklama = null)
        {
            await using var conn = _db.BaglantiAc();
            await conn.OpenAsync();
            await using var cmd = new SqlCommand("staj.OgrenciTeyitKaydet", conn)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@OgrenciId", ogrenciId);
            cmd.Parameters.AddWithValue("@EvrakId", evrakId);
            cmd.Parameters.AddWithValue("@OnaylandiMi", onaylandiMi);
            cmd.Parameters.AddWithValue("@Aciklama", (object?)aciklama ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }

        private static string SutunOku(SqlDataReader r, string ad, string varsayilan = "")
        {
            for (int i = 0; i < r.FieldCount; i++)
                if (string.Equals(r.GetName(i), ad, StringComparison.OrdinalIgnoreCase))
                    return r.IsDBNull(i) ? varsayilan : (r.GetValue(i)?.ToString() ?? varsayilan);
            return varsayilan;
        }

        private static string JsonYolOku(JsonElement root, string bolum, string alan)
        {
            if (root.TryGetProperty(bolum, out var b) && b.ValueKind == JsonValueKind.Object
                && b.TryGetProperty(alan, out var v) && v.ValueKind != JsonValueKind.Null)
                return v.ToString();
            return string.Empty;
        }

        private static bool JsonBoolOku(JsonElement root, string bolum, string alan)
        {
            if (root.TryGetProperty(bolum, out var b) && b.ValueKind == JsonValueKind.Object
                && b.TryGetProperty(alan, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return v.GetBoolean();
            return false;
        }

        private static void SatirEkle(List<OcrKarsilastirmaSatiri> liste, string alanAdi, string sistemDegeri, string ocrDegeri, bool bilgiSatiri = false)
        {
            string s1 = string.IsNullOrWhiteSpace(sistemDegeri) ? "—" : sistemDegeri.Trim();
            string s2 = string.IsNullOrWhiteSpace(ocrDegeri) ? "—" : ocrDegeri.Trim();

            if (bilgiSatiri)
            {
                bool dolu = s2 != "—";
                liste.Add(new OcrKarsilastirmaSatiri(alanAdi, s1, s2, dolu, dolu ? "Belgeden okundu" : "Belgede boş/eksik"));
                return;
            }

            bool eslesiyor = s1 != "—" && s2 != "—"
                && string.Equals(Regex.Replace(s1, @"\s+", " "), Regex.Replace(s2, @"\s+", " "), StringComparison.OrdinalIgnoreCase);

            string not = s2 == "—" ? "Belgeden okunamadı" : s1 == "—" ? "Sistemde kayıtlı değil" : eslesiyor ? "Eşleşiyor" : "Farklılık tespit edildi";
            liste.Add(new OcrKarsilastirmaSatiri(alanAdi, s1, s2, eslesiyor, not));
        }
    }
}