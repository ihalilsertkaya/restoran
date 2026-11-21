namespace Restoran.Api.Features.Reporting;

/// <summary>Raporun kapsadığı günler (ikisi de dahil).</summary>
public record ReportPeriod(DateOnly From, DateOnly To);

/// <summary>
/// Hangi raporun ne zaman gönderileceği. Saf hesap: saat ve ayarı verirsin, vadesi gelmiş son dönemi öğrenirsin.
/// Bilgisayar gönderim saatinde kapalıysa açılınca kaçırılan son rapor gider.
/// </summary>
public static class ReportSchedule
{
    /// <summary>
    /// Günlük: gönderim saati 12:00 ve sonrasıysa o günün raporu (ör. 23:30), öncesiyse bir önceki günün raporu (ör. 08:00).
    /// Haftalık: her pazartesi, geçen pazartesi-pazar. Aylık: her ayın 1'i, geçen ayın tamamı.
    /// </summary>
    public static ReportPeriod LatestDue(ReportKind kind, DateTime localNow, TimeOnly at)
    {
        var today = DateOnly.FromDateTime(localNow);
        var reached = TimeOnly.FromDateTime(localNow) >= at;

        switch (kind)
        {
            case ReportKind.Daily:
            {
                var triggerDay = reached ? today : today.AddDays(-1);
                var reportDay = at.Hour < 12 ? triggerDay.AddDays(-1) : triggerDay;
                return new ReportPeriod(reportDay, reportDay);
            }
            case ReportKind.Weekly:
            {
                var sinceMonday = ((int)today.DayOfWeek + 6) % 7;
                var monday = today.AddDays(-sinceMonday);
                if (sinceMonday == 0 && !reached)
                    monday = monday.AddDays(-7);
                return new ReportPeriod(monday.AddDays(-7), monday.AddDays(-1));
            }
            default:
            {
                var first = new DateOnly(today.Year, today.Month, 1);
                if (today.Day == 1 && !reached)
                    first = first.AddMonths(-1);
                return new ReportPeriod(first.AddMonths(-1), first.AddDays(-1));
            }
        }
    }

    /// <summary>Karşılaştırma dönemi: günlükte geçen haftanın aynı günü, haftalıkta önceki hafta, aylıkta önceki ay.</summary>
    public static ReportPeriod Previous(ReportKind kind, ReportPeriod period) => kind switch
    {
        ReportKind.Daily => new ReportPeriod(period.From.AddDays(-7), period.To.AddDays(-7)),
        ReportKind.Weekly => new ReportPeriod(period.From.AddDays(-7), period.To.AddDays(-7)),
        _ => new ReportPeriod(period.From.AddMonths(-1), period.From.AddDays(-1)),
    };
}
