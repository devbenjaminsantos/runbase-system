using System.Collections.Concurrent;
using RunBase.Application.Auth;
using RunBase.Domain.Users;

namespace RunBase.Infrastructure.Auth;

public sealed class InMemoryUserRepository : IUserRepository
{
    private readonly ConcurrentDictionary<Guid, User> _users = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public async Task<T> ExecuteWriteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            return await operation(cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public Task<bool> IsInitialSetupRequiredAsync(
        CancellationToken cancellationToken = default)
    {
        var setupRequired = _users.IsEmpty || _users.Values.Any(LegacySeedAdmin.IsLegacySeed);

        return Task.FromResult(setupRequired);
    }

    public Task<bool> TryCreateInitialAdminAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        return ExecuteWriteAsync(writeToken =>
        {
            writeToken.ThrowIfCancellationRequested();
            var existingUsers = _users.Values.ToList();
            var legacySeed = existingUsers.FirstOrDefault(LegacySeedAdmin.IsLegacySeed);

            if (existingUsers.Count != 0 && (legacySeed is null || existingUsers.Any(existingUser =>
                existingUser.Id != legacySeed.Id &&
                string.Equals(existingUser.Email, user.Email, StringComparison.OrdinalIgnoreCase))))
            {
                return Task.FromResult(false);
            }

            if (legacySeed is not null)
            {
                _users.TryRemove(legacySeed.Id, out _);
            }

            _users[user.Id] = Copy(user);

            return Task.FromResult(true);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<User>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<User>>(_users.Values.Select(Copy).ToList());
    }

    public Task<User?> GetByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var trimmedEmail = email.Trim();
        var user = _users.Values.FirstOrDefault(user =>
            string.Equals(user.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(user is null ? null : Copy(user));
    }

    public Task<User?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        _users.TryGetValue(id, out var user);

        return Task.FromResult(user is null ? null : Copy(user));
    }

    public Task<bool> EmailExistsAsync(
        string email,
        Guid? exceptUserId = null,
        CancellationToken cancellationToken = default)
    {
        var trimmedEmail = email.Trim();
        var exists = _users.Values.Any(user =>
            user.Id != exceptUserId &&
            string.Equals(user.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(exists);
    }

    public Task SaveAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        _users[user.Id] = Copy(user);

        return Task.CompletedTask;
    }

    public Task DeleteAsync(
        User user,
        CancellationToken cancellationToken = default)
    {
        _users.TryRemove(user.Id, out _);

        return Task.CompletedTask;
    }

    private static User Copy(User user)
    {
        return new User(
            user.Id,
            user.Name,
            user.Email,
            user.PasswordHash,
            user.Role,
            user.Status,
            user.CreatedAt,
            user.UpdatedAt,
            user.SessionVersion);
    }
}
