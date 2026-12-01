namespace RunBase.Application.Dashboard;

public interface IDashboardReadModel
{
    Task<DashboardResponse> GetAsync(
        DateOnly today,
        int recentOrderLimit,
        CancellationToken cancellationToken = default);
}
