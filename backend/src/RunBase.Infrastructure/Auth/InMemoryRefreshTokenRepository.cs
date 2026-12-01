using System.Collections.Concurrent;
using RunBase.Application.Auth;

namespace RunBase.Infrastructure.Auth;

public sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly ConcurrentDictionary<string, RefreshToken> _refreshTokens = new();
    private readonly object _writeLock = new();

    public Task SaveAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default)
    {
        lock (_writeLock)
        {
            if (!_refreshTokens.TryAdd(refreshToken.TokenHash, refreshToken))
            {
                throw new InvalidOperationException("The refresh token already exists.");
            }
        }

        return Task.CompletedTask;
    }

    public Task<RefreshToken?> GetByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        _refreshTokens.TryGetValue(tokenHash, out var refreshToken);
        return Task.FromResult(refreshToken);
    }

    public Task<bool> TryRotateAsync(
        RefreshToken currentToken,
        RefreshToken nextToken,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(TryConsume(currentToken, nextToken, revokedAtUtc));
    }

    public Task<bool> TryRevokeAsync(
        RefreshToken refreshToken,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(TryConsume(refreshToken, null, revokedAtUtc));
    }

    private bool TryConsume(
        RefreshToken currentToken,
        RefreshToken? nextToken,
        DateTimeOffset revokedAtUtc)
    {
        lock (_writeLock)
        {
            if (!currentToken.IsActive(revokedAtUtc))
            {
                return false;
            }

            if (nextToken is not null && !_refreshTokens.TryAdd(nextToken.TokenHash, nextToken))
            {
                throw new InvalidOperationException("The refresh token already exists.");
            }

            currentToken.Revoke(revokedAtUtc);
            return true;
        }
    }
}
