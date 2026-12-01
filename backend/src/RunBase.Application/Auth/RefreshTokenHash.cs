using System.Security.Cryptography;
using System.Text;

namespace RunBase.Application.Auth;

public static class RefreshTokenHash
{
    public static string Compute(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
