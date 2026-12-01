namespace RunBase.Application.Auth;

public interface IRefreshTokenRepository
{
    Task SaveAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task<bool> TryRotateAsync(
        RefreshToken currentToken,
        RefreshToken nextToken,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken = default);

    Task<bool> TryRevokeAsync(
        RefreshToken refreshToken,
        DateTimeOffset revokedAtUtc,
        CancellationToken cancellationToken = default);
}
