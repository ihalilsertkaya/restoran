using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Restoran.Api.Domain;

namespace Restoran.Api.Common;

public static class Policies
{
    /// <summary>Kasa ve yönetici.</summary>
    public const string Cashier = nameof(Cashier);

    /// <summary>Sadece yönetici.</summary>
    public const string Admin = nameof(Admin);
}

public static class AuthSetup
{
    public static void AddRestaurantAuth(this IServiceCollection services)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "restoran.auth";
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.HttpOnly = true;
                // Tablet her gün yeniden giriş istemesin; kullanılmazsa 30 gün sonra düşer.
                options.ExpireTimeSpan = TimeSpan.FromDays(30);
                options.SlidingExpiration = true;
                // API'de giriş sayfasına yönlendirme yerine 401 / 403 döner.
                options.Events.OnRedirectToLogin = ctx => SetStatus(ctx.Response, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = ctx => SetStatus(ctx.Response, StatusCodes.Status403Forbidden);
            });

        services.AddAuthorizationBuilder()
            // Aksi belirtilmedikçe her endpoint giriş ister.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.Cashier, p => p.RequireRole(nameof(UserRole.Cashier), nameof(UserRole.Admin)))
            .AddPolicy(Policies.Admin, p => p.RequireRole(nameof(UserRole.Admin)));
    }

    private static Task SetStatus(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }

    public static ClaimsPrincipal CreatePrincipal(User user) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.Name),
        new Claim(ClaimTypes.Role, user.Role.ToString()),
    ], CookieAuthenticationDefaults.AuthenticationScheme));

    public static bool IsCashierOrAdmin(this ClaimsPrincipal user) =>
        user.IsInRole(nameof(UserRole.Cashier)) || user.IsInRole(nameof(UserRole.Admin));

    public static int UserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Garsonun yetkisi olmayan bir işlem denenirse.</summary>
    public static void EnsureCashier(this ClaimsPrincipal user, string action)
    {
        if (!user.IsCashierOrAdmin())
            throw new ForbiddenException($"{action} için kasa veya yönetici yetkisi gerekir.");
    }
}

/// <summary>Yetkisiz işlem; API'de 403 + açıklama olarak döner.</summary>
public class ForbiddenException(string message) : Exception(message);
