using RunBase.Domain.Plans;

namespace RunBase.Application.Dashboard;

public sealed class DashboardService(IDashboardReadModel dashboard) : IDashboardService
{
    private const int RecentOrderLimit = 5;
    private static readonly PlanStage[] PlanStages = Enum.GetValues<PlanStage>();

    public async Task<DashboardResponse> GetAsync(
        DateTimeOffset now,
        bool includeRecentOrders,
        CancellationToken cancellationToken = default)
    {
        var response = await dashboard.GetAsync(
            BillingCalendar.Today(now), includeRecentOrders ? RecentOrderLimit : 0, cancellationToken);
        var countsByStage = response.PlanDistribution.ToDictionary(item => item.Stage, item => item.Count);
        var planDistribution = PlanStages
            .Select(stage => new DashboardPlanDistributionResponse(stage, countsByStage.GetValueOrDefault(stage)))
            .ToArray();

        return response with { PlanDistribution = planDistribution };
    }
}
