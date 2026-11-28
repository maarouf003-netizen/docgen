using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.TestSupport.Builders;

/// <summary>
/// `P1-03b` — builder حتمي لكيان <see cref="User"/> في الاختبارات: تواريخ ثابتة
/// (2020-01-01 UTC) وحقول صريحة عبر <c>With…</c>.
/// </summary>
public sealed class UserBuilder
{
    public static readonly DateTime FixedCreatedAt = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly User _user = new()
    {
        Username = "user",
        FullName = "مستخدم اختبار",
        PasswordHash = "test-password-hash",
        Role = UserRole.Lawyer,
        IsActive = true,
        CreatedAt = FixedCreatedAt,
        UpdatedAt = FixedCreatedAt,
    };

    public static UserBuilder Create() => new();

    public UserBuilder WithUsername(string username)
    {
        _user.Username = username;
        return this;
    }

    public UserBuilder WithFullName(string fullName)
    {
        _user.FullName = fullName;
        return this;
    }

    public UserBuilder WithEmail(string? email)
    {
        _user.Email = email;
        return this;
    }

    public UserBuilder WithRole(UserRole role)
    {
        _user.Role = role;
        return this;
    }

    public UserBuilder WithBranch(int? branchId)
    {
        _user.BranchId = branchId;
        return this;
    }

    public UserBuilder WithSection(int? sectionId)
    {
        _user.SectionId = sectionId;
        return this;
    }

    public UserBuilder Active(bool isActive = true)
    {
        _user.IsActive = isActive;
        return this;
    }

    public UserBuilder WithPasswordHash(string passwordHash)
    {
        _user.PasswordHash = passwordHash;
        return this;
    }

    public UserBuilder WithTokenVersion(int tokenVersion)
    {
        _user.TokenVersion = tokenVersion;
        return this;
    }

    public UserBuilder WithPortalEntry(int? entryId)
    {
        _user.PortalEntryId = entryId;
        return this;
    }

    public User Build() => _user;
}
