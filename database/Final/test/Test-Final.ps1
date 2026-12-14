param([string]$Sunucu = '(localdb)\MSSQLLocalDB')
$ErrorActionPreference = 'Stop'
$projeDizini = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$projeler = @(Get-ChildItem -LiteralPath $projeDizini -Filter '*.csproj' -File)
if ($projeler.Count -ne 1) { throw 'Uygulama .csproj dosyasi bulunamadi.' }
$proje = $projeler[0].FullName
function Baglanti([string]$ad) {
    $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
    $b['Data Source'] = $Sunucu
    $b['Initial Catalog'] = $ad
    $b['Integrated Security'] = $true
    $b['TrustServerCertificate'] = $true
    return $b.ConnectionString
}
function Sorgu([string]$ad,[string]$sql,[switch]$Skaler) {
    $cn = New-Object System.Data.SqlClient.SqlConnection (Baglanti $ad)
    try {
        $cn.Open()
        $cmd = $cn.CreateCommand()
        $cmd.CommandText = $sql
        $cmd.CommandTimeout = 120
        if ($Skaler) { return $cmd.ExecuteScalar() }
        [void]$cmd.ExecuteNonQuery()
    } finally { $cn.Dispose() }
}
$testSql = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FinalDogrulama.sql'))
$eskiSema = @'
CREATE TABLE dbo.Kullanicilar(Id int IDENTITY PRIMARY KEY,Discriminator nvarchar(13) NOT NULL,
 AdSoyad nvarchar(max),Eposta nvarchar(max),SifreHash nvarchar(max),HataliGirisSayisi int NOT NULL,
 HesapKilitliMi bit NOT NULL,OgrenciNo nvarchar(max),TcKimlik nvarchar(max),Bolum nvarchar(max),
 StajBaslangicTarihi datetime2,StajBitisTarihi datetime2,StajGunleri nvarchar(max));
CREATE TABLE dbo.Evraklar(Id int IDENTITY PRIMARY KEY,OgrenciId int NOT NULL,DosyaYolu nvarchar(max),GoogleFormUrl nvarchar(max),Statu nvarchar(max));
INSERT dbo.Kullanicilar(Discriminator,AdSoyad,Eposta,HataliGirisSayisi,HesapKilitliMi) VALUES(N'Ogrenci',N'Vize test',N'eski@example.invalid',0,0);
INSERT dbo.Evraklar(OgrenciId,DosyaYolu,GoogleFormUrl,Statu) VALUES(CONVERT(int,SCOPE_IDENTITY()),N'/uploads/eski.pdf',N'Belirtilmedi',N'Onay Bekliyor');
'@
$eskiGecmis = @'
CREATE TABLE dbo.__EFMigrationsHistory(MigrationId nvarchar(150) PRIMARY KEY,ProductVersion nvarchar(32) NOT NULL);
INSERT dbo.__EFMigrationsHistory VALUES(N'20261031122549_StajBilgileriSutunlariEklendi',N'10.0.13'),(N'20261104200604_SonDegisiklikler',N'10.0.13');
'@
$motor = Sorgu 'master' "SELECT CONVERT(varchar(40),SERVERPROPERTY('ProductVersion'))" -Skaler
if ([int]($motor.Split('.')[0]) -lt 16) { throw "SQL Server 2022 (16.x) veya daha yenisi gerekir. Bulunan: $motor" }
Write-Host "SQL Server $motor"
$gecici = Join-Path ([IO.Path]::GetTempPath()) ('ProlabFinalEf_'+[guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $gecici)
try {
    & dotnet tool install dotnet-ef --version 10.0.13 --tool-path $gecici
    if ($LASTEXITCODE -ne 0) { throw 'EF test araci kurulamadi.' }
    & dotnet build $proje --nologo
    if ($LASTEXITCODE -ne 0) { throw 'C# derlemesi basarisiz.' }
    $ef = Join-Path $gecici 'dotnet-ef.exe'
    foreach ($senaryo in @('Bos','VizeGecmissiz','VizeGecmisli')) {
        $ad = 'StajFinalTest_'+[guid]::NewGuid().ToString('N')
        Sorgu 'master' "CREATE DATABASE [$ad];"
        try {
            if ($senaryo -ne 'Bos') { Sorgu $ad $eskiSema }
            if ($senaryo -eq 'VizeGecmisli') { Sorgu $ad $eskiGecmis }
            $bag = Baglanti $ad
            foreach ($tur in 1,2) {
                & $ef database update --project $proje --startup-project $proje --connection $bag --no-build
                if ($LASTEXITCODE -ne 0) { throw "$senaryo migration hatasi (tur $tur)." }
            }
            if ($senaryo -ne 'Bos') {
                $eski = Sorgu $ad "SELECT COUNT(*) FROM dbo.Evraklar WHERE DosyaYolu=N'/uploads/eski.pdf' AND Statu=N'Onay Bekliyor' AND YuklemeZamani IS NULL;" -Skaler
                if ($eski -ne 1) { throw 'Eski evrak korunamadi.' }
            }
            Sorgu $ad $testSql
            Write-Host "GECTI: $senaryo" -ForegroundColor Green
        } finally {
            [System.Data.SqlClient.SqlConnection]::ClearAllPools()
            Sorgu 'master' "ALTER DATABASE [$ad] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$ad];"
        }
    }
} finally {
    Remove-Item -LiteralPath $gecici -Recurse -Force
}
