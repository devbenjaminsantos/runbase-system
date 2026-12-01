using RunBase.Domain.Notifications;
using RunBase.Domain.Plans;

namespace RunBase.Application.Notifications;

public sealed class NotificationCampaignsService(
    INotificationCampaignRepository campaigns,
    INotificationAudienceReader audienceReader) : INotificationCampaignsService
{
    public async Task<IReadOnlyList<NotificationCampaignResponse>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var allCampaigns = await campaigns.ListAsync(cancellationToken);
        if (allCampaigns.Count == 0)
        {
            return [];
        }

        var audience = await audienceReader.ReadAsync(BillingCalendar.Today(DateTimeOffset.UtcNow), cancellationToken);
        return allCampaigns
            .OrderByDescending(campaign => campaign.CreatedAt)
            .Select(campaign => ToResponse(campaign, audience))
            .ToList();
    }

    public async Task<NotificationCampaignResult<NotificationCampaignResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var campaign = await campaigns.GetByIdAsync(id, cancellationToken);

        if (campaign is null)
        {
            return NotificationCampaignResult<NotificationCampaignResponse>.Failure(
                NotificationCampaignError.NotFound);
        }

        var audience = await audienceReader.ReadAsync(BillingCalendar.Today(DateTimeOffset.UtcNow), cancellationToken);
        return NotificationCampaignResult<NotificationCampaignResponse>.Success(
            ToResponse(campaign, audience));
    }

    public async Task<NotificationCampaignPreviewResponse> PreviewAsync(
        NotificationCampaignPreviewRequest request,
        CancellationToken cancellationToken = default)
    {
        var audience = await audienceReader.ReadAsync(BillingCalendar.Today(DateTimeOffset.UtcNow), cancellationToken);

        return new NotificationCampaignPreviewResponse(
            request.Type,
            request.TargetPlanStage,
            CountAudience(audience, request.Type, request.TargetPlanStage));
    }

    public async Task<NotificationCampaignResult<NotificationCampaignResponse>> CreateAsync(
        CreateNotificationCampaignRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        if (request.ScheduledAt is { } scheduled && scheduled <= now)
        {
            return NotificationCampaignResult<NotificationCampaignResponse>.Failure(
                NotificationCampaignError.ScheduledTimeMustBeFuture);
        }

        var campaign = new NotificationCampaign(
            Guid.NewGuid(),
            request.Name,
            request.Type,
            request.ScheduledAt is null ? NotificationCampaignStatus.Draft : NotificationCampaignStatus.Scheduled,
            request.TargetPlanStage,
            request.ScheduledAt?.ToUniversalTime(),
            now,
            now);

        var audience = await audienceReader.ReadAsync(BillingCalendar.Today(now), cancellationToken);
        await campaigns.SaveAsync(campaign, cancellationToken);

        return NotificationCampaignResult<NotificationCampaignResponse>.Success(
            ToResponse(campaign, audience));
    }

    private static NotificationCampaignResponse ToResponse(
        NotificationCampaign campaign,
        IReadOnlyList<NotificationAudienceCounts> audience)
    {
        return new NotificationCampaignResponse(
            campaign.Id,
            campaign.Name,
            campaign.Type,
            campaign.Status,
            campaign.TargetPlanStage,
            CountAudience(audience, campaign.Type, campaign.TargetPlanStage),
            campaign.ScheduledAt,
            campaign.CreatedAt,
            campaign.UpdatedAt);
    }

    private static int CountAudience(
        IReadOnlyList<NotificationAudienceCounts> audience,
        NotificationCampaignType type,
        PlanStage? targetPlanStage)
    {
        return audience
            .Where(counts => targetPlanStage is null || counts.Stage == targetPlanStage)
            .Sum(counts => type switch
            {
                NotificationCampaignType.Promotion when counts.Stage is PlanStage.Trial or PlanStage.Free =>
                    counts.ActiveClients,
                NotificationCampaignType.BillingUpcoming when Plan.RequiresBillingDate(counts.Stage) =>
                    counts.UpcomingDueDates,
                NotificationCampaignType.BillingOverdue when Plan.RequiresBillingDate(counts.Stage) =>
                    counts.OverdueDates,
                _ => 0
            });
    }
}
