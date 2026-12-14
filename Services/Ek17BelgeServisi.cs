using System.IO.Compression;
using System.Security;
using System.Text;
using Microsoft.Data.SqlClient;

namespace StajYönetimSistemi.Services
{
    public class Ek17ResmiFormModel
    {
        public int EvrakId { get; set; }
        public string AdSoyad { get; set; } = string.Empty;
        public string TcKimlik { get; set; } = string.Empty;
        public string Uyruk { get; set; } = string.Empty;
        public string OgrenciNo { get; set; } = string.Empty;
        public string Bolum { get; set; } = string.Empty;
        public string DogumTarihi { get; set; } = string.Empty;
        public string Telefon { get; set; } = string.Empty;
        public string Eposta { get; set; } = string.Empty;
        public string IkametgahAdresi { get; set; } = string.Empty;
        public string SaglikStatusu { get; set; } = string.Empty;
        public short OncekiStajGunu { get; set; }

        public string KurumAdi { get; set; } = string.Empty;
        public string KurumYetkili { get; set; } = string.Empty;
        public string KurumAdres { get; set; } = string.Empty;
        public string KurumTelefon { get; set; } = string.Empty;
        public string KurumEposta { get; set; } = string.Empty;
        public int? MuhendisSayisi { get; set; }

        public string OgretimYiliDonem { get; set; } = string.Empty;
        public string BaslangicTarihi { get; set; } = string.Empty;
        public string BitisTarihi { get; set; } = string.Empty;
        public int ToplamGun { get; set; }
        public string CalismaGunleri { get; set; } = string.Empty;
        public string BelgeTarihi { get; set; } = DateTime.Today.ToString("dd.MM.yyyy");
    }

    public class Ek17BelgeServisi
    {
        private readonly StajVeritabaniServisi _db;

        public Ek17BelgeServisi(StajVeritabaniServisi db)
        {
            _db = db;
        }

        public async Task<Ek17ResmiFormModel?> FormVerisiGetirAsync(int evrakId)
        {
            await using var conn = _db.BaglantiAc();
            await conn.OpenAsync();

            const string sql = """
                SELECT TOP 1
                    e.Id AS EvrakId,
                    k.AdSoyad,
                    ISNULL(k.TcKimlik, ''),
                    ISNULL(p.Uyruk, 'TC'),
                    ISNULL(k.OgrenciNo, ''),
                    ISNULL(k.Bolum, ''),
                    ISNULL(CONVERT(varchar(10), p.Dogum, 104), ''),
                    ISNULL(p.Telefon, ''),
                    ISNULL(k.Eposta, ''),
                    ISNULL(p.Mahalle, ''),
                    ISNULL(p.CaddeSokak, ''),
                    ISNULL(p.BinaNo, ''),
                    ISNULL(p.DaireNo, ''),
                    ISNULL(p.Ilce, ''),
                    ISNULL(p.Il, ''),
                    ISNULL(p.Saglik, ''),
                    ISNULL(p.OncekiGun, 0),
                    b.Yil,
                    ISNULL(b.Donem, ''),
                    CONVERT(varchar(10), b.Baslangic, 104),
                    CONVERT(varchar(10), b.Bitis, 104),
                    b.HaftaMaskesi,
                    r.HesaplananGun,
                    ISNULL(r.Alanlar, '{}')
                FROM staj.Basvurular b
                JOIN dbo.Evraklar e ON e.Id = b.EvrakId
                JOIN dbo.Kullanicilar k ON k.Id = e.OgrenciId
                LEFT JOIN staj.Profiller p ON p.OgrenciId = e.OgrenciId
                OUTER APPLY (
                    SELECT TOP 1 HesaplananGun, Alanlar
                    FROM staj.Raporlar
                    WHERE EvrakId = b.EvrakId
                    ORDER BY RaporId DESC
                ) r
                WHERE b.EvrakId = @EvrakId
                ORDER BY CASE WHEN b.ArsivZamani IS NULL THEN 0 ELSE 1 END, b.EvrakId DESC;
                """;

            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@EvrakId", evrakId);

            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;

            string mahalle = r.GetString(9);
            string sokak = r.GetString(10);
            string bina = r.GetString(11);
            string daire = r.GetString(12);
            string ilce = r.GetString(13);
            string il = r.GetString(14);

            string adres = string.Join(", ", new[]
            {
                string.IsNullOrWhiteSpace(mahalle) ? "" : $"{mahalle} Mah.",
                sokak,
                string.IsNullOrWhiteSpace(bina) ? "" : $"No:{bina}",
                string.IsNullOrWhiteSpace(daire) ? "" : $"D:{daire}",
                $"{ilce}/{il}".Trim('/')
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            short yil = r.GetInt16(17);
            string donem = r.GetString(18);
            byte maske = r.GetByte(21);
            decimal? hesaplananGun = r.IsDBNull(22) ? null : r.GetDecimal(22);
            string alanlarJson = r.GetString(23);

            string kurumAdi = "", kurumYetkili = "", kurumAdres = "", kurumTel = "", kurumEposta = "";
            int? muhSayisi = null;
            int toplamGun = hesaplananGun.HasValue ? (int)Math.Round(hesaplananGun.Value) : 0;

            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(alanlarJson);
                var root = doc.RootElement;
                if (root.TryGetProperty("isveren", out var isv) && isv.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    kurumAdi = isv.TryGetProperty("unvan", out var p1) ? p1.ToString() : "";
                    kurumYetkili = isv.TryGetProperty("yetkili", out var p2) ? p2.ToString() : "";
                    kurumTel = isv.TryGetProperty("telefon", out var p3) ? p3.ToString() : "";
                    kurumEposta = isv.TryGetProperty("eposta", out var p4) ? p4.ToString() : "";
                    if (isv.TryGetProperty("muhendisSayisi", out var p5) && int.TryParse(p5.ToString(), out int ms))
                        muhSayisi = ms;

                    string kMah = isv.TryGetProperty("mahalle", out var m1) ? m1.ToString() : "";
                    string kSok = isv.TryGetProperty("caddeSokak", out var m2) ? m2.ToString() : "";
                    string kBin = isv.TryGetProperty("binaNo", out var m3) ? m3.ToString() : "";
                    string kDai = isv.TryGetProperty("daireNo", out var m4) ? m4.ToString() : "";
                    string kIlc = isv.TryGetProperty("ilce", out var m5) ? m5.ToString() : "";
                    string kIl = isv.TryGetProperty("il", out var m6) ? m6.ToString() : "";

                    kurumAdres = string.Join(", ", new[]
                    {
                        string.IsNullOrWhiteSpace(kMah) ? "" : $"{kMah} Mah.",
                        kSok,
                        string.IsNullOrWhiteSpace(kBin) ? "" : $"No:{kBin}",
                        string.IsNullOrWhiteSpace(kDai) ? "" : $"D:{kDai}",
                        $"{kIlc}/{kIl}".Trim('/')
                    }.Where(x => !string.IsNullOrWhiteSpace(x)));
                }
            }
            catch { }

            return new Ek17ResmiFormModel
            {
                EvrakId = r.GetInt32(0),
                AdSoyad = r.GetString(1),
                TcKimlik = r.GetString(2),
                Uyruk = r.GetString(3),
                OgrenciNo = r.GetString(4),
                Bolum = r.GetString(5),
                DogumTarihi = r.GetString(6),
                Telefon = r.GetString(7),
                Eposta = r.GetString(8),
                IkametgahAdresi = adres,
                SaglikStatusu = r.GetString(15),
                OncekiStajGunu = r.GetInt16(16),
                KurumAdi = kurumAdi,
                KurumYetkili = kurumYetkili,
                KurumAdres = kurumAdres,
                KurumTelefon = kurumTel,
                KurumEposta = kurumEposta,
                MuhendisSayisi = muhSayisi,
                OgretimYiliDonem = $"{yil}-{yil + 1} {donem}".Trim(),
                BaslangicTarihi = r.GetString(19),
                BitisTarihi = r.GetString(20),
                ToplamGun = toplamGun,
                CalismaGunleri = MaskedenGunMetni(maske)
            };
        }

        public byte[] DocxOlustur(Ek17ResmiFormModel m)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                DosyaYaz(zip, "[Content_Types].xml", """
                    <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                    <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                      <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                      <Default Extension="xml" ContentType="application/xml"/>
                      <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                    </Types>
                    """);

                DosyaYaz(zip, "_rels/.rels", """
                    <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                    <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                      <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                    </Relationships>
                    """);

                DosyaYaz(zip, "word/document.xml", DocumentXmlUret(m));
            }

            return ms.ToArray();
        }

        private static string DocumentXmlUret(Ek17ResmiFormModel m)
        {
            var sb = new StringBuilder();
            sb.Append("""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                """);

            sb.Append(ParagrafXml("T.C.", true, 22, "center"));
            sb.Append(ParagrafXml("KOCAELİ ÜNİVERSİTESİ MÜHENDİSLİK FAKÜLTESİ", true, 24, "center"));
            sb.Append(ParagrafXml("EK-17 STAJ KABUL VE SİGORTA BİLDİRİM FORMU", true, 24, "center"));
            sb.Append(ParagrafXml($"Belge No: EK17-{m.EvrakId}   |   Düzenleme Tarihi: {m.BelgeTarihi}", false, 18, "right"));

            sb.Append(TabloBaslat());
            sb.Append(TamSatirBaslikXml("1. ÖĞRENCİNİN KİMLİK VE İLETİŞİM BİLGİLERİ"));
            sb.Append(IkiSutunSatirXml("Adı Soyadı", m.AdSoyad));
            sb.Append(IkiSutunSatirXml("T.C. / Yabancı Kimlik No", $"{m.TcKimlik} ({m.Uyruk})"));
            sb.Append(IkiSutunSatirXml("Öğrenci Numarası", m.OgrenciNo));
            sb.Append(IkiSutunSatirXml("Bölümü", m.Bolum));
            sb.Append(IkiSutunSatirXml("Doğum Tarihi", m.DogumTarihi));
            sb.Append(IkiSutunSatirXml("Telefon / E-posta", $"{m.Telefon}  |  {m.Eposta}"));
            sb.Append(IkiSutunSatirXml("İkametgah Adresi", m.IkametgahAdresi));
            sb.Append(IkiSutunSatirXml("Sağlık Yardımı Statüsü", m.SaglikStatusu));
            sb.Append(IkiSutunSatirXml("Daha Önce Yapılan Staj Günü", $"{m.OncekiStajGunu} gün"));
            sb.Append(TabloBitir());

            sb.Append(ParagrafXml("", false, 12, "left"));

            sb.Append(TabloBaslat());
            sb.Append(TamSatirBaslikXml("2. STAJ YAPILACAK KURUM / İŞLETME VE DÖNEM BİLGİLERİ"));
            sb.Append(IkiSutunSatirXml("Kurum / İşletme Adı", m.KurumAdi));
            sb.Append(IkiSutunSatirXml("Kurum Yetkilisi", m.KurumYetkili));
            sb.Append(IkiSutunSatirXml("Kurum Adresi", m.KurumAdres));
            sb.Append(IkiSutunSatirXml("Kurum Telefon / E-posta", $"{m.KurumTelefon}  |  {m.KurumEposta}"));
            sb.Append(IkiSutunSatirXml("Kurumdaki Mühendis Sayısı", m.MuhendisSayisi?.ToString() ?? "Belirtilmedi"));
            sb.Append(IkiSutunSatirXml("Öğretim Yılı ve Dönemi", m.OgretimYiliDonem));
            sb.Append(IkiSutunSatirXml("Staj Başlangıç - Bitiş Tarihi", $"{m.BaslangicTarihi}  -  {m.BitisTarihi}"));
            sb.Append(IkiSutunSatirXml("Haftalık Çalışma Günleri", m.CalismaGunleri));
            sb.Append(IkiSutunSatirXml("Toplam Fiili Staj Günü", $"{m.ToplamGun} iş günü"));
            sb.Append(TabloBitir());

            sb.Append(ParagrafXml("", false, 14, "left"));
            sb.Append(ParagrafXml(
                "Yukarıda kimlik ve staj bilgileri yer alan öğrencinin 5510 sayılı Sosyal Sigortalar ve Genel Sağlık Sigortası Kanunu kapsamında iş kazası ve meslek hastalığı sigorta primlerinin üniversitemiz tarafından ödenmesi uygundur.",
                false, 19, "both"));
            sb.Append(ParagrafXml("", false, 16, "left"));

            sb.Append(TabloBaslat());
            sb.Append(ImzaSatiriXml("BÖLÜM STAJ KOMİSYONU ONAYI\n\nAdı Soyadı / Unvanı:\nTarih: .... / .... / 202..\nİmza / Mühür:",
                                    "DEKANLIK / TAHAKKUK BİRİMİ ONAYI\n\nAdı Soyadı / Unvanı:\nTarih: .... / .... / 202..\nİmza / Mühür:"));
            sb.Append(TabloBitir());

            sb.Append("""
                    <w:sectPr>
                      <w:pgSz w:w="11906" w:h="16838"/>
                      <w:pgMar w:top="850" w:right="850" w:bottom="850" w:left="850"/>
                    </w:sectPr>
                  </w:body>
                </w:document>
                """);

            return sb.ToString();
        }

        private static string TabloBaslat() => """
            <w:tbl>
              <w:tblPr>
                <w:tblW w:w="10200" w:type="dxa"/>
                <w:tblBorders>
                  <w:top w:val="single" w:sz="6" w:space="0" w:color="334155"/>
                  <w:left w:val="single" w:sz="6" w:space="0" w:color="334155"/>
                  <w:bottom w:val="single" w:sz="6" w:space="0" w:color="334155"/>
                  <w:right w:val="single" w:sz="6" w:space="0" w:color="334155"/>
                  <w:insideH w:val="single" w:sz="4" w:space="0" w:color="94A3B8"/>
                  <w:insideV w:val="single" w:sz="4" w:space="0" w:color="94A3B8"/>
                </w:tblBorders>
              </w:tblPr>
            """;

        private static string TabloBitir() => "</w:tbl>";

        private static string TamSatirBaslikXml(string baslik)
        {
            string esc = SecurityElement.Escape(baslik) ?? "";
            return $"""
                <w:tr>
                  <w:tc>
                    <w:tcPr>
                      <w:tcW w:w="10200" w:type="dxa"/>
                      <w:gridSpan w:val="2"/>
                      <w:shd w:val="clear" w:color="auto" w:fill="E2E8F0"/>
                    </w:tcPr>
                    {ParagrafXml(esc, true, 20, "left")}
                  </w:tc>
                </w:tr>
                """;
        }

        private static string IkiSutunSatirXml(string etiket, string deger)
        {
            string e = SecurityElement.Escape(etiket) ?? "";
            string d = SecurityElement.Escape(string.IsNullOrWhiteSpace(deger) ? "—" : deger) ?? "—";
            return $"""
                <w:tr>
                  <w:tc>
                    <w:tcPr>
                      <w:tcW w:w="3400" w:type="dxa"/>
                      <w:shd w:val="clear" w:color="auto" w:fill="F8FAFC"/>
                    </w:tcPr>
                    {ParagrafXml(e, true, 19, "left")}
                  </w:tc>
                  <w:tc>
                    <w:tcPr>
                      <w:tcW w:w="6800" w:type="dxa"/>
                    </w:tcPr>
                    {ParagrafXml(d, false, 19, "left")}
                  </w:tc>
                </w:tr>
                """;
        }

        private static string ImzaSatiriXml(string sol, string sag)
        {
            return $"""
                <w:tr>
                  <w:tc>
                    <w:tcPr><w:tcW w:w="5100" w:type="dxa"/></w:tcPr>
                    {CokSatirliParagrafXml(sol, 18)}
                  </w:tc>
                  <w:tc>
                    <w:tcPr><w:tcW w:w="5100" w:type="dxa"/></w:tcPr>
                    {CokSatirliParagrafXml(sag, 18)}
                  </w:tc>
                </w:tr>
                """;
        }

        private static string CokSatirliParagrafXml(string metin, int halfPoints)
        {
            var satirlar = metin.Split('\n');
            var sb = new StringBuilder();
            for (int i = 0; i < satirlar.Length; i++)
                sb.Append(ParagrafXml(SecurityElement.Escape(satirlar[i]) ?? "", i == 0, halfPoints, "left"));
            return sb.ToString();
        }

        private static string ParagrafXml(string metin, bool kalin, int halfPoints, string hizalama)
        {
            string boldTag = kalin ? "<w:b/>" : "";
            return $"""
                <w:p>
                  <w:pPr>
                    <w:jc w:val="{hizalama}"/>
                    <w:spacing w:before="40" w:after="40"/>
                  </w:pPr>
                  <w:r>
                    <w:rPr>
                      <w:rFonts w:ascii="Calibri" w:hAnsi="Calibri"/>
                      {boldTag}
                      <w:sz w:val="{halfPoints}"/>
                    </w:rPr>
                    <w:t xml:space="preserve">{metin}</w:t>
                  </w:r>
                </w:p>
                """;
        }

        private static void DosyaYaz(ZipArchive zip, string yol, string icerik)
        {
            var entry = zip.CreateEntry(yol);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(icerik.Trim());
        }

        private static string MaskedenGunMetni(byte maske)
        {
            var gunler = new List<string>();
            if ((maske & 1) != 0) gunler.Add("Pazartesi");
            if ((maske & 2) != 0) gunler.Add("Salı");
            if ((maske & 4) != 0) gunler.Add("Çarşamba");
            if ((maske & 8) != 0) gunler.Add("Perşembe");
            if ((maske & 16) != 0) gunler.Add("Cuma");
            if ((maske & 32) != 0) gunler.Add("Cumartesi");
            if ((maske & 64) != 0) gunler.Add("Pazar");
            return gunler.Count > 0 ? string.Join(", ", gunler) : "Hafta içi (5 gün)";
        }
    }
}