using Microsoft.EntityFrameworkCore;
using Npgsql;
using RunBase.Application.Auth;
using RunBase.Infrastructure.Auth;
using RunBase.Infrastructure.Persistence;

namespace RunBase.Application.Tests.Persistence;

[Collection(PostgreSqlCollection.Name)]
public sealed class PostgreSqlRefreshTokenTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task HashMigration_ConvertsExistingRefreshTokens()
    {
        var schema = $"refresh_migration_{Guid.NewGuid():N}";
        await using var administrativeConnection = new NpgsqlConnection(fixture.ConnectionString);
        await administrativeConnection.OpenAsync();
        await using var createSchema = new NpgsqlCommand($"CREATE SCHEMA {schema}", administrativeConnection);
        await createSchema.ExecuteNonQueryAsync();

        try
        {
            var connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
            {
                SearchPath = schema
            };
            var options = new DbContextOptionsBuilder<RunBaseDbContext>()
                .UseNpgsql(connectionString.ConnectionString)
                .Options;
            await using var context = new RunBaseDbContext(options);
            await context.Database.MigrateAsync("20260821173355_AddOrganizations");

            const string legacyToken = "test-legacy-refresh-token";
            var userId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            await context.Database.ExecuteSqlAsync($"""
                INSERT INTO refresh_tokens ("Value", "UserId", "ExpiresAtUtc", "CreatedAtUtc")
                VALUES ({legacyToken}, {userId}, {now.AddDays(7)}, {now});
                """);
            await context.Database.MigrateAsync("20261201000100_HashRefreshTokens");

            var digest = await context.Database.SqlQuery<string>($"""
                SELECT "TokenHash" AS "Value" FROM refresh_tokens WHERE "UserId" = {userId}
                """).SingleAsync();
            Assert.Equal(RefreshTokenHash.Compute(legacyToken), digest);
        }
        finally
        {
            await using var dropSchema = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", administrativeConnection);
            await dropSchema.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task RotateAsync_WithTwoReaders_ConsumesTokenExactlyOnce()
    {
        await using var firstContext = fixture.CreateContext();
        await using var secondContext = fixture.CreateContext();
        var firstRepository = new EfRefreshTokenRepository(firstContext);
        var secondRepository = new EfRefreshTokenRepository(secondContext);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var original = CreateToken(userId, now);
        await firstRepository.SaveAsync(original);
        firstContext.ChangeTracker.Clear();

        try
        {
            var firstRead = await firstRepository.GetByHashAsync(original.TokenHash);
            var secondRead = await secondRepository.GetByHashAsync(original.TokenHash);
            Assert.NotNull(firstRead);
            Assert.NotNull(secondRead);

            var replacement = CreateToken(userId, now);
            var competingReplacement = CreateToken(userId, now);
            Assert.True(await firstRepository.TryRotateAsync(firstRead, replacement, now));
            Assert.False(await secondRepository.TryRotateAsync(secondRead, competingReplacement, now));

            await using var verifiedContext = fixture.CreateContext();
            var verified = new EfRefreshTokenRepository(verifiedContext);
            Assert.False((await verified.GetByHashAsync(original.TokenHash))!.IsActive(now));
            Assert.NotNull(await verified.GetByHashAsync(replacement.TokenHash));
            Assert.Null(await verified.GetByHashAsync(competingReplacement.TokenHash));
        }
        finally
        {
            await firstContext.RefreshTokens.Where(token => token.UserId == userId).ExecuteDeleteAsync();
        }
    }

    private static RefreshToken CreateToken(Guid userId, DateTimeOffset now)
    {
        return new RefreshToken(
            RefreshTokenHash.Compute(Guid.NewGuid().ToString()), userId, now.AddDays(7), now);
    }
}
