using RunBase.Application.Notifications;
using RunBase.Application.Security;
using RunBase.Domain;
using RunBase.Domain.Clients;
using RunBase.Domain.Notifications;
using RunBase.Domain.Plans;
using RunBase.Infrastructure.Clients;
using RunBase.Infrastructure.Notifications;

namespace RunBase.Application.Tests.Notifications;

public sealed class NotificationCampaignsServiceTests
{
    [Fact]
    public async Task PreviewAsync_WithPromotion_CountsActiveTrialAndFreeClients()
    {
        var today = BillingCalendar.Today(DateTimeOffset.UtcNow);
        var service = await CreateServiceAsync(
            CreateClient("trial", ClientStatus.Active, PlanStage.Trial, null),
            CreateClient("free", ClientStatus.Active, PlanStage.Free, null),
            CreateClient("plus", ClientStatus.Active, PlanStage.Plus, today.AddDays(4)),
            CreateClient("inactive", ClientStatus.Inactive, PlanStage.Free, null));

        var result = await service.PreviewAsync(new NotificationCampaignPreviewRequest(
            NotificationCampaignType.Promotion));

        Assert.Equal(2, result.EstimatedAudienceCount);
    }

    [Fact]
    public async Task PreviewAsync_WithBillingUpcoming_CountsPaidClientsDueWithinSevenDays()
    {
        var today = BillingCalendar.Today(DateTimeOffset.UtcNow);
        var service = await CreateServiceAsync(
            CreateClient("due", ClientStatus.Active, PlanStage.Plus, today.AddDays(3)),
            CreateClient("premium", ClientStatus.Active, PlanStage.Premium, today.AddDays(7)),
            CreateClient("later", ClientStatus.Active, PlanStage.Plus, today.AddDays(10)),
            CreateClient("free", ClientStatus.Active, PlanStage.Free, null));

        var result = await service.PreviewAsync(new NotificationCampaignPreviewRequest(
            NotificationCampaignType.BillingUpcoming));

        Assert.Equal(2, result.EstimatedAudienceCount);
    }

    [Fact]
    public async Task PreviewAsync_WithBillingOverdue_CountsPaidClientsWithPastBillingDate()
    {
        var today = BillingCalendar.Today(DateTimeOffset.UtcNow);
        var service = await CreateServiceAsync(
            CreateClient("overdue", ClientStatus.Active, PlanStage.Plus, today.AddDays(-2)),
            CreateClient("future", ClientStatus.Active, PlanStage.Plus, today.AddDays(2)),
            CreateClient("suspended", ClientStatus.Suspended, PlanStage.Premium, today.AddDays(-4)));

        var result = await service.PreviewAsync(new NotificationCampaignPreviewRequest(
            NotificationCampaignType.BillingOverdue));

        Assert.Equal(1, result.EstimatedAudienceCount);
    }

    [Fact]
    public async Task CreateAsync_WithScheduledAt_PersistsScheduledCampaignWithAudienceEstimate()
    {
        var campaignRepository = new InMemoryNotificationCampaignRepository();
        var service = await CreateServiceAsync(
            campaignRepository,
            CreateClient("free", ClientStatus.Active, PlanStage.Free, null));
        var scheduledAt = DateTimeOffset.UtcNow.AddDays(1);

        var result = await service.CreateAsync(new CreateNotificationCampaignRequest(
            "Free upgrade offer",
            NotificationCampaignType.Promotion,
            PlanStage.Free,
            scheduledAt));

        var campaigns = await campaignRepository.ListAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(NotificationCampaignStatus.Scheduled, result.Value!.Status);
        Assert.Equal(1, result.Value.EstimatedAudienceCount);
        Assert.Single(campaigns);
    }

    [Fact]
    public async Task CampaignResponses_UseSameAudienceForRequestedPlan()
    {
        var today = BillingCalendar.Today(DateTimeOffset.UtcNow);
        var service = await CreateServiceAsync(
            CreateClient("plus", ClientStatus.Active, PlanStage.Plus, today.AddDays(2)),
            CreateClient("premium", ClientStatus.Active, PlanStage.Premium, today.AddDays(2)),
            CreateClient("free-with-legacy-date", ClientStatus.Active, PlanStage.Free, today.AddDays(2)));

        var preview = await service.PreviewAsync(new NotificationCampaignPreviewRequest(
            NotificationCampaignType.BillingUpcoming, PlanStage.Plus));
        var allPaid = await service.PreviewAsync(new NotificationCampaignPreviewRequest(
            NotificationCampaignType.BillingUpcoming));
        var created = await service.CreateAsync(new CreateNotificationCampaignRequest(
            "Plus billing", NotificationCampaignType.BillingUpcoming, PlanStage.Plus));
        var details = await service.GetByIdAsync(created.Value!.Id);
        var listed = Assert.Single(await service.ListAsync());

        Assert.Equal(2, allPaid.EstimatedAudienceCount);
        Assert.Equal(1, preview.EstimatedAudienceCount);
        Assert.Equal(preview.EstimatedAudienceCount, created.Value.EstimatedAudienceCount);
        Assert.Equal(preview.EstimatedAudienceCount, details.Value!.EstimatedAudienceCount);
        Assert.Equal(preview.EstimatedAudienceCount, listed.EstimatedAudienceCount);
    }

    private static Task<NotificationCampaignsService> CreateServiceAsync(params Client[] clients)
    {
        return CreateServiceAsync(new InMemoryNotificationCampaignRepository(), clients);
    }

    private static async Task<NotificationCampaignsService> CreateServiceAsync(
        INotificationCampaignRepository campaigns,
        params Client[] clients)
    {
        var repository = new InMemoryClientRepository(new WriteOnlyProtector());
        foreach (var client in clients)
        {
            await repository.SaveAsync(client);
        }

        return new NotificationCampaignsService(campaigns, repository);
    }

    private static Client CreateClient(
        string name,
        ClientStatus status,
        PlanStage planStage,
        DateOnly? nextBillingAt)
    {
        var now = DateTimeOffset.UtcNow;

        return new Client(
            Guid.NewGuid(),
            name,
            $"{name}@runbase.test",
            status,
            planStage,
            DataSource.Manual,
            nextBillingAt,
            now,
            now);
    }

    private sealed class WriteOnlyProtector : ISensitiveDataProtector
    {
        public ProtectedSensitiveData Protect(string value) => new("fixture-ciphertext", "fixture-lookup");

        public string Unprotect(string cipherText) =>
            throw new InvalidOperationException("Audience counting must not decrypt client data.");

        public string CreateLookupHash(string value) => "fixture-lookup";
    }
}
