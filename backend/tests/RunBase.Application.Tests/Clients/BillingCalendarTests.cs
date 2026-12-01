using RunBase.Domain.Clients;
using RunBase.Domain.Plans;

namespace RunBase.Application.Tests.Clients;

public sealed class BillingCalendarTests
{
    [Fact]
    public void BillingUsesTheWorkspaceDayAndTheSamePaidActiveCohort()
    {
        var utc = new DateTimeOffset(2026, 11, 30, 1, 15, 0, TimeSpan.Zero);
        var localDay = BillingCalendar.Today(utc);

        Assert.Equal(new DateOnly(2026, 11, 29), localDay);
        Assert.False(BillingCalendar.IsOverdue(ClientStatus.Active, PlanStage.Plus, localDay, localDay));
        Assert.True(BillingCalendar.IsUpcoming(ClientStatus.Active, PlanStage.Plus, localDay, localDay));
        Assert.True(BillingCalendar.IsUpcoming(ClientStatus.Active, PlanStage.Premium, localDay.AddDays(7), localDay));
        Assert.False(BillingCalendar.IsUpcoming(ClientStatus.Active, PlanStage.Premium, localDay.AddDays(8), localDay));
        Assert.False(BillingCalendar.IsOverdue(ClientStatus.Active, PlanStage.Free, localDay.AddDays(-1), localDay));
        Assert.False(BillingCalendar.IsOverdue(ClientStatus.Inactive, PlanStage.Plus, localDay.AddDays(-1), localDay));
        Assert.True(BillingCalendar.IsOverdue(ClientStatus.Active, PlanStage.Plus, localDay.AddDays(-1), localDay));
    }
}
