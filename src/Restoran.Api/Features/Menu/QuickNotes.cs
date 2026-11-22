using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Restoran.Api.Common;
using Restoran.Api.Data;
using Restoran.Api.Domain;

namespace Restoran.Api.Features.Menu;

public record QuickNotesRequest(List<string> Notes);

/// <summary>
/// Sık kullanılan sipariş notları ("Acılı", "Soğansız"…). Garson not penceresinde tek dokunuşla seçer.
/// Herkes okuyabilir, sadece yönetici değiştirir. Hiç kaydedilmemişse varsayılan liste gelir.
/// </summary>
public static class QuickNoteEndpoints
{
    private const string Key = "notes.quick";
    private const int MaxNotes = 30;
    private const int MaxLength = 40;

    public static readonly string[] Defaults = ["Acılı", "Acısız", "Soğansız", "Az pişmiş", "Çok pişmiş", "Sosu ayrı", "Buzsuz", "Şekersiz"];

    public static void MapQuickNoteEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/settings/quick-notes").WithTags("Menü");
        group.MapGet("/", Get);
        group.MapPut("/", Save).RequireAuthorization(Policies.Admin);
    }

    private static async Task<Ok<List<string>>> Get(AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await LoadAsync(db, ct));

    private static async Task<Ok<List<string>>> Save(QuickNotesRequest request, AppDbContext db, CancellationToken ct)
    {
        var notes = request.Notes.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (notes.Count > MaxNotes)
            throw new DomainException($"En fazla {MaxNotes} hazır not olabilir.");
        if (notes.Any(n => n.Length > MaxLength))
            throw new DomainException($"Bir not en fazla {MaxLength} karakter olabilir.");

        await SettingsStore.SetAsync(db, Key, JsonSerializer.Serialize(notes), ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(notes);
    }

    public static async Task<List<string>> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        var stored = await SettingsStore.GetAsync(db, Key, ct);
        if (stored is null)
            return [.. Defaults];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(stored) ?? [.. Defaults];
        }
        catch (JsonException)
        {
            return [.. Defaults];
        }
    }
}
