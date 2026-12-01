using Microsoft.EntityFrameworkCore;
using Npgsql;
using RunBase.Application.Orders;
using RunBase.Domain.Orders;
using RunBase.Domain.Plans;
using RunBase.Infrastructure.Clients;
using RunBase.Infrastructure.Orders;

namespace RunBase.Application.Tests.Persistence;

[Collection(PostgreSqlCollection.Name)]
public sealed class PostgreSqlOrderIntegrityTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task PostgreSql_RejectsStaleOrderWritesAndDeletingAReferencedClient()
    {
        var now = DateTimeOffset.UtcNow;
        var customerId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        await using (var setup = fixture.CreateContext())
        {
            setup.Clients.Add(new ClientRecord
            {
                Id = customerId,
                Name = "Customer with history",
                EmailCipherText = "fixture",
                EmailLookupHash = customerId.ToString("N"),
                CreatedAt = now,
                UpdatedAt = now
            });
            setup.Orders.Add(new Order(orderId, customerId, PlanStage.Free,
                OrderStatus.Pending, 29.95m, now, now, revision: Guid.NewGuid()));
            await setup.SaveChangesAsync();
        }

        await using var firstContext = fixture.CreateContext();
        await using var secondContext = fixture.CreateContext();
        var firstRepository = new EfOrderRepository(firstContext);
        var secondRepository = new EfOrderRepository(secondContext);
        var first = (await firstRepository.GetByIdAsync(orderId))!;
        var second = (await secondRepository.GetByIdAsync(orderId))!;
        var originalRevision = first.Revision;
        first.ChangeStatus(OrderStatus.Completed, now.AddSeconds(1));
        second.ChangeStatus(OrderStatus.Cancelled, now.AddSeconds(1));
        await firstRepository.SaveAsync(first, expectedRevision: originalRevision);
        await Assert.ThrowsAsync<OrderWriteConflictException>(
            () => secondRepository.SaveAsync(second, expectedRevision: originalRevision));

        await using var deletionContext = fixture.CreateContext();
        var customer = await deletionContext.Clients.SingleAsync(client => client.Id == customerId);
        deletionContext.Clients.Remove(customer);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => deletionContext.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        Assert.Equal(OrderStatus.Completed, await deletionContext.Orders
            .Where(order => order.Id == orderId).Select(order => order.Status).SingleAsync());
    }
}
