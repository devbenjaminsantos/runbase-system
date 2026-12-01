using RunBase.Domain;
using RunBase.Domain.Clients;
using RunBase.Domain.Plans;

namespace RunBase.Application.Clients;

public sealed record ClientResponse(
    Guid Id,
    string Name,
    string MaskedEmail,
    ClientStatus Status,
    PlanStage PlanStage,
    DataSource DataSource,
    DateOnly? NextBillingAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
