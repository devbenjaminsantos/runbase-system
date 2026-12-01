using Microsoft.EntityFrameworkCore;
using Npgsql;
using RunBase.Application.Orders;
using RunBase.Domain.Orders;
using RunBase.Infrastructure.Persistence;

namespace RunBase.Infrastructure.Orders;

public sealed class EfOrderRepository(RunBaseDbContext dbContext) : IOrderRepository
{
    public async Task<IReadOnlyList<Order>> ListAsync(CancellationToken cancellationToken = default) =>
        await dbContext.Orders.AsNoTracking().ToListAsync(cancellationToken);

    public Task<Order?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Orders.FirstOrDefaultAsync(order => order.Id == id, cancellationToken);

    public Task<bool> HasOrdersAsync(Guid clientId, CancellationToken cancellationToken = default) =>
        dbContext.Orders.AnyAsync(order => order.ClientId == clientId, cancellationToken);

    public async Task SaveAsync(
        Order order,
        CancellationToken cancellationToken = default,
        Guid? expectedRevision = null)
    {
        if (expectedRevision is null)
        {
            dbContext.Orders.Add(order);
        }
        else
        {
            dbContext.Entry(order).Property(value => value.Revision).OriginalValue = expectedRevision.Value;
        }

        await PersistAsync(cancellationToken);
    }

    public async Task DeleteAsync(Order order, CancellationToken cancellationToken = default)
    {
        dbContext.Orders.Remove(order);
        await PersistAsync(cancellationToken);
    }

    private async Task PersistAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new OrderWriteConflictException(exception);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            throw new OrderWriteConflictException(exception);
        }
    }
}
