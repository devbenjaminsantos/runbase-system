namespace RunBase.Application.Auth;

public sealed record IssuedRefreshToken(string Value, RefreshToken StoredToken);
