using System.ComponentModel.DataAnnotations;
using RunBase.Domain.Plans;

namespace RunBase.Application.Plans;

public sealed record UpdatePlanRequest(
    [property: Required]
    [property: StringLength(120, MinimumLength = 2)]
    string Name,
    PlanStage Stage,
    [property: Range(typeof(decimal), "0", "1000000")]
    decimal Price,
    BillingCycle BillingCycle,
    bool IsActive,
    DateOnly? NextBillingAt);
