using System.Data;
using Microsoft.EntityFrameworkCore;
using RunBase.Application.Auth;
using RunBase.Domain.Users;
using RunBase.Infrastructure.Persistence;

namespace RunBase.Infrastructure.Auth;

public sealed class EfUserRepository : IUserRepository
{
    private readonly RunBaseDbContext _dbContext;

    public EfUserRepository(RunBaseDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<T> ExecuteWriteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        var executionStrategy = _dbContext.Database.CreateExecutionStrategy();

        return await executionStrategy.ExecuteAsync(async token =>
        {
            _dbContext.ChangeTracker.Clear();
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, token);
            // Privileged user writes are infrequent. Serialize them before checking account invariants.
            await _dbContext.Database.ExecuteSqlAsync(
                $"LOCK TABLE users IN SHARE ROW EXCLUSIVE MODE",
                token);
            var result = await operation(token);
            await transaction.CommitAsync(token);
            return result;
        }, cancellationToken);
    }

    public async Task<bool> IsInitialSetupRequiredAsync(
        CancellationToken cancellationToken = default)
    {
        var hasUsers = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(cancellationToken);
        var hasLegacySeed = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(
                user => user.Id == LegacySeedAdmin.Id &&
                    EF.Property<string>(user, "NormalizedEmail") == LegacySeedAdmin.NormalizedEmail,
                cancellationToken);

        return !hasUsers || hasLegacySeed;
    }

    public async Task<bool> TryCreateInitialAdminAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteWriteAsync(async token =>
        {
            var hasUsers = await _dbContext.Users.AnyAsync(token);
            var legacySeed = await _dbContext.Users.FirstOrDefaultAsync(
                existingUser => existingUser.Id == LegacySeedAdmin.Id &&
                    EF.Property<string>(existingUser, "NormalizedEmail") == LegacySeedAdmin.NormalizedEmail,
                token);

            if (hasUsers && (legacySeed is null || await EmailExistsAsync(user.Email, legacySeed.Id, token)))
            {
                return false;
            }

            if (legacySeed is not null)
            {
                _dbContext.Users.Remove(legacySeed);
                // The initial account may reuse the legacy email. Free it before inserting.
                await _dbContext.SaveChangesAsync(token);
            }

            _dbContext.Users.Add(user);
            await _dbContext.SaveChangesAsync(token);

            return true;
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<User>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Users
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public async Task<User?> GetByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var trimmedEmail = email.Trim();

        return await _dbContext.Users.FirstOrDefaultAsync(
            user => EF.Property<string>(user, "NormalizedEmail") ==
                EF.Functions.Collate(trimmedEmail, "default").ToUpper(),
            cancellationToken);
    }

    public async Task<User?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(
            user => user.Id == id,
            cancellationToken);
    }

    public async Task<bool> EmailExistsAsync(
        string email,
        Guid? exceptUserId = null,
        CancellationToken cancellationToken = default)
    {
        var trimmedEmail = email.Trim();

        return await _dbContext.Users.AnyAsync(
            user =>
                (!exceptUserId.HasValue || user.Id != exceptUserId.Value) &&
                EF.Property<string>(user, "NormalizedEmail") ==
                    EF.Functions.Collate(trimmedEmail, "default").ToUpper(),
            cancellationToken);
    }

    public async Task SaveAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        var isTracked = _dbContext.ChangeTracker
            .Entries<User>()
            .Any(entry => entry.Entity.Id == user.Id);

        if (!isTracked)
        {
            var exists = await _dbContext.Users.AnyAsync(
                existingUser => existingUser.Id == user.Id,
                cancellationToken);

            if (exists)
            {
                _dbContext.Users.Update(user);
            }
            else
            {
                await _dbContext.Users.AddAsync(user, cancellationToken);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        _dbContext.Users.Remove(user);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

}
