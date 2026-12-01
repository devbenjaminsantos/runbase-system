namespace RunBase.Infrastructure.Security;

public sealed class SensitiveDataProtectionOptions
{
    public const string SectionName = "Security:SensitiveData";
    internal const int KeySize = 32;

    public string? Key { get; init; }

    internal bool HasValidKey(bool required)
    {
        if (string.IsNullOrWhiteSpace(Key))
        {
            return !required;
        }

        Span<byte> decodedKey = stackalloc byte[KeySize];
        return Convert.TryFromBase64String(Key, decodedKey, out var bytesWritten) && bytesWritten == KeySize;
    }
}
