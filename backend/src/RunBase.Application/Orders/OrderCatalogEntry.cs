using RunBase.Domain.Plans;

namespace RunBase.Application.Orders;

public sealed record OrderCatalogEntry(Guid Id, string Name, PlanStage Stage, decimal Price);
