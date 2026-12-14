using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajYönetimSistemi.Migrations
{
    /// <inheritdoc />
    public partial class StajBilgileriSutunlariEklendi : Migration
    {
        /// <inheritdoc />
                protected override void Up(MigrationBuilder migrationBuilder)
        {
            // EnsureCreated ile başlamış vize kurulumlarında bu sütunlar zaten bulunabilir.
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.Kullanicilar', N'StajBaslangicTarihi') IS NULL
                    ALTER TABLE dbo.Kullanicilar ADD StajBaslangicTarihi datetime2 NULL;
                IF COL_LENGTH(N'dbo.Kullanicilar', N'StajBitisTarihi') IS NULL
                    ALTER TABLE dbo.Kullanicilar ADD StajBitisTarihi datetime2 NULL;
                IF COL_LENGTH(N'dbo.Kullanicilar', N'StajGunleri') IS NULL
                    ALTER TABLE dbo.Kullanicilar ADD StajGunleri nvarchar(max) NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Hata durumunda (geri alma işleminde) sadece bu sütunlar silinir.
            migrationBuilder.DropColumn(
                name: "StajBaslangicTarihi",
                table: "Kullanicilar");

            migrationBuilder.DropColumn(
                name: "StajBitisTarihi",
                table: "Kullanicilar");

            migrationBuilder.DropColumn(
                name: "StajGunleri",
                table: "Kullanicilar");
        }
    }
}