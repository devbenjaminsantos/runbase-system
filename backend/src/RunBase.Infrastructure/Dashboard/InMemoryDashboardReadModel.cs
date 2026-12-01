using RunBase.Application;
using RunBase.Application.Clients;
using RunBase.Application.Dashboard;
using RunBase.Application.Orders;
using RunBase.Application.Plans;
using RunBase.Domain.Clients;
using RunBase.Domain.Orders;

namespace RunBase.Infrastructure.Dashboard;

public sealed class InMemoryDashboardReadModel(
    IClientRepository clients,
    IOrderRepository orders,
    IPlanRepository plans) : IDashboardReadModel
{
    public async Task<DashboardResponse> GetAsync(
        DateOnly today,
        int recentOrderLimit,
        CancellationToken cancellationToken = default)
    {
        var allClients = await clients.ListAsync(cancellationToken);
        var allOrders = await orders.ListAsync(cancellationToken);
        var allPlans = await plans.ListAsync(cancellationToken);

        var activeClients = allClients.Where(client => client.Status == ClientStatus.Active).ToArray();
        IReadOnlyList<DashboardRecentOrderResponse> recentOrders = [];
        if (recentOrderLimit > 0)
        {
            var clientNames = allClients.ToDictionary(client => client.Id, client => client.Name);
            recentOrders = allOrders
                .OrderByDescending(order => order.UpdatedAt)
                .ThenByDescending(order => order.Id)
                .Take(recentOrderLimit)
                .Select(order => new DashboardRecentOrderResponse(
                    order.Id,
                    clientNames.GetValueOrDefault(order.ClientId),
                    order.PlanStage,
                    order.Status,
                    order.FinalAmount,
                    order.UpdatedAt))
                .ToArray();
        }

        return new DashboardResponse(
            activeClients.Length,
            allClients.Count,
            allPlans.Count(plan => plan.IsActive),
            allPlans.Count,
            allOrders.Count(order => order.Status is OrderStatus.Pending or OrderStatus.Processing),
            allOrders.Count,
            allOrders.Where(order => order.Status == OrderStatus.Completed).Sum(order => order.FinalAmount),
            activeClients.Count(client => BillingCalendar.IsOverdue(
                client.Status, client.PlanStage, client.NextBillingAt, today)),
            activeClients.Count(client => BillingCalendar.IsUpcoming(
                client.Status, client.PlanStage, client.NextBillingAt, today)),
            recentOrders,
            activeClients.GroupBy(client => client.PlanStage)
                .Select(group => new DashboardPlanDistributionResponse(group.Key, group.Count()))
                .ToArray());
    }
}
