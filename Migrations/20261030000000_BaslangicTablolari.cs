using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StajYönetimSistemi.Data;

namespace StajYönetimSistemi.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261030000000_BaslangicTablolari")]
public class BaslangicTablolari : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        IF OBJECT_ID(N'dbo.Kullanicilar',N'U') IS NULL
            CREATE TABLE dbo.Kullanicilar(Id int IDENTITY PRIMARY KEY, Discriminator nvarchar(13) NOT NULL,
                AdSoyad nvarchar(max), Eposta nvarchar(max), SifreHash nvarchar(max), HataliGirisSayisi int NOT NULL,
                HesapKilitliMi bit NOT NULL, OgrenciNo nvarchar(max), TcKimlik nvarchar(max), Bolum nvarchar(max));
        IF OBJECT_ID(N'dbo.Evraklar',N'U') IS NULL
            CREATE TABLE dbo.Evraklar(Id int IDENTITY PRIMARY KEY, OgrenciId int NOT NULL,
                DosyaYolu nvarchar(max), GoogleFormUrl nvarchar(max), Statu nvarchar(max));
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Vize tablolarını geri almak için veritabanı yedeği kullanılır.");
}
