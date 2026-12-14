using System.IO.Compression;
using System.Security;
using System.Text;
using StajYönetimSistemi.Models;

namespace StajYönetimSistemi.Services
{
    public class Ek17UretimServisi
    {
        // Resmi MF-OGR-EK-17 Excel (.xlsx) şablonunu birebir sütun düzeniyle üretir
        public byte[] Ek17ExcelOlustur(IReadOnlyList<Evrak> tamamlananEvraklar, string donemBasligi = "2025-2026")
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                DosyaEkle(zip, "[Content_Types].xml", ContentTypesXml());
                DosyaEkle(zip, "_rels/.rels", RootRelsXml());
                DosyaEkle(zip, "xl/workbook.xml", WorkbookXml());
                DosyaEkle(zip, "xl/_rels/workbook.xml.rels", WorkbookRelsXml());
                DosyaEkle(zip, "xl/styles.xml", StylesXml());
                DosyaEkle(zip, "xl/worksheets/sheet1.xml", SheetXml(tamamlananEvraklar, donemBasligi));
            }
            return ms.ToArray();
        }

        private static string SheetXml(IReadOnlyList<Evrak> evraklar, string donem)
        {
            var sb = new StringBuilder();
            sb.AppendLine(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>");
            sb.AppendLine(@"<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">");
            sb.AppendLine(@"<cols>");
            sb.AppendLine(@"<col min=""1"" max=""1"" width=""8"" customWidth=""1""/>");
            sb.AppendLine(@"<col min=""2"" max=""3"" width=""16"" customWidth=""1""/>");
            sb.AppendLine(@"<col min=""4"" max=""4"" width=""22"" customWidth=""1""/>");
            sb.AppendLine(@"<col min=""5"" max=""6"" width=""15"" customWidth=""1""/>");
            sb.AppendLine(@"<col min=""7"" max=""9"" width=""16"" customWidth=""1""/>");
            sb.AppendLine(@"<col min=""10"" max=""11"" width=""14"" customWidth=""1""/>");
            sb.AppendLine(@"<col min=""12"" max=""12"" width=""38"" customWidth=""1""/>");
            sb.AppendLine(@"</cols>");
            sb.AppendLine(@"<sheetData>");

            // Row 2: Üst Başlık & Form Kodu
            sb.AppendLine(@"<row r=""2"">");
            sb.AppendLine(MetinHucre("A2", "KOCAELİ ÜNİVERSİTESİ YAZILIM MÜHENDİSLİĞİ BÖLÜMÜ", 1));
            sb.AppendLine(MetinHucre("L2", "MF-OGR-EK-17", 1));
            sb.AppendLine(@"</row>");

            // Row 3: Dönem Başlığı
            sb.AppendLine(@"<row r=""3"">");
            sb.AppendLine(MetinHucre("A3", $"{donem} EĞİTİM ÖĞRETİM DÖNEMİ STAJ BAŞVURU LİSTESİ", 1));
            sb.AppendLine(@"</row>");

            // Row 4: Üst Grup Başlıkları
            sb.AppendLine(@"<row r=""4"">");
            sb.AppendLine(MetinHucre("A4", "Öğrenci Bilgileri", 2));
            sb.AppendLine(MetinHucre("G4", "Staj Bilgileri", 2));
            sb.AppendLine(MetinHucre("L4", "İşletme Bilgileri", 2));
            sb.AppendLine(@"</row>");

            // Row 5: Resmi ek17.xlsx 12 Sütun Başlığı
            string[] basliklar =
            {
                "Sıra No",
                "Adı",
                "Soyadı",
                "* T.C. No / Uyruğu",
                "Doğum Tarihi",
                "** Sağlık Yardım Statüsü",
                "Staj Başlangıç Tarihi",
                "Staj Bitiş Tarihi",
                "Staj Yaptığı Gün Sayısı",
                "Devam Etmediği Günler",
                "*** Yurtdışı Stajı mı? (E/H)",
                "İşletme Adı-Adresi"
            };
            sb.AppendLine(@"<row r=""5"">");
            for (int c = 0; c < basliklar.Length; c++)
                sb.AppendLine(MetinHucre($"{SutunHarfi(c)}5", basliklar[c], 2));
            sb.AppendLine(@"</row>");

            // Row 6+: Öğrenci Satırları
            int satirNo = 6;
            int sira = 1;
            foreach (var e in evraklar)
            {
                var o = e.Ogrenci;
                var adSoyad = (o?.AdSoyad ?? "").Trim();
                var sonBosluk = adSoyad.LastIndexOf(' ');
                var adi = sonBosluk > 0 ? adSoyad[..sonBosluk].Trim() : adSoyad;
                var soyadi = sonBosluk > 0 ? adSoyad[(sonBosluk + 1)..].Trim() : "";

                var uyruk = string.IsNullOrWhiteSpace(o?.Uyruk) ? "T.C." : o.Uyruk;
                var tcUyruk = o != null
                    ? (uyruk.Equals("T.C.", StringComparison.OrdinalIgnoreCase) ? (o.TcKimlik ?? "") : $"{o.TcKimlik} ({uyruk})")
                    : "";

                var saglikKodu = !string.IsNullOrWhiteSpace(e.SaglikYardimKodu)
                    ? e.SaglikYardimKodu
                    : SaglikMetnindenKodCikar(o?.SaglikYardimiStatusu);

                var dogumTarihi = o?.DogumTarihi.HasValue == true ? o.DogumTarihi.Value.ToString("dd.MM.yyyy") : "";
                var baslangic = e.StajBaslangicTarihi?.ToString("dd.MM.yyyy") ?? "";
                var bitis = e.StajBitisTarihi?.ToString("dd.MM.yyyy") ?? "";
                var isletme = string.Join(" - ", new[] { e.KurumAdi, e.KurumAdresi }.Where(x => !string.IsNullOrWhiteSpace(x)));

                sb.AppendLine($@"<row r=""{satirNo}"">");
                sb.AppendLine(SayiHucre($"A{satirNo}", sira, 3));
                sb.AppendLine(MetinHucre($"B{satirNo}", adi, 3));
                sb.AppendLine(MetinHucre($"C{satirNo}", soyadi, 3));
                sb.AppendLine(MetinHucre($"D{satirNo}", tcUyruk, 3));
                sb.AppendLine(MetinHucre($"E{satirNo}", dogumTarihi, 3));
                sb.AppendLine(MetinHucre($"F{satirNo}", saglikKodu, 3));
                sb.AppendLine(MetinHucre($"G{satirNo}", baslangic, 3));
                sb.AppendLine(MetinHucre($"H{satirNo}", bitis, 3));
                sb.AppendLine(SayiHucre($"I{satirNo}", e.HesaplananStajGunu, 3));
                sb.AppendLine(MetinHucre($"J{satirNo}", "0", 3));
                sb.AppendLine(MetinHucre($"K{satirNo}", e.YurtdisiStajiMi ?? "Hayır", 3));
                sb.AppendLine(MetinHucre($"L{satirNo}", isletme, 3));
                sb.AppendLine(@"</row>");

                satirNo++;
                sira++;
            }

            // Resmi Dipnotlar ve Düzenleyen İmza Alanı
            satirNo += 2;
            sb.AppendLine($@"<row r=""{satirNo}"">{MetinHucre($"A{satirNo}", "* 99 ile başlayan T.C. Numaraları Yabancı Uyruk olup, uyruk bilgisinin yazılması gerekmektedir.", 0)}</row>");
            satirNo++;
            sb.AppendLine($@"<row r=""{satirNo}"">{MetinHucre($"A{satirNo}", "** Ek-16 formunda öğrencinin işaretlediği rakam yazılacaktır. (25 Yaşından Gün Almış Erkek Öğrenciler 6 nolu Sağlık Statüsünü İşaretler)", 0)}</row>");
            satirNo++;
            sb.AppendLine($@"<row r=""{satirNo}"">{MetinHucre($"A{satirNo}", "*** E İse Öğrenci Kendi İmkanlarıyla SGK Yaptırır", 0)}</row>");
            satirNo += 2;
            sb.AppendLine($@"<row r=""{satirNo}"">{MetinHucre($"B{satirNo}", $"Tarih: {DateTime.UtcNow.AddHours(3):dd.MM.yyyy}", 0)}</row>");
            satirNo++;
            sb.AppendLine($@"<row r=""{satirNo}"">{MetinHucre($"B{satirNo}", "Düzenleyenin Adı-Soyadı: Bölüm Staj Komisyonu", 0)}</row>");
            satirNo++;
            sb.AppendLine($@"<row r=""{satirNo}"">{MetinHucre($"B{satirNo}", "İmza:", 0)}</row>");

            sb.AppendLine(@"</sheetData>");
            sb.AppendLine(@"<mergeCells count=""4"">");
            sb.AppendLine(@"<mergeCell ref=""A2:K2""/>");
            sb.AppendLine(@"<mergeCell ref=""A3:L3""/>");
            sb.AppendLine(@"<mergeCell ref=""A4:F4""/>");
            sb.AppendLine(@"<mergeCell ref=""G4:K4""/>");
            sb.AppendLine(@"</mergeCells>");
            sb.AppendLine(@"</worksheet>");
            return sb.ToString();
        }

        private static string SaglikMetnindenKodCikar(string? statu)
        {
            if (string.IsNullOrWhiteSpace(statu)) return "";
            if (statu.Contains("Genel Sağlık", StringComparison.OrdinalIgnoreCase)) return "1";
            if (statu.Contains("Ailesi", StringComparison.OrdinalIgnoreCase) || statu.Contains("Anne-Baba", StringComparison.OrdinalIgnoreCase)) return "2";
            if (statu.Contains("Kendi sigortasından", StringComparison.OrdinalIgnoreCase) || statu.Contains("Sosyal Sigortalar", StringComparison.OrdinalIgnoreCase)) return "3";
            if (statu.Contains("Bağ-Kur", StringComparison.OrdinalIgnoreCase)) return "4";
            if (statu.Contains("Emekli", StringComparison.OrdinalIgnoreCase)) return "5";
            if (statu.Contains("almıyor", StringComparison.OrdinalIgnoreCase) || statu.Contains("alamıyorum", StringComparison.OrdinalIgnoreCase)) return "6";
            return statu;
        }

        private static string MetinHucre(string refHucre, string deger, int stil) =>
            $@"<c r=""{refHucre}"" s=""{stil}"" t=""inlineStr""><is><t>{SecurityElement.Escape(deger)}</t></is></c>";

        private static string SayiHucre(string refHucre, int deger, int stil) =>
            $@"<c r=""{refHucre}"" s=""{stil}""><v>{deger}</v></c>";

        private static string SutunHarfi(int index) => ((char)('A' + index)).ToString();

        private static void DosyaEkle(ZipArchive zip, string yol, string icerik)
        {
            var entry = zip.CreateEntry(yol);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(icerik);
        }

        private static string ContentTypesXml() => @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">
  <Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/>
  <Default Extension=""xml"" ContentType=""application/xml""/>
  <Override PartName=""/xl/workbook.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml""/>
  <Override PartName=""/xl/worksheets/sheet1.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/>
  <Override PartName=""/xl/styles.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml""/>
</Types>";

        private static string RootRelsXml() => @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""xl/workbook.xml""/>
</Relationships>";

        private static string WorkbookXml() => @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<workbook xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"" xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships"">
  <sheets><sheet name=""Ek17 Formu"" sheetId=""1"" r:id=""rId1""/></sheets>
</workbook>";

        private static string WorkbookRelsXml() => @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet1.xml""/>
  <Relationship Id=""rId2"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"" Target=""styles.xml""/>
</Relationships>";

        private static string StylesXml() => @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <fonts count=""2"">
    <font><sz val=""10""/><name val=""Calibri""/></font>
    <font><b/><sz val=""10""/><name val=""Calibri""/></font>
  </fonts>
  <fills count=""3"">
    <fill><patternFill patternType=""none""/></fill>
    <fill><patternFill patternType=""gray125""/></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFD9E1F2""/><bgColor indexed=""64""/></patternFill></fill>
  </fills>
  <borders count=""2"">
    <border><left/><right/><top/><bottom/><diagonal/></border>
    <border><left style=""thin""/><right style=""thin""/><top style=""thin""/><bottom style=""thin""/></border>
  </borders>
  <cellStyleXfs count=""1""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/></cellStyleXfs>
  <cellXfs count=""4"">
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0""/>
    <xf numFmtId=""0"" fontId=""1"" fillId=""0"" borderId=""0"" xfId=""0""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""1"" fillId=""2"" borderId=""1"" xfId=""0""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0""><alignment vertical=""center"" wrapText=""1""/></xf>
  </cellXfs>
</styleSheet>";
    }
}