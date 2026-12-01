using Microsoft.EntityFrameworkCore;
using Npgsql;
using RunBase.Application.Users;
using RunBase.Domain.Users;
using RunBase.Infrastructure.Auth;

namespace RunBase.Application.Tests.Persistence;

[Collection(PostgreSqlCollection.Name)]
public sealed class PostgreSqlUserIntegrityTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task ConcurrentDemotionAndDeletion_KeepAnActiveAdministrator()
    {
        await using var initialContext = fixture.CreateContext();
        var firstAdmin = CreateUser($"admin-a-{Guid.NewGuid():N}@runbase.local", UserRole.Admin);
        var secondAdmin = CreateUser($"admin-b-{Guid.NewGuid():N}@runbase.local", UserRole.Admin);
        initialContext.Users.AddRange(firstAdmin, secondAdmin);
        await initialContext.SaveChangesAsync();

        try
        {
            await using var firstContext = fixture.CreateContext();
            await using var secondContext = fixture.CreateContext();
            var firstService = new UsersService(new EfUserRepository(firstContext), new Pbkdf2PasswordHasher());
            var secondService = new UsersService(new EfUserRepository(secondContext), new Pbkdf2PasswordHasher());

            var demotion = firstService.UpdateAsync(firstAdmin.Id, new UpdateUserRequest(
                firstAdmin.Name, firstAdmin.Email, UserRole.Viewer, UserStatus.Active));
            var deletion = secondService.DeleteAsync(secondAdmin.Id);
            await Task.WhenAll(demotion, deletion);

            Assert.Equal(
                new[] { UserError.None, UserError.LastActiveAdminRequired }.Order(),
                new[] { (await demotion).Error, (await deletion).Error }.Order());
            var adminCount = await initialContext.Users.CountAsync(user =>
                (user.Id == firstAdmin.Id || user.Id == secondAdmin.Id) &&
                user.Role == UserRole.Admin && user.Status == UserStatus.Active);
            Assert.Equal(1, adminCount);
        }
        finally
        {
            await initialContext.Users.Where(user => user.Id == firstAdmin.Id || user.Id == secondAdmin.Id)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task NormalizedEmails_AreUsedForLookupAndEnforcedByTheDatabase()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var user = CreateUser($"User-{suffix}@runbase.local", UserRole.Viewer);
        await using var context = fixture.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        context.Users.Add(user);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var repository = new EfUserRepository(context);
        var variant = $"  user-{suffix}@RUNBASE.LOCAL  ";
        Assert.Equal(user.Id, (await repository.GetByEmailAsync(variant))?.Id);
        Assert.True(await repository.EmailExistsAsync(variant));
        context.Users.Add(CreateUser(variant, UserRole.Viewer));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresException.SqlState);
        Assert.Equal("IX_users_NormalizedEmail", postgresException.ConstraintName);
    }

    private static User CreateUser(string email, UserRole role)
    {
        var now = DateTimeOffset.UtcNow;
        return new User(Guid.NewGuid(), "Test user", email, "test-hash", role, UserStatus.Active, now, now);
    }
}
