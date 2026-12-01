using RunBase.Domain.Plans;

namespace RunBase.Application.Notifications;

public interface INotificationAudienceReader
{
    Task<IReadOnlyList<NotificationAudienceCounts>> ReadAsync(
        DateOnly today,
        CancellationToken cancellationToken = default);
}

public sealed record NotificationAudienceCounts(
    PlanStage Stage,
    int ActiveClients,
    int UpcomingDueDates,
    int OverdueDates);
