using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using RunBase.Application.Auth;
using RunBase.Domain.Users;

namespace RunBase.Infrastructure.Auth;

public sealed class RandomRefreshTokenService : IRefreshTokenService
{
    private readonly JwtOptions _options;

    public RandomRefreshTokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
    }

    public IssuedRefreshToken Create(User user)
    {
        var now = DateTimeOffset.UtcNow;
        var value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        var storedToken = new RefreshToken(
            RefreshTokenHash.Compute(value),
            user.Id,
            now.AddDays(_options.RefreshTokenDays),
            now,
            sessionVersion: user.SessionVersion);
        return new IssuedRefreshToken(value, storedToken);
    }
}
