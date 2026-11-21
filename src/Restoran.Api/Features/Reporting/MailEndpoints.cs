using Microsoft.AspNetCore.Http.HttpResults;
using Restoran.Api.Common;
using Restoran.Api.Data;

namespace Restoran.Api.Features.Reporting;

public static class MailEndpoints
{
    public static void MapMailEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/settings/mail").WithTags("E-posta").RequireAuthorization(Policies.Admin);
        group.MapGet("/", GetSettings);
        group.MapPut("/", SaveSettings);
        group.MapPost("/test", Test);
        group.MapPost("/send-report", SendReport);
    }

    private static async Task<Ok<MailSettingsResponse>> GetSettings(AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok((await MailSettings.LoadAsync(db, ct)).ToResponse());

    private static async Task<Ok<MailSettingsResponse>> SaveSettings(MailSettingsRequest request, AppDbContext db, CancellationToken ct)
    {
        await MailSettings.SaveAsync(db, request, ct);
        return TypedResults.Ok((await MailSettings.LoadAsync(db, ct)).ToResponse());
    }

    private static async Task<NoContent> Test(AppDbContext db, IMailSender mailer, CancellationToken ct)
    {
        await ReportService.SendTestAsync(db, mailer, ct);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> SendReport(
        AppDbContext db, IMailSender mailer, TimeProvider clock, CancellationToken ct, ReportKind kind = ReportKind.Daily)
    {
        await ReportService.SendNowAsync(db, mailer, kind, LocalTime.Now(clock), ct);
        return TypedResults.NoContent();
    }
}
