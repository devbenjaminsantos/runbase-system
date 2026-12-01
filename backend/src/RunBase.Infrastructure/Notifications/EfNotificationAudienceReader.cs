using Microsoft.EntityFrameworkCore;
using RunBase.Application;
using RunBase.Application.Notifications;
using RunBase.Domain.Clients;
using RunBase.Infrastructure.Persistence;

namespace RunBase.Infrastructure.Notifications;

public sealed class EfNotificationAudienceReader(RunBaseDbContext dbContext) : INotificationAudienceReader
{
    public async Task<IReadOnlyList<NotificationAudienceCounts>> ReadAsync(
        DateOnly today,
        CancellationToken cancellationToken = default)
    {
        var lastUpcomingDay = today.AddDays(BillingCalendar.UpcomingDays);
        return await dbContext.Clients
            .Where(client => client.Status == ClientStatus.Active)
            .GroupBy(client => client.PlanStage)
            .Select(group => new NotificationAudienceCounts(
                group.Key,
                group.Count(),
                group.Count(client => client.NextBillingAt >= today && client.NextBillingAt <= lastUpcomingDay),
                group.Count(client => client.NextBillingAt < today)))
            .ToListAsync(cancellationToken);
    }
}
