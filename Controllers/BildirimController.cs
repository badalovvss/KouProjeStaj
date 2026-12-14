using Microsoft.AspNetCore.Mvc;
using StajYönetimSistemi.Filters;
using Microsoft.AspNetCore.Mvc.Filters;
using StajYönetimSistemi.Services;

namespace StajYönetimSistemi.Controllers
{
    public class BildirimController : Controller
    {
        private readonly BildirimServisi _bildirimServisi;

        public BildirimController(BildirimServisi bildirimServisi)
        {
            _bildirimServisi = bildirimServisi;
        }

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            int? kullaniciId = HttpContext.Session.GetInt32("KullaniciId");
            string? rol = HttpContext.Session.GetString("Rol");

            if (!kullaniciId.HasValue || (rol != "ROLE_STUDENT" && rol != "ROLE_ADMIN"))
            {
                if (Request.Path.Value?.Contains("OzetJson", StringComparison.OrdinalIgnoreCase) == true)
                {
                    context.Result = new UnauthorizedResult();
                }
                else
                {
                    context.Result = new RedirectToActionResult("Login", "Auth", new { yetkisiz = 1 });
                }
                return;
            }

            base.OnActionExecuting(context);
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            int kullaniciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            string rol = HttpContext.Session.GetString("Rol") ?? "ROLE_STUDENT";

            ViewBag.Rol = rol;
            var liste = await _bildirimServisi.BildirimleriGetirAsync(kullaniciId, rol);
            return View(liste);
        }

        [HttpGet]
        public async Task<IActionResult> OzetJson()
        {
            int kullaniciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            string rol = HttpContext.Session.GetString("Rol") ?? "ROLE_STUDENT";

            var liste = await _bildirimServisi.BildirimleriGetirAsync(kullaniciId, rol);
            int okunmamis = liste.Count(b => !b.OkunduMu);
            return Json(new
            {
                okunmamisSayisi = okunmamis,
                sonBildirimler = liste.Take(5)
            });
        }

        [HttpPost]
        public async Task<IActionResult> OkunduIsaretle(long id, string? returnUrl = null)
        {
            int kullaniciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            string rol = HttpContext.Session.GetString("Rol") ?? "ROLE_STUDENT";

            await _bildirimServisi.OkunduIsaretleAsync(kullaniciId, rol, id);
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> TumunuOkunduIsaretle()
        {
            int kullaniciId = HttpContext.Session.GetInt32("KullaniciId") ?? 0;
            string rol = HttpContext.Session.GetString("Rol") ?? "ROLE_STUDENT";

            await _bildirimServisi.OkunduIsaretleAsync(kullaniciId, rol, null);
            TempData["Basari"] = "Tüm bildirimler okundu olarak işaretlendi.";
            return RedirectToAction(nameof(Index));
        }
    }
}