using System.Threading.Channels;
using StajYönetimSistemi.Models;

namespace StajYönetimSistemi.Services
{
    public record OcrKuyrukIsi(
        int OgrenciId,
        string DosyaYolu,
        string TamDosyaYolu,
        string Uzanti,
        string? GoogleFormUrl,
        short AkademikYil,
        string Donem,
        DateTime TeslimTarihi,
        DateTime BaslangicTarihi,
        DateTime BitisTarihi,
        byte HaftaMaskesi,
        int? OncekiEvrakId,
        int? FormMuhendisSayisi,
        TaskCompletionSource<int> TamamlandiSinyali);

    public class OcrArkaPlanServisi : BackgroundService
    {
        private readonly Channel<OcrKuyrukIsi> _kuyruk = Channel.CreateUnbounded<OcrKuyrukIsi>();
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<OcrArkaPlanServisi> _logger;

        public OcrArkaPlanServisi(IServiceScopeFactory scopeFactory, ILogger<OcrArkaPlanServisi> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public ValueTask KuyrugaEkleAsync(OcrKuyrukIsi isGorevi, CancellationToken ct = default)
            => _kuyruk.Writer.WriteAsync(isGorevi, ct);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var isGorevi in _kuyruk.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var ocr = scope.ServiceProvider.GetRequiredService<IOcrServisi>();
                    var db = scope.ServiceProvider.GetRequiredService<StajVeritabaniServisi>();

                    var okunan = await ocr.BelgeOkuAsync(isGorevi.TamDosyaYolu, isGorevi.Uzanti);
                    var dogrulama = Ek16BelgeDogrulamaServisi.BelgeyiDogrula(okunan, isGorevi.Uzanti, isGorevi.FormMuhendisSayisi);

                    if (!dogrulama.GecerliEk16Mi)
                    {
                        if (File.Exists(isGorevi.TamDosyaYolu))
                            File.Delete(isGorevi.TamDosyaYolu);
                        isGorevi.TamamlandiSinyali.TrySetException(
                            new InvalidOperationException(dogrulama.RedNedeni ?? "Geçersiz EK-16 belgesi."));
                        continue;
                    }

                    DateTime etkinTeslim = okunan.BelgedekiTeslimTarihi ?? isGorevi.TeslimTarihi;
                    int yeniEvrakId = await db.Ek16BasvuruOlusturVeInceleAsync(
                        ogrenciId: isGorevi.OgrenciId,
                        dosyaYolu: isGorevi.DosyaYolu,
                        googleFormUrl: isGorevi.GoogleFormUrl,
                        akademikYil: isGorevi.AkademikYil,
                        donem: isGorevi.Donem,
                        teslimTarihi: etkinTeslim,
                        baslangicTarihi: isGorevi.BaslangicTarihi,
                        bitisTarihi: isGorevi.BitisTarihi,
                        haftaMaskesi: isGorevi.HaftaMaskesi,
                        ocr: okunan,
                        oncekiEvrakId: isGorevi.OncekiEvrakId,
                        ekstraBulgular: dogrulama.EkBulgular,
                        formMuhendisSayisi: isGorevi.FormMuhendisSayisi);

                    isGorevi.TamamlandiSinyali.TrySetResult(yeniEvrakId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Arka plan OCR işlemi sırasında hata oluştu.");
                    isGorevi.TamamlandiSinyali.TrySetException(ex);
                }
            }
        }
    }
}