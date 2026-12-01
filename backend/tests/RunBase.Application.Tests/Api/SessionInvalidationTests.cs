using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using RunBase.Application.Auth;
using RunBase.Application.Users;
using RunBase.Domain.Users;

namespace RunBase.Application.Tests.Api;

public sealed class SessionInvalidationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    [Fact]
    public async Task Reactivation_RequiresNewAuthentication()
    {
        await using var factory = InMemoryApiFactory.Create();
        using var adminClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();
        var setup = await adminClient.PostAsJsonAsync("/api/auth/setup", new InitialAccountRequest(
            "Initial administrator",
            "initial-admin@runbase.local",
            "Admin123!Secure",
            "runbase-development-setup-key-change-before-production"), JsonOptions);
        var admin = await ReadAsync<AuthTokenResponse>(setup);
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);

        const string email = "member@runbase.local";
        const string password = "Member123!Secure";
        var created = await adminClient.PostAsJsonAsync("/api/users", new CreateUserRequest(
            "Test member", email, password, UserRole.Support, UserStatus.Active), JsonOptions);
        var member = await ReadAsync<UserResponse>(created);
        var initialLogin = await memberClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        var initialSession = await ReadAsync<AuthTokenResponse>(initialLogin);
        memberClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", initialSession.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await memberClient.GetAsync("/api/auth/me")).StatusCode);

        foreach (var status in new[] { UserStatus.Inactive, UserStatus.Active })
        {
            var updated = await adminClient.PutAsJsonAsync($"/api/users/{member.Id}", new UpdateUserRequest(
                member.Name, member.Email, member.Role, status), JsonOptions);
            updated.EnsureSuccessStatusCode();
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync("/api/auth/me")).StatusCode);
        memberClient.DefaultRequestHeaders.Authorization = null;
        var staleRefresh = await memberClient.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(
            initialSession.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, staleRefresh.StatusCode);

        var login = await memberClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        var newSession = await ReadAsync<AuthTokenResponse>(login);
        memberClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newSession.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await memberClient.GetAsync("/api/auth/me")).StatusCode);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<T>(JsonOptions);
        Assert.NotNull(result);
        return result;
    }
}
