using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace StajYönetimSistemi.Filters
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class RolYetkiAttribute : ActionFilterAttribute
    {
        private readonly string[] _beklenenRoller;

        public RolYetkiAttribute(params string[] beklenenRoller)
        {
            _beklenenRoller = beklenenRoller;
        }

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var rol = context.HttpContext.Session.GetString("Rol");
            var kullaniciId = context.HttpContext.Session.GetInt32("KullaniciId");

            if (kullaniciId == null || string.IsNullOrEmpty(rol) || !_beklenenRoller.Contains(rol))
            {
                if (context.HttpContext.Request.Path.Value?.Contains("OzetJson", StringComparison.OrdinalIgnoreCase) == true)
                {
                    context.Result = new UnauthorizedResult();
                    return;
                }

                context.HttpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Result = new ContentResult
                {
                    StatusCode = StatusCodes.Status403Forbidden,
                    ContentType = "text/html; charset=utf-8",
                    Content = """
                        <!DOCTYPE html>
                        <html lang="tr">
                        <head>
                            <meta charset="utf-8" />
                            <meta http-equiv="refresh" content="0;url=/Auth/Login?yetkisiz=1" />
                            <title>403 Yetkisiz Erişim</title>
                        </head>
                        <body>
                            <script>window.location.replace('/Auth/Login?yetkisiz=1');</script>
                        </body>
                        </html>
                        """
                };
            }
        }
    }
}