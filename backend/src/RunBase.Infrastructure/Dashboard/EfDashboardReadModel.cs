using Microsoft.EntityFrameworkCore;
using RunBase.Application;
using RunBase.Application.Dashboard;
using RunBase.Domain.Clients;
using RunBase.Domain.Orders;
using RunBase.Domain.Plans;
using RunBase.Infrastructure.Persistence;

namespace RunBase.Infrastructure.Dashboard;

public sealed class EfDashboardReadModel(RunBaseDbContext dbContext) : IDashboardReadModel
{
    public async Task<DashboardResponse> GetAsync(
        DateOnly today,
        int recentOrderLimit,
        CancellationToken cancellationToken = default)
    {
        var endOfUpcomingWindow = today.AddDays(BillingCalendar.UpcomingDays);
        var clientsByStage = await dbContext.Clients
            .GroupBy(client => client.PlanStage)
            .Select(group => new
            {
                Stage = group.Key,
                Total = group.Count(),
                Active = group.Count(client => client.Status == ClientStatus.Active),
                Overdue = group.Count(client => client.Status == ClientStatus.Active &&
                    client.NextBillingAt < today),
                Upcoming = group.Count(client => client.Status == ClientStatus.Active &&
                    client.NextBillingAt >= today && client.NextBillingAt <= endOfUpcomingWindow)
            })
            .ToListAsync(cancellationToken);

        var plans = await dbContext.Plans
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Total = group.Count(),
                Active = group.Count(plan => plan.IsActive)
            })
            .SingleOrDefaultAsync(cancellationToken);

        var orders = await dbContext.Orders
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Total = group.Count(),
                Open = group.Count(order =>
                    order.Status == OrderStatus.Pending || order.Status == OrderStatus.Processing),
                Revenue = group.Sum(order =>
                    order.Status == OrderStatus.Completed ? order.FinalAmount : 0m)
            })
            .SingleOrDefaultAsync(cancellationToken);

        IReadOnlyList<DashboardRecentOrderResponse> recentOrders = recentOrderLimit > 0
            ? await GetRecentOrdersAsync(recentOrderLimit, cancellationToken)
            : [];
        var paidStages = clientsByStage.Where(metrics => Plan.RequiresBillingDate(metrics.Stage)).ToArray();

        return new DashboardResponse(
            clientsByStage.Sum(metrics => metrics.Active),
            clientsByStage.Sum(metrics => metrics.Total),
            plans?.Active ?? 0,
            plans?.Total ?? 0,
            orders?.Open ?? 0,
            orders?.Total ?? 0,
            orders?.Revenue ?? 0,
            paidStages.Sum(metrics => metrics.Overdue),
            paidStages.Sum(metrics => metrics.Upcoming),
            recentOrders,
            clientsByStage.Select(metrics => new DashboardPlanDistributionResponse(metrics.Stage, metrics.Active))
                .ToArray());
    }

    private async Task<IReadOnlyList<DashboardRecentOrderResponse>> GetRecentOrdersAsync(
        int limit, CancellationToken cancellationToken)
    {
        var latestOrders = dbContext.Orders
            .OrderByDescending(order => order.UpdatedAt)
            .ThenByDescending(order => order.Id)
            .Take(limit);

        var query =
            from order in latestOrders
            join client in dbContext.Clients on order.ClientId equals client.Id into clients
            from client in clients.DefaultIfEmpty()
            orderby order.UpdatedAt descending, order.Id descending
            select new DashboardRecentOrderResponse(
                order.Id,
                client == null ? null : client.Name,
                order.PlanStage,
                order.Status,
                order.FinalAmount,
                order.UpdatedAt);

        return await query.ToListAsync(cancellationToken);
    }
}
