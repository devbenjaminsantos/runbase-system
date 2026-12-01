using RunBase.Domain.Plans;

namespace RunBase.Domain.Orders;

public sealed class Order
{
    public Order(
        Guid id,
        Guid clientId,
        PlanStage planStage,
        OrderStatus status,
        decimal finalAmount,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        Guid? planId = null,
        string? planName = null,
        Guid revision = default)
    {
        if (finalAmount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(finalAmount), "Order final amount cannot be negative.");
        }

        Id = id;
        ClientId = clientId;
        PlanStage = planStage;
        Status = status;
        FinalAmount = finalAmount;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        PlanId = planId;
        PlanName = planName;
        Revision = revision;
    }

    public Guid Id { get; }

    public Guid ClientId { get; private set; }

    public PlanStage PlanStage { get; private set; }

    public Guid? PlanId { get; private set; }

    public string? PlanName { get; private set; }

    public Guid Revision { get; private set; }

    public OrderStatus Status { get; private set; }

    public decimal FinalAmount { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsClosed => Status is OrderStatus.Completed or OrderStatus.Cancelled;

    public void Update(
        Guid clientId,
        Plan plan,
        OrderStatus status,
        decimal finalAmount,
        DateTimeOffset updatedAt)
    {
        if (IsClosed)
        {
            throw new InvalidOperationException("A closed order cannot be edited.");
        }

        EnsureFinalAmount(finalAmount);

        ClientId = clientId;
        if (PlanId != plan.Id)
        {
            PlanId = plan.Id;
            PlanStage = plan.Stage;
            PlanName = plan.Name;
        }

        Status = status;
        FinalAmount = finalAmount;
        UpdatedAt = updatedAt;
        Revision = Guid.NewGuid();
    }

    public void ChangeStatus(
        OrderStatus status,
        DateTimeOffset updatedAt)
    {
        EnsureStatusTransition(status);

        Status = status;
        UpdatedAt = updatedAt;
        Revision = Guid.NewGuid();
    }

    private static void EnsureFinalAmount(decimal finalAmount)
    {
        if (!Money.IsValid(finalAmount))
        {
            throw new ArgumentException("Order final amount must be within range and use whole cents.", nameof(finalAmount));
        }
    }

    private void EnsureStatusTransition(OrderStatus nextStatus)
    {
        if (IsClosed && nextStatus != Status)
        {
            throw new InvalidOperationException("Completed or cancelled orders cannot change status.");
        }
    }
}
