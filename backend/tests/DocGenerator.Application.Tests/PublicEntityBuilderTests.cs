using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.TestSupport.Builders;

namespace DocGenerator.Application.Tests;

/// <summary>
/// `P1-03c` — builder الجهة العامة: افتراضيات حتمية، تعديلات صريحة، وثبات التاريخ.
/// </summary>
public class PublicEntityBuilderTests
{
    [Fact]
    public void Defaults_AreDeterministic()
    {
        var entity = PublicEntityBuilder.Create().Build();
        var expected = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal(1, entity.GroupId);
        Assert.Equal("دمشق", entity.Governorate);
        Assert.Equal("الجهة الأم", entity.BranchName);
        Assert.False(entity.IsParentEntity);
        Assert.Null(entity.CoverageLabel);
        Assert.Equal(CitationFormulaCatalog.AddToJob, entity.CitationFormula);
        Assert.Equal(EntityStatusCatalog.Final, entity.Status);
        Assert.Equal(1, entity.CreatedById);
        Assert.Equal(expected, entity.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, entity.CreatedAt.Kind);
        Assert.False(entity.NeedsReview);
        Assert.Null(entity.ReviewedAtUtc);
        Assert.Null(entity.ReviewedById);
        Assert.True(entity.IsActive);
        Assert.Equal(0, entity.Version);
    }

    [Fact]
    public void WithMethods_ApplyExplicitValues()
    {
        var reviewedAt = new DateTime(2026, 8, 1, 9, 0, 0, DateTimeKind.Utc);
        var entity = PublicEntityBuilder.Create()
            .WithGroup(7)
            .WithGovernorate("حلب")
            .WithBranchName("مديرية حلب")
            .Parent()
            .WithCoverageLabel("الشمال")
            .WithCitationFormula(CitationFormulaCatalog.AddToPosition)
            .WithStatus(EntityStatusCatalog.Pending)
            .WithCreatedBy(12)
            .CreatedAt(new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc))
            .Active(false)
            .NeedsReview(reviewedAtUtc: reviewedAt, reviewedById: 3)
            .WithVersion(5)
            .Build();

        Assert.Equal(7, entity.GroupId);
        Assert.Equal("حلب", entity.Governorate);
        Assert.Equal("مديرية حلب", entity.BranchName);
        Assert.True(entity.IsParentEntity);
        Assert.Equal("الشمال", entity.CoverageLabel);
        Assert.Equal(CitationFormulaCatalog.AddToPosition, entity.CitationFormula);
        Assert.Equal(EntityStatusCatalog.Pending, entity.Status);
        Assert.Equal(12, entity.CreatedById);
        Assert.Equal(new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), entity.CreatedAt);
        Assert.False(entity.IsActive);
        Assert.True(entity.NeedsReview);
        Assert.Equal(reviewedAt, entity.ReviewedAtUtc);
        Assert.Equal(3, entity.ReviewedById);
        Assert.Equal(5, entity.Version);
    }

    [Fact]
    public void CreatedAt_ConvertsLocalAndSpecifiesUnspecifiedAsUtc()
    {
        var local = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Local);
        var utc = new DateTime(2026, 8, 1, 9, 0, 0, DateTimeKind.Utc);
        var unspecified = new DateTime(2026, 8, 1, 9, 0, 0, DateTimeKind.Unspecified);

        var fromLocal = PublicEntityBuilder.Create().CreatedAt(local).Build().CreatedAt;
        Assert.Equal(DateTimeKind.Utc, fromLocal.Kind);
        // لا تعتمد على إزاحة توقيت المضيف: القيمة المتوقعة هي نفس تحويل .NET نفسه.
        Assert.Equal(local.ToUniversalTime(), fromLocal);
        var fromUtc = PublicEntityBuilder.Create().CreatedAt(utc).Build().CreatedAt;
        Assert.Equal(utc, fromUtc);
        Assert.Equal(DateTimeKind.Utc, fromUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, PublicEntityBuilder.Create().CreatedAt(unspecified).Build().CreatedAt.Kind);
        Assert.Equal(unspecified.Ticks, PublicEntityBuilder.Create().CreatedAt(unspecified).Build().CreatedAt.Ticks);
    }

    [Fact]
    public void NeedsReview_NormalizesReviewedAtToUtc()
    {
        var local = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Local);
        var unspecified = new DateTime(2026, 8, 1, 9, 0, 0, DateTimeKind.Unspecified);

        var reviewed = PublicEntityBuilder.Create()
            .NeedsReview(reviewedAtUtc: local, reviewedById: 3)
            .Build();
        Assert.Equal(local.ToUniversalTime(), reviewed.ReviewedAtUtc);
        Assert.Equal(DateTimeKind.Utc, reviewed.ReviewedAtUtc!.Value.Kind);

        var unspecifiedReviewed = PublicEntityBuilder.Create()
            .NeedsReview(reviewedAtUtc: unspecified)
            .Build();
        Assert.Equal(DateTimeKind.Utc, unspecifiedReviewed.ReviewedAtUtc!.Value.Kind);
        Assert.Equal(unspecified.Ticks, unspecifiedReviewed.ReviewedAtUtc.Value.Ticks);
    }

    [Fact]
    public void WithVersion_RejectsNegativeValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PublicEntityBuilder.Create().WithVersion(-1));
    }

    [Fact]
    public void ForGroup_UsesGroupKeyInsteadOfBuilderDefault()
    {
        var newGroup = new PublicEntityGroup { CanonicalName = "جهة جديدة", EntityType = PublicEntityTypeCatalog.Ministry };
        var existingGroup = new PublicEntityGroup { Id = 9, CanonicalName = "جهة قائمة", EntityType = PublicEntityTypeCatalog.Directorate };

        var forNew = PublicEntityBuilder.Create().ForGroup(newGroup).Build();
        var forExisting = PublicEntityBuilder.Create().ForGroup(existingGroup).Build();

        // لا علاقة زائفة بهوية رقم 1 حين تكون الهوية جديدة/مختلفة.
        Assert.Equal(0, forNew.GroupId);
        Assert.Same(newGroup, forNew.Group);
        Assert.Equal(9, forExisting.GroupId);
        Assert.Same(existingGroup, forExisting.Group);
    }

    [Fact]
    public void CreatedByAndReviewedBy_LinkNavigationAndKey()
    {
        var creator = new User { Id = 4, Username = "creator", FullName = "منشئ", PasswordHash = "x" };
        var reviewer = new User { Id = 5, Username = "reviewer", FullName = "مراجع", PasswordHash = "x" };

        var entity = PublicEntityBuilder.Create()
            .WithCreatedBy(creator)
            .WithReviewedBy(reviewer)
            .WithId(77)
            .Build();

        Assert.Same(creator, entity.CreatedBy);
        Assert.Equal(4, entity.CreatedById);
        Assert.Same(reviewer, entity.ReviewedBy);
        Assert.Equal(5, entity.ReviewedById);
        Assert.Equal(77, entity.Id);
    }

    [Fact]
    public void ForGroup_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => PublicEntityBuilder.Create().ForGroup(null!));
        Assert.Throws<ArgumentNullException>(() => PublicEntityBuilder.Create().WithCreatedBy((User)null!));
        Assert.Throws<ArgumentNullException>(() => PublicEntityBuilder.Create().WithReviewedBy(null!));
    }
}
