using RunBase.Domain.Users;

namespace RunBase.Application.Auth;

public sealed class AuthService : IAuthService
{
    private readonly IUserRepository _users;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ISetupKeyValidator _setupKeyValidator;
    private readonly IAccessTokenService _accessTokenService;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IRefreshTokenRepository _refreshTokens;

    public AuthService(
        IUserRepository users,
        IPasswordHasher passwordHasher,
        ISetupKeyValidator setupKeyValidator,
        IAccessTokenService accessTokenService,
        IRefreshTokenService refreshTokenService,
        IRefreshTokenRepository refreshTokens)
    {
        _users = users;
        _passwordHasher = passwordHasher;
        _setupKeyValidator = setupKeyValidator;
        _accessTokenService = accessTokenService;
        _refreshTokenService = refreshTokenService;
        _refreshTokens = refreshTokens;
    }

    public async Task<InitialSetupStatusResponse> GetInitialSetupStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var setupRequired = await _users.IsInitialSetupRequiredAsync(cancellationToken);

        return new InitialSetupStatusResponse(setupRequired);
    }

    public async Task<AuthResult<AuthTokenResponse>> CreateInitialAccountAsync(
        InitialAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_setupKeyValidator.IsValid(request.SetupKey))
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InvalidSetupKey);
        }

        var now = DateTimeOffset.UtcNow;
        var user = new User(
            Guid.NewGuid(),
            request.Name.Trim(),
            request.Email.Trim(),
            _passwordHasher.Hash(request.Password),
            UserRole.Admin,
            UserStatus.Active,
            now,
            now);

        if (!await _users.TryCreateInitialAdminAsync(user, cancellationToken))
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InitialSetupAlreadyCompleted);
        }

        return AuthResult<AuthTokenResponse>.Success(
            await CreateTokenResponseAsync(user, cancellationToken));
    }

    public async Task<AuthResult<AuthTokenResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _users.GetByEmailAsync(request.Email, cancellationToken);

        if (user is null || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InvalidCredentials);
        }

        if (!user.CanAuthenticate)
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InactiveUser);
        }

        return AuthResult<AuthTokenResponse>.Success(
            await CreateTokenResponseAsync(user, cancellationToken));
    }

    public async Task<AuthResult<AuthTokenResponse>> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        var storedRefreshToken = await _refreshTokens.GetByHashAsync(
            RefreshTokenHash.Compute(request.RefreshToken),
            cancellationToken);

        if (storedRefreshToken is null || !storedRefreshToken.IsActive(DateTimeOffset.UtcNow))
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InvalidRefreshToken);
        }

        var user = await _users.GetByIdAsync(storedRefreshToken.UserId, cancellationToken);

        if (user is null)
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.UserNotFound);
        }

        if (!user.CanAuthenticate)
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InactiveUser);
        }

        if (storedRefreshToken.SessionVersion != user.SessionVersion)
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InvalidRefreshToken);
        }

        var accessToken = _accessTokenService.Create(user);
        var nextRefreshToken = _refreshTokenService.Create(user);
        if (!await _refreshTokens.TryRotateAsync(
            storedRefreshToken,
            nextRefreshToken.StoredToken,
            DateTimeOffset.UtcNow,
            cancellationToken))
        {
            return AuthResult<AuthTokenResponse>.Failure(AuthError.InvalidRefreshToken);
        }

        return AuthResult<AuthTokenResponse>.Success(ToTokenResponse(
            user,
            accessToken,
            nextRefreshToken));
    }

    public async Task<AuthResult<bool>> LogoutAsync(
        LogoutRequest request,
        CancellationToken cancellationToken = default)
    {
        var storedRefreshToken = await _refreshTokens.GetByHashAsync(
            RefreshTokenHash.Compute(request.RefreshToken),
            cancellationToken);

        if (storedRefreshToken is null || !storedRefreshToken.IsActive(DateTimeOffset.UtcNow))
        {
            return AuthResult<bool>.Failure(AuthError.InvalidRefreshToken);
        }

        var revoked = await _refreshTokens.TryRevokeAsync(
            storedRefreshToken,
            DateTimeOffset.UtcNow,
            cancellationToken);

        return revoked
            ? AuthResult<bool>.Success(true)
            : AuthResult<bool>.Failure(AuthError.InvalidRefreshToken);
    }

    public async Task<AuthResult<UserProfileResponse>> GetCurrentUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return AuthResult<UserProfileResponse>.Failure(AuthError.UserNotFound);
        }

        return AuthResult<UserProfileResponse>.Success(ToProfile(user));
    }

    private static UserProfileResponse ToProfile(User user)
    {
        return new UserProfileResponse(
            user.Id,
            user.Name,
            user.Email,
            user.Role,
            user.Status);
    }

    private async Task<AuthTokenResponse> CreateTokenResponseAsync(
        User user,
        CancellationToken cancellationToken)
    {
        var accessToken = _accessTokenService.Create(user);
        var refreshToken = _refreshTokenService.Create(user);
        await _refreshTokens.SaveAsync(refreshToken.StoredToken, cancellationToken);

        return ToTokenResponse(user, accessToken, refreshToken);
    }

    private static AuthTokenResponse ToTokenResponse(
        User user,
        AccessToken accessToken,
        IssuedRefreshToken refreshToken)
    {
        return new AuthTokenResponse(
            accessToken.Value,
            refreshToken.Value,
            accessToken.ExpiresAtUtc,
            ToProfile(user));
    }
}
