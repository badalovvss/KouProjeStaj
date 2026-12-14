using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StajYönetimSistemi.Data;

namespace StajYönetimSistemi.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261122000000_FinalVeritabani")]
public class FinalVeritabani : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var assembly = typeof(FinalVeritabani).Assembly;
        foreach (var name in new[] { "01_Sema", "02_Takvim", "03_Ogrenci", "04_Basvuru", "05_Ocr", "06_Teslim", "07_Raporlama", "08_Giris", "09_TeyitVeBildirim", "10_YoneticiDurum", "11_OcrRaporVeOgrenciTeyit", "12_BildirimSistemi", "13_GoogleFormVeEkKontroller" })
        {
            using var stream = assembly.GetManifestResourceStream($"Staj.Final.{name}.sql")
                ?? throw new InvalidOperationException($"SQL kaynağı eksik: {name}");
            using var reader = new StreamReader(stream);
            foreach (var batch in Regex.Split(reader.ReadToEnd(), @"(?im)^[ \t]*GO[ \t]*\r?$"))
            {
                if (!string.IsNullOrWhiteSpace(batch))
                    migrationBuilder.Sql(batch);
            }
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Rapor ve dış teslim geçmişini geri almak için veritabanı yedeği kullanılır.");
}
