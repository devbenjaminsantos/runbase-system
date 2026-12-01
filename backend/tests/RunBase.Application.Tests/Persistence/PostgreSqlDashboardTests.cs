using Microsoft.EntityFrameworkCore;
using RunBase.Application.Dashboard;
using RunBase.Domain.Clients;
using RunBase.Domain.Orders;
using RunBase.Domain.Plans;
using RunBase.Infrastructure.Clients;
using RunBase.Infrastructure.Dashboard;

namespace RunBase.Application.Tests.Persistence;

[Collection(PostgreSqlCollection.Name)]
public sealed class PostgreSqlDashboardTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task Dashboard_AggregatesBillingAndLimitsOrderDetails()
    {
        await using var context = fixture.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        var dashboard = new DashboardService(new EfDashboardReadModel(context));
        var now = new DateTimeOffset(2026, 8, 21, 18, 0, 0, TimeSpan.Zero);
        var today = new DateOnly(2026, 8, 21);
        var baseline = await dashboard.GetAsync(now, includeRecentOrders: true);
        var latest = baseline.RecentOrders.FirstOrDefault()?.UpdatedAt.AddDays(1) ?? now;
        var due = CreateClient(ClientStatus.Active, PlanStage.Plus, today.AddDays(7), now);
        var overdue = CreateClient(ClientStatus.Active, PlanStage.Premium, today.AddDays(-1), now);
        var suspended = CreateClient(ClientStatus.Suspended, PlanStage.Plus, today, now);
        var free = CreateClient(ClientStatus.Active, PlanStage.Free, today, now);
        context.Clients.AddRange(due, overdue, suspended, free);
        var orders = Enumerable.Range(0, 6).Select(index => new Order(
            Guid.NewGuid(), due.Id, PlanStage.Plus,
            index == 0 ? OrderStatus.Pending : OrderStatus.Completed,
            10m, now, latest.AddMinutes(index))).ToArray();
        context.Orders.AddRange(orders);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var detailed = await dashboard.GetAsync(now, includeRecentOrders: true);
        var aggregate = await dashboard.GetAsync(now, includeRecentOrders: false);

        Assert.Equal(baseline.ActiveClientCount + 3, detailed.ActiveClientCount);
        Assert.Equal(baseline.TotalClientCount + 4, detailed.TotalClientCount);
        Assert.Equal(baseline.UpcomingBillingCount + 1, detailed.UpcomingBillingCount);
        Assert.Equal(baseline.OverdueBillingCount + 1, detailed.OverdueBillingCount);
        Assert.Equal(baseline.TotalOrderCount + 6, detailed.TotalOrderCount);
        Assert.Equal(baseline.CompletedRevenue + 50m, detailed.CompletedRevenue);
        Assert.Equal(baseline.OpenOrderCount + 1, detailed.OpenOrderCount);
        Assert.Equal(5, detailed.RecentOrders.Count);
        Assert.Equal(orders[^1].Id, detailed.RecentOrders[0].Id);
        Assert.All(detailed.RecentOrders, order => Assert.Equal(due.Name, order.ClientName));
        Assert.Equal(detailed.TotalOrderCount, aggregate.TotalOrderCount);
        Assert.Empty(aggregate.RecentOrders);

        await transaction.RollbackAsync();
    }

    private static ClientRecord CreateClient(ClientStatus status, PlanStage stage, DateOnly due, DateTimeOffset now)
    {
        var id = Guid.NewGuid();
        return new ClientRecord
        {
            Id = id,
            Name = $"Dashboard test {id:N}",
            EmailCipherText = "this query should not require a decryptable email",
            EmailLookupHash = id.ToString("N"),
            Status = status,
            PlanStage = stage,
            NextBillingAt = due,
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}
