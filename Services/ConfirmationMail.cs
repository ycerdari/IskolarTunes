using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace IskolarTunes.Services;

public static class ConfirmationMail
{
    public static async Task SendAsync(UserManager<ApplicationUser> users, IEmailSender sender,
        IUrlHelper url, string scheme, ApplicationUser user)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = url.Page("/Account/ConfirmEmail", null, new { area = "Identity", userId = user.Id, code }, scheme)
            ?? throw new InvalidOperationException("Unable to create a confirmation link.");
        await sender.SendEmailAsync(user.Email!, "Confirm your IskolarTunes email",
            $"<a href='{HtmlEncoder.Default.Encode(link)}'>Confirm your email</a> to sign in to IskolarTunes.");
    }
}
