using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Auth;

public record UserSummary(int Id, string Name, UserRole Role);

/// <summary>Giriş ekranı: kullanıcı listesi. Hiç kullanıcı yoksa ilk yönetici oluşturulur.</summary>
public record LoginScreenResponse(bool NeedsSetup, IReadOnlyList<UserSummary> Users);

public record SetupRequest([Required, MaxLength(50)] string Name, [Required, RegularExpression(@"^\d{4,6}$")] string Pin);

public record LoginRequest(int UserId, [Required] string Pin);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Giriş");
        auth.MapGet("/users", GetLoginScreen).AllowAnonymous();
        auth.MapPost("/setup", Setup).AllowAnonymous();
        auth.MapPost("/login", Login).AllowAnonymous();
        auth.MapPost("/logout", Logout).AllowAnonymous();
        auth.MapGet("/me", Me);
    }

    private static async Task<Ok<LoginScreenResponse>> GetLoginScreen(AppDbContext db, CancellationToken ct)
    {
        var users = await db.Users
            .Where(u => u.IsActive)
            .OrderBy(u => u.Name)
            .Select(u => new UserSummary(u.Id, u.Name, u.Role))
            .ToListAsync(ct);

        return TypedResults.Ok(new LoginScreenResponse(!await db.Users.AnyAsync(ct), users));
    }

    private static async Task<Ok<UserSummary>> Setup(SetupRequest request, AppDbContext db, HttpContext http, CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct))
            throw new DomainException("Kurulum zaten yapılmış.");

        var admin = new User { Name = request.Name.Trim(), Role = UserRole.Admin, PinHash = PinHasher.Hash(request.Pin) };
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);

        await http.SignInAsync(AuthSetup.CreatePrincipal(admin));
        return TypedResults.Ok(new UserSummary(admin.Id, admin.Name, admin.Role));
    }

    private static async Task<Ok<UserSummary>> Login(LoginRequest request, AppDbContext db, HttpContext http, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId && u.IsActive, ct);
        if (user is null || !PinHasher.Verify(request.Pin, user.PinHash))
        {
            // Art arda PIN denemesini yavaşlatır.
            await Task.Delay(500, ct);
            throw new DomainException("PIN hatalı.");
        }

        await http.SignInAsync(AuthSetup.CreatePrincipal(user));
        return TypedResults.Ok(new UserSummary(user.Id, user.Name, user.Role));
    }

    private static async Task<NoContent> Logout(HttpContext http, CancellationToken ct)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<UserSummary>, UnauthorizedHttpResult>> Me(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
    {
        // Kullanıcı pasife alındıysa ya da rolü değiştiyse eski çerez geçersiz sayılır.
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == principal.UserId() && u.IsActive, ct);
        if (user is null || user.Role.ToString() != principal.FindFirstValue(ClaimTypes.Role))
            return TypedResults.Unauthorized();

        return TypedResults.Ok(new UserSummary(user.Id, user.Name, user.Role));
    }
}
