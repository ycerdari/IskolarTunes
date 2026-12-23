using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace IskolarTunes.Controllers;

// Manual fetch redirects in a browser are opaque. Return the local destination
// only for the player shell, keeping regular MVC redirects for native forms.
[AttributeUsage(AttributeTargets.Class)]
public sealed class MusicNavigationAttribute : ResultFilterAttribute
{
    public override void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.HttpContext.Request.Headers["X-Partial"] != "1"
            || context.Controller is not Controller controller) return;
        var url = context.Result switch
        {
            RedirectToActionResult result => controller.Url.Action(result.ActionName, result.ControllerName,
                result.RouteValues, protocol: null, host: null, fragment: result.Fragment),
            LocalRedirectResult local => local.Url,
            _ => null
        };
        if (url == null || !controller.Url.IsLocalUrl(url)) return;
        controller.TempData.Keep();
        context.Result = new JsonResult(new { ok = true, message = "", data = new { location = url } });
    }
}
