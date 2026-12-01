using RunBase.Domain.Clients;
using RunBase.Domain.Plans;

namespace RunBase.Application;

public static class BillingCalendar
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public const int UpcomingDays = 7;

    public static DateOnly Today(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);

    public static bool IsOverdue(ClientStatus status, PlanStage stage, DateOnly? due, DateOnly today) =>
        status == ClientStatus.Active && Plan.RequiresBillingDate(stage) && due < today;

    public static bool IsUpcoming(ClientStatus status, PlanStage stage, DateOnly? due, DateOnly today) =>
        status == ClientStatus.Active && Plan.RequiresBillingDate(stage) &&
        due >= today && due <= today.AddDays(UpcomingDays);
}
