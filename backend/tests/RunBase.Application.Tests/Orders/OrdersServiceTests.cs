using RunBase.Application.Clients;
using RunBase.Application.Orders;
using RunBase.Domain;
using RunBase.Domain.Clients;
using RunBase.Domain.Orders;
using RunBase.Domain.Plans;
using RunBase.Infrastructure.Orders;
using RunBase.Infrastructure.Plans;

namespace RunBase.Application.Tests.Orders;

public sealed class OrdersServiceTests
{
    private static readonly Guid CatalogPlanId = Guid.NewGuid();

    [Fact]
    public async Task CreateAsync_WithExistingClient_CreatesOrder()
    {
        var client = CreateClient();
        var service = await CreateServiceAsync(clients: [client]);

        var result = await service.CreateAsync(new CreateOrderRequest(
            client.Id,
            CatalogPlanId,
            OrderStatus.Pending,
            19.90m));

        Assert.True(result.Succeeded);
        Assert.Equal(client.Id, result.Value!.ClientId);
        Assert.Equal(CatalogPlanId, result.Value.PlanId);
        Assert.Equal("Catalog plan", result.Value.PlanName);
        Assert.Equal(19.90m, result.Value.FinalAmount);
        Assert.Equal(OrderStatus.Pending, result.Value.Status);
    }

    [Fact]
    public async Task CreateAsync_WithMissingClient_ReturnsClientNotFound()
    {
        var service = await CreateServiceAsync();

        var result = await service.CreateAsync(new CreateOrderRequest(
            Guid.NewGuid(),
            CatalogPlanId,
            OrderStatus.Pending,
            19.90m));

        Assert.False(result.Succeeded);
        Assert.Equal(OrderError.ClientNotFound, result.Error);
    }

    [Fact]
    public async Task CreateAsync_WithNegativeAmount_ReturnsInvalidAmount()
    {
        var client = CreateClient();
        var service = await CreateServiceAsync(clients: [client]);

        var result = await service.CreateAsync(new CreateOrderRequest(
            client.Id,
            CatalogPlanId,
            OrderStatus.Pending,
            -1));

        Assert.False(result.Succeeded);
        Assert.Equal(OrderError.InvalidAmount, result.Error);
    }

    [Fact]
    public async Task CreateAsync_WithInactivePlan_RejectsTheOrderAndOmitsPlanFromCatalog()
    {
        var client = CreateClient();
        var service = await CreateServiceAsync(clients: [client], planActive: false);

        var result = await service.CreateAsync(
            new CreateOrderRequest(client.Id, CatalogPlanId, OrderStatus.Pending, 19.90m));

        Assert.Equal(OrderError.PlanUnavailable, result.Error);
        Assert.Empty(await service.ListActivePlansAsync());
        Assert.Empty(await service.ListAsync());
    }

    [Theory]
    [InlineData(OrderStatus.Completed)]
    [InlineData(OrderStatus.Cancelled)]
    public async Task ClosedOrders_RejectEditsAndDeletion(OrderStatus status)
    {
        var client = CreateClient();
        var order = CreateOrder(client.Id, status);
        var service = await CreateServiceAsync([order], [client]);

        var edit = await service.UpdateAsync(
            order.Id, new UpdateOrderRequest(client.Id, CatalogPlanId, status, 5m));
        var delete = await service.DeleteAsync(order.Id);

        Assert.Equal(OrderError.ClosedOrder, edit.Error);
        Assert.Equal(OrderError.ClosedOrder, delete.Error);
        Assert.Equal(19.90m, (await service.GetByIdAsync(order.Id)).Value!.FinalAmount);
    }

    [Fact]
    public async Task ConcurrentOrderWrites_RejectTheStaleRevision()
    {
        var orders = new InMemoryOrderRepository();
        var order = CreateOrder(Guid.NewGuid(), OrderStatus.Pending);
        await orders.SaveAsync(order);
        var first = (await orders.GetByIdAsync(order.Id))!;
        var second = (await orders.GetByIdAsync(order.Id))!;
        var originalRevision = first.Revision;
        first.ChangeStatus(OrderStatus.Completed, DateTimeOffset.UtcNow);
        second.ChangeStatus(OrderStatus.Cancelled, DateTimeOffset.UtcNow);

        await orders.SaveAsync(first, expectedRevision: originalRevision);
        await Assert.ThrowsAsync<OrderWriteConflictException>(
            () => orders.SaveAsync(second, expectedRevision: originalRevision));
        Assert.Equal(OrderStatus.Completed, (await orders.GetByIdAsync(order.Id))!.Status);
    }

    [Fact]
    public async Task UpdateStatusAsync_UpdatesOrderStatus()
    {
        var client = CreateClient();
        var order = CreateOrder(client.Id, OrderStatus.Pending);
        var service = await CreateServiceAsync([order], [client]);

        var result = await service.UpdateStatusAsync(
            order.Id,
            new UpdateOrderStatusRequest(OrderStatus.Processing));

        Assert.True(result.Succeeded);
        Assert.Equal(OrderStatus.Processing, result.Value!.Status);
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenOrderIsCompleted_ReturnsInvalidStatusTransition()
    {
        var client = CreateClient();
        var order = CreateOrder(client.Id, OrderStatus.Completed);
        var service = await CreateServiceAsync([order], [client]);

        var result = await service.UpdateStatusAsync(
            order.Id,
            new UpdateOrderStatusRequest(OrderStatus.Cancelled));

        Assert.False(result.Succeeded);
        Assert.Equal(OrderError.InvalidStatusTransition, result.Error);
    }

    [Fact]
    public async Task DeleteAsync_RemovesOrder()
    {
        var client = CreateClient();
        var order = CreateOrder(client.Id, OrderStatus.Pending);
        var service = await CreateServiceAsync([order], [client]);

        var delete = await service.DeleteAsync(order.Id);
        var get = await service.GetByIdAsync(order.Id);

        Assert.True(delete.Succeeded);
        Assert.False(get.Succeeded);
        Assert.Equal(OrderError.NotFound, get.Error);
    }

    private static async Task<OrdersService> CreateServiceAsync(
        IReadOnlyList<Order>? orders = null,
        IReadOnlyList<Client>? clients = null,
        bool planActive = true)
    {
        var now = DateTimeOffset.UtcNow;
        var catalog = new InMemoryPlanRepository();
        await catalog.SaveAsync(new Plan(CatalogPlanId, "Catalog plan", PlanStage.Free, 0m,
            BillingCycle.Monthly, planActive, null, now, now));
        return new OrdersService(
            new FakeOrderRepository(orders ?? []),
            new FakeClientRepository(clients ?? []),
            catalog);
    }

    private static Client CreateClient()
    {
        var now = DateTimeOffset.UtcNow;

        return new Client(
            Guid.NewGuid(),
            "Demo Client",
            "client@demo.runbase.local",
            ClientStatus.Active,
            PlanStage.Free,
            DataSource.Manual,
            null,
            now,
            now);
    }

    private static Order CreateOrder(
        Guid clientId,
        OrderStatus status)
    {
        var now = DateTimeOffset.UtcNow;

        return new Order(
            Guid.NewGuid(),
            clientId,
            PlanStage.Plus,
            status,
            19.90m,
            now,
            now);
    }

    private sealed class FakeOrderRepository : IOrderRepository
    {
        private readonly Dictionary<Guid, Order> _orders;

        public FakeOrderRepository(IReadOnlyList<Order> orders)
        {
            _orders = orders.ToDictionary(order => order.Id);
        }

        public Task<IReadOnlyList<Order>> ListAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Order>>(_orders.Values.ToList());
        }

        public Task<Order?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            _orders.TryGetValue(id, out var order);

            return Task.FromResult(order);
        }

        public Task<bool> HasOrdersAsync(Guid clientId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_orders.Values.Any(order => order.ClientId == clientId));

        public Task SaveAsync(
            Order order,
            CancellationToken cancellationToken = default,
            Guid? expectedRevision = null)
        {
            _orders[order.Id] = order;

            return Task.CompletedTask;
        }

        public Task DeleteAsync(Order order, CancellationToken cancellationToken = default)
        {
            _orders.Remove(order.Id);

            return Task.CompletedTask;
        }
    }

    private sealed class FakeClientRepository : IClientRepository
    {
        private readonly Dictionary<Guid, Client> _clients;

        public FakeClientRepository(IReadOnlyList<Client> clients)
        {
            _clients = clients.ToDictionary(client => client.Id);
        }

        public Task<IReadOnlyList<Client>> ListAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Client>>(_clients.Values.ToList());
        }

        public Task<Client?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            _clients.TryGetValue(id, out var client);

            return Task.FromResult(client);
        }

        public Task<bool> EmailExistsAsync(
            string email,
            Guid? exceptClientId = null,
            CancellationToken cancellationToken = default)
        {
            var exists = _clients.Values.Any(client =>
                client.Id != exceptClientId &&
                string.Equals(client.Email, email, StringComparison.OrdinalIgnoreCase));

            return Task.FromResult(exists);
        }

        public Task SaveAsync(Client client, CancellationToken cancellationToken = default)
        {
            _clients[client.Id] = client;

            return Task.CompletedTask;
        }

        public Task DeleteAsync(Client client, CancellationToken cancellationToken = default)
        {
            _clients.Remove(client.Id);

            return Task.CompletedTask;
        }
    }
}
