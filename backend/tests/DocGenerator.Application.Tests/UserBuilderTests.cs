using DocGenerator.Domain.Enums;
using DocGenerator.TestSupport.Builders;

namespace DocGenerator.Application.Tests;

/// <summary>
/// `P1-03b` — builder المستخدم: افتراضيات حتمية وتعديلات صريحة.
/// </summary>
public class UserBuilderTests
{
    [Fact]
    public void Defaults_AreDeterministic()
    {
        var user = UserBuilder.Create().Build();
        var expected = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal("user", user.Username);
        Assert.Equal("مستخدم اختبار", user.FullName);
        Assert.Equal(UserRole.Lawyer, user.Role);
        Assert.Null(user.BranchId);
        Assert.Null(user.SectionId);
        Assert.True(user.IsActive);
        Assert.Equal("test-password-hash", user.PasswordHash);
        Assert.Equal(expected, user.CreatedAt);
        Assert.Equal(expected, user.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, user.CreatedAt.Kind);
    }

    [Fact]
    public void WithMethods_ApplyExplicitValues()
    {
        var user = UserBuilder.Create()
            .WithUsername("head.test")
            .WithFullName("رئيس اختبار")
            .WithEmail("head@example.test")
            .WithRole(UserRole.Head)
            .WithBranch(9)
            .WithSection(4)
            .Active(false)
            .WithPasswordHash("hash-2")
            .WithTokenVersion(3)
            .WithPortalEntry(11)
            .Build();

        Assert.Equal("head.test", user.Username);
        Assert.Equal("رئيس اختبار", user.FullName);
        Assert.Equal("head@example.test", user.Email);
        Assert.Equal(UserRole.Head, user.Role);
        Assert.Equal(9, user.BranchId);
        Assert.Equal(4, user.SectionId);
        Assert.False(user.IsActive);
        Assert.Equal("hash-2", user.PasswordHash);
        Assert.Equal(3, user.TokenVersion);
        Assert.Equal(11, user.PortalEntryId);
    }
}
