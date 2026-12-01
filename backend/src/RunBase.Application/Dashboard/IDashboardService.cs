namespace RunBase.Application.Dashboard;

public interface IDashboardService
{
    Task<DashboardResponse> GetAsync(
        DateTimeOffset now,
        bool includeRecentOrders,
        CancellationToken cancellationToken = default);
}
