using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Users;

public record UserResponse(int Id, string Name, UserRole Role, bool IsActive);

/// <summary>Pin boş bırakılırsa (güncellemede) eski PIN kalır.</summary>
public record UserRequest(
    [Required, MaxLength(50)] string Name,
    UserRole Role,
    [RegularExpression(@"^\d{4,6}$")] string? Pin,
    bool IsActive = true);

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").WithTags("Kullanıcılar").RequireAuthorization(Policies.Admin);
        users.MapGet("/", GetUsers);
        users.MapPost("/", CreateUser);
        users.MapPut("/{id:int}", UpdateUser);
    }

    private static async Task<Ok<List<UserResponse>>> GetUsers(AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.Users
            .OrderByDescending(u => u.IsActive).ThenBy(u => u.Name)
            .Select(u => new UserResponse(u.Id, u.Name, u.Role, u.IsActive))
            .ToListAsync(ct));

    private static async Task<Created<UserResponse>> CreateUser(UserRequest request, AppDbContext db, CancellationToken ct)
    {
        if (request.Pin is null)
            throw new DomainException("Yeni kullanıcı için PIN girilmelidir.");
        await EnsureNameIsFreeAsync(db, request.Name, null, ct);

        var user = new User { Name = request.Name.Trim(), Role = request.Role, PinHash = PinHasher.Hash(request.Pin), IsActive = request.IsActive };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/users/{user.Id}", new UserResponse(user.Id, user.Name, user.Role, user.IsActive));
    }

    private static async Task<Results<NoContent, NotFound>> UpdateUser(
        int id, UserRequest request, AppDbContext db, ClaimsPrincipal principal, CancellationToken ct)
    {
        var user = await db.Users.FindAsync([id], ct);
        if (user is null)
            return TypedResults.NotFound();

        await EnsureNameIsFreeAsync(db, request.Name, id, ct);

        var losesAdmin = user.Role == UserRole.Admin && (request.Role != UserRole.Admin || !request.IsActive);
        if (losesAdmin && !await db.Users.AnyAsync(u => u.Id != id && u.Role == UserRole.Admin && u.IsActive, ct))
            throw new DomainException("En az bir aktif yönetici kalmalıdır.");
        if (id == principal.UserId() && !request.IsActive)
            throw new DomainException("Kendi hesabınızı pasife alamazsınız.");

        user.Name = request.Name.Trim();
        user.Role = request.Role;
        user.IsActive = request.IsActive;
        if (request.Pin is not null)
            user.PinHash = PinHasher.Hash(request.Pin);

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task EnsureNameIsFreeAsync(AppDbContext db, string name, int? exceptId, CancellationToken ct)
    {
        var trimmed = name.Trim();
        if (await db.Users.AnyAsync(u => u.Name == trimmed && u.Id != exceptId, ct))
            throw new DomainException($"'{trimmed}' adında bir kullanıcı zaten var.");
    }
}
