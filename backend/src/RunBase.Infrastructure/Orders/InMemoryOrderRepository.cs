using System.Collections.Concurrent;
using RunBase.Application.Orders;
using RunBase.Domain.Orders;

namespace RunBase.Infrastructure.Orders;

public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly ConcurrentDictionary<Guid, Order> _orders = new();

    public Task<IReadOnlyList<Order>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Order>>(_orders.Values.Select(Copy).ToList());

    public Task<Order?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_orders.TryGetValue(id, out var order) ? Copy(order) : null);

    public Task<bool> HasOrdersAsync(Guid clientId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_orders.Values.Any(order => order.ClientId == clientId));

    public Task SaveAsync(
        Order order,
        CancellationToken cancellationToken = default,
        Guid? expectedRevision = null)
    {
        var copy = Copy(order);
        var saved = expectedRevision is null
            ? _orders.TryAdd(order.Id, copy)
            : _orders.TryGetValue(order.Id, out var current) &&
                current.Revision == expectedRevision &&
                _orders.TryUpdate(order.Id, copy, current);
        if (!saved)
        {
            throw new OrderWriteConflictException();
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(Order order, CancellationToken cancellationToken = default)
    {
        if (!_orders.TryGetValue(order.Id, out var current) ||
            current.Revision != order.Revision ||
            !_orders.TryRemove(new KeyValuePair<Guid, Order>(order.Id, current)))
        {
            throw new OrderWriteConflictException();
        }

        return Task.CompletedTask;
    }

    private static Order Copy(Order order) => new(
        order.Id, order.ClientId, order.PlanStage, order.Status, order.FinalAmount,
        order.CreatedAt, order.UpdatedAt, order.PlanId, order.PlanName, order.Revision);
}
