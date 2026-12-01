using Microsoft.EntityFrameworkCore;
using RunBase.Application.Auth;
using RunBase.Infrastructure.Persistence;

namespace RunBase.Infrastructure.Auth;

public sealed class EfRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly RunBaseDbContext _dbContext;

    public EfRefreshTokenRepository(RunBaseDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task SaveAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default)
    {
        _dbContext.RefreshTokens.Add(refreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<RefreshToken?> GetByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.RefreshTokens.SingleOrDefaultAsync(
            refreshToken => refreshToken.TokenHash == tokenHash,
            cancellationToken);
    }

    public Task<bool> TryRotateAsync(
        RefreshToken currentToken,
        RefreshToken nextToken,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken = default)
    {
        return TryConsumeAsync(currentToken, nextToken, revokedAtUtc, cancellationToken);
    }

    public Task<bool> TryRevokeAsync(
        RefreshToken refreshToken,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken = default)
    {
        return TryConsumeAsync(refreshToken, null, revokedAtUtc, cancellationToken);
    }

    private async Task<bool> TryConsumeAsync(
        RefreshToken currentToken,
        RefreshToken? nextToken,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken)
    {
        if (!currentToken.IsActive(revokedAtUtc))
        {
            return false;
        }

        currentToken.Revoke(revokedAtUtc);
        if (nextToken is not null)
        {
            _dbContext.RefreshTokens.Add(nextToken);
        }

        try
        {
            // Revocation and insertion share the SaveChanges transaction. EF checks the original
            // RevokedAtUtc value to detect sessions consumed by a competing request.
            await _dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.Entry(currentToken).State = EntityState.Detached;
            if (nextToken is not null)
            {
                _dbContext.Entry(nextToken).State = EntityState.Detached;
            }

            return false;
        }
    }
}
