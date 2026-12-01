using RunBase.Domain.Users;

namespace RunBase.Application.Auth;

public interface IRefreshTokenService
{
    IssuedRefreshToken Create(User user);
}
