using RunBase.Application.Clients;
using RunBase.Application.Plans;
using RunBase.Domain;
using RunBase.Domain.Orders;

namespace RunBase.Application.Orders;

public sealed class OrdersService(
    IOrderRepository orders,
    IClientRepository clients,
    IPlanRepository plans) : IOrdersService
{
    public async Task<IReadOnlyList<OrderCatalogEntry>> ListActivePlansAsync(
        CancellationToken cancellationToken = default)
    {
        var catalog = await plans.ListAsync(cancellationToken);
        return catalog.Where(plan => plan.IsActive)
            .OrderBy(plan => plan.Stage)
            .Select(plan => new OrderCatalogEntry(plan.Id, plan.Name, plan.Stage, plan.Price))
            .ToList();
    }

    public async Task<IReadOnlyList<OrderResponse>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var results = await orders.ListAsync(cancellationToken);
        return results.OrderByDescending(order => order.CreatedAt).Select(ToResponse).ToList();
    }

    public async Task<OrderResult<OrderResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var order = await orders.GetByIdAsync(id, cancellationToken);
        return order is null
            ? OrderResult<OrderResponse>.Failure(OrderError.NotFound)
            : OrderResult<OrderResponse>.Success(ToResponse(order));
    }

    public async Task<OrderResult<OrderResponse>> CreateAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!Money.IsValid(request.FinalAmount))
        {
            return OrderResult<OrderResponse>.Failure(OrderError.InvalidAmount);
        }

        if (await clients.GetByIdAsync(request.ClientId, cancellationToken) is null)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.ClientNotFound);
        }

        var plan = await plans.GetByIdAsync(request.PlanId, cancellationToken);
        if (plan is null || !plan.IsActive)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.PlanUnavailable);
        }

        var now = DateTimeOffset.UtcNow;
        var order = new Order(
            Guid.NewGuid(), request.ClientId, plan.Stage, request.Status, request.FinalAmount,
            now, now, plan.Id, plan.Name, Guid.NewGuid());

        return await SaveAsync(order, null, cancellationToken);
    }

    public async Task<OrderResult<OrderResponse>> UpdateAsync(
        Guid id,
        UpdateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await orders.GetByIdAsync(id, cancellationToken);
        if (order is null)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.NotFound);
        }

        if (order.IsClosed)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.ClosedOrder);
        }

        if (!Money.IsValid(request.FinalAmount))
        {
            return OrderResult<OrderResponse>.Failure(OrderError.InvalidAmount);
        }

        if (await clients.GetByIdAsync(request.ClientId, cancellationToken) is null)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.ClientNotFound);
        }

        var plan = await plans.GetByIdAsync(request.PlanId, cancellationToken);
        if (plan is null || !plan.IsActive)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.PlanUnavailable);
        }

        var revision = order.Revision;
        order.Update(request.ClientId, plan, request.Status, request.FinalAmount, DateTimeOffset.UtcNow);
        return await SaveAsync(order, revision, cancellationToken);
    }

    public async Task<OrderResult<OrderResponse>> UpdateStatusAsync(
        Guid id,
        UpdateOrderStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await orders.GetByIdAsync(id, cancellationToken);
        if (order is null)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.NotFound);
        }

        if (order.Status == request.Status)
        {
            return OrderResult<OrderResponse>.Success(ToResponse(order));
        }

        if (order.IsClosed)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.InvalidStatusTransition);
        }

        var revision = order.Revision;
        order.ChangeStatus(request.Status, DateTimeOffset.UtcNow);
        return await SaveAsync(order, revision, cancellationToken);
    }

    public async Task<OrderResult<bool>> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var order = await orders.GetByIdAsync(id, cancellationToken);
        if (order is null)
        {
            return OrderResult<bool>.Failure(OrderError.NotFound);
        }

        if (order.IsClosed)
        {
            return OrderResult<bool>.Failure(OrderError.ClosedOrder);
        }

        try
        {
            await orders.DeleteAsync(order, cancellationToken);
            return OrderResult<bool>.Success(true);
        }
        catch (OrderWriteConflictException)
        {
            return OrderResult<bool>.Failure(OrderError.ConcurrentChange);
        }
    }

    private async Task<OrderResult<OrderResponse>> SaveAsync(
        Order order,
        Guid? expectedRevision,
        CancellationToken cancellationToken)
    {
        try
        {
            await orders.SaveAsync(order, cancellationToken, expectedRevision);
            return OrderResult<OrderResponse>.Success(ToResponse(order));
        }
        catch (OrderWriteConflictException)
        {
            return OrderResult<OrderResponse>.Failure(OrderError.ConcurrentChange);
        }
    }

    private static OrderResponse ToResponse(Order order) => new(
        order.Id, order.ClientId, order.PlanStage, order.Status, order.FinalAmount,
        order.CreatedAt, order.UpdatedAt, order.PlanId, order.PlanName);
}
