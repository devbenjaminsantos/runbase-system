namespace RunBase.Domain.Users;

public sealed class User
{
    public User(
        Guid id,
        string name,
        string email,
        string passwordHash,
        UserRole role,
        UserStatus status,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        Guid sessionVersion = default)
    {
        Id = id;
        Name = name;
        Email = email.Trim();
        PasswordHash = passwordHash;
        Role = role;
        Status = status;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        SessionVersion = sessionVersion;
    }

    public Guid Id { get; }

    public string Name { get; private set; }

    public string Email { get; private set; }

    public string PasswordHash { get; private set; }

    public UserRole Role { get; private set; }

    public UserStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid SessionVersion { get; private set; }

    public bool CanAuthenticate => Status == UserStatus.Active;

    public void Update(
        string name,
        string email,
        UserRole role,
        UserStatus status,
        DateTimeOffset updatedAt)
    {
        if (Role != role || Status != status)
        {
            SessionVersion = Guid.NewGuid();
        }

        Name = name;
        Email = email.Trim();
        Role = role;
        Status = status;
        UpdatedAt = updatedAt;
    }
}
