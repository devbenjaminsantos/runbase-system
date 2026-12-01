using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RunBase.Infrastructure;

namespace RunBase.Application.Tests.Security;

public sealed class SensitiveDataProtectionConfigurationTests
{
    private const string PostgreSqlConnection =
        "Host=localhost;Database=runbase_test;Username=runbase_test;Password=runbase-test-only";

    [Theory]
    [InlineData(null)]
    [InlineData("not-base64")]
    [InlineData("dG9vLXNob3J0")]
    public async Task Startup_RejectsMissingOrInvalidKeyForPostgreSql(string? key)
    {
        using var host = CreateHost(PostgreSqlConnection, key);

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains("Security:SensitiveData:Key", error.Message);
    }

    [Fact]
    public async Task Startup_AcceptsConfiguredKeyForPostgreSql()
    {
        using var host = CreateHost(PostgreSqlConnection, Convert.ToBase64String(new byte[32]));

        await host.StartAsync();
        await host.StopAsync();
    }

    [Fact]
    public async Task Startup_AllowsEphemeralKeyForInMemoryPersistence()
    {
        using var host = CreateHost(string.Empty, null);

        await host.StartAsync();
        await host.StopAsync();
    }

    private static IHost CreateHost(string connectionString, string? key)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connectionString,
            ["Security:SensitiveData:Key"] = key
        });
        builder.Services.AddInfrastructure(builder.Configuration);
        return builder.Build();
    }
}
