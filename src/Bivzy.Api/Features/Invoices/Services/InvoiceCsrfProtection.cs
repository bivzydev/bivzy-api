using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Bivzy.Api.Features.Invoices.Services;

public static class InvoiceCsrfProtection
{
    public const string CookieName = "bivzy_invoice_csrf";
    public const string HeaderName = "X-XSRF-TOKEN";
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(30);

    public static string IssueToken(HttpContext context)
    {
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        context.Response.Cookies.Append(CookieName, token, CreateCookieOptions(context, httpOnly: false));
        return token;
    }

    public static bool IsValidRequest(HttpContext context)
    {
        var cookieToken = context.Request.Cookies[CookieName];
        var headerToken = context.Request.Headers[HeaderName].ToString();
        if (string.IsNullOrEmpty(cookieToken) ||
            string.IsNullOrEmpty(headerToken) ||
            cookieToken.Length != headerToken.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(cookieToken),
            Encoding.UTF8.GetBytes(headerToken));
    }

    public static void SetSessionCookie(HttpContext context, InvoiceAuthenticationResult session)
    {
        context.Response.Cookies.Append(
            InvoiceCookieAuthenticationHandler.SessionCookieName,
            session.Token,
            CreateCookieOptions(context, httpOnly: true, session.ExpiresAt));
    }

    public static void ClearSessionCookie(HttpContext context)
    {
        context.Response.Cookies.Delete(
            InvoiceCookieAuthenticationHandler.SessionCookieName,
            CreateCookieOptions(context, httpOnly: true));
        context.Response.Cookies.Delete(CookieName, CreateCookieOptions(context, httpOnly: false));
    }

    private static CookieOptions CreateCookieOptions(
        HttpContext context,
        bool httpOnly,
        DateTimeOffset? expiresAt = null) =>
        new()
        {
            HttpOnly = httpOnly,
            Secure = context.Request.IsHttps,
            SameSite = context.Request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            Expires = expiresAt,
            MaxAge = expiresAt is null ? TokenLifetime : expiresAt.Value - DateTimeOffset.UtcNow
        };
}
