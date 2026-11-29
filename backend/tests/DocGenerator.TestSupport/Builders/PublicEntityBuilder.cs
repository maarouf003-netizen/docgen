using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.TestSupport.Builders;

/// <summary>
/// `P1-03c` — builder حتمي لكيان <see cref="PublicEntity"/>: تاريخ إنشاء ثابت
/// (2020-01-01 UTC) كي لا تتلوّث فترات 2026، وقيم افتراضية مطابقة للكتالوجات.
/// </summary>
public sealed class PublicEntityBuilder
{
    public static readonly DateTime FixedCreatedAt = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly PublicEntity _entity = new()
    {
        GroupId = 1,
        Governorate = "دمشق",
        BranchName = "الجهة الأم",
        IsParentEntity = false,
        CitationFormula = CitationFormulaCatalog.AddToJob,
        Status = EntityStatusCatalog.Final,
        CreatedById = 1,
        CreatedAt = FixedCreatedAt,
        NeedsReview = false,
        IsActive = true,
    };

    public static PublicEntityBuilder Create() => new();

    public PublicEntityBuilder WithId(int id)
    {
        _entity.Id = id;
        return this;
    }

    public PublicEntityBuilder WithGroup(int groupId)
    {
        _entity.GroupId = groupId;
        return this;
    }

    /// <summary>
    /// يربط القيد بهوية أم عبر navigation (بذور الاختبار تضيف القيد إلى `group.Entries`).
    /// يضبط `GroupId` من الهوية نفسها (0 لقيد جديد) بدل افتراضي الباني، فلا يُنشئ
    /// علاقة زائفة بهوية رقم 1 حين تكون الهوية جديدة أو مختلفة.
    /// </summary>
    public PublicEntityBuilder ForGroup(PublicEntityGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        _entity.Group = group;
        _entity.GroupId = group.Id;
        return this;
    }

    /// <summary>يربط منشئ القيد (navigation + المفتاح) — يحفظ سلوك البذور التي تعتمد العلاقة.</summary>
    public PublicEntityBuilder WithCreatedBy(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        _entity.CreatedBy = user;
        _entity.CreatedById = user.Id;
        return this;
    }

    /// <summary>يربط مراجع القيد (navigation + المفتاح) — للبذور التي تختبر علاقة المراجعة.</summary>
    public PublicEntityBuilder WithReviewedBy(User reviewer)
    {
        ArgumentNullException.ThrowIfNull(reviewer);
        _entity.ReviewedBy = reviewer;
        _entity.ReviewedById = reviewer.Id;
        return this;
    }

    public PublicEntityBuilder WithGovernorate(string governorate)
    {
        _entity.Governorate = governorate;
        return this;
    }

    public PublicEntityBuilder WithBranchName(string branchName)
    {
        _entity.BranchName = branchName;
        return this;
    }

    public PublicEntityBuilder Parent(bool isParent = true)
    {
        _entity.IsParentEntity = isParent;
        return this;
    }

    public PublicEntityBuilder WithCoverageLabel(string? coverageLabel)
    {
        _entity.CoverageLabel = coverageLabel;
        return this;
    }

    public PublicEntityBuilder WithCitationFormula(string citationFormula)
    {
        _entity.CitationFormula = citationFormula;
        return this;
    }

    public PublicEntityBuilder WithStatus(string status)
    {
        _entity.Status = status;
        return this;
    }

    public PublicEntityBuilder WithCreatedBy(int userId)
    {
        _entity.CreatedById = userId;
        return this;
    }

    public PublicEntityBuilder CreatedAt(DateTime value)
    {
        _entity.CreatedAt = ToUtc(value);
        return this;
    }

    public PublicEntityBuilder Active(bool isActive = true)
    {
        _entity.IsActive = isActive;
        return this;
    }

    public PublicEntityBuilder NeedsReview(bool needsReview = true, DateTime? reviewedAtUtc = null, int? reviewedById = null)
    {
        _entity.NeedsReview = needsReview;
        _entity.ReviewedAtUtc = reviewedAtUtc is { } reviewed ? ToUtc(reviewed) : null;
        _entity.ReviewedById = reviewedById;
        return this;
    }

    public PublicEntityBuilder WithVersion(long version)
    {
        if (version < 0)
            throw new ArgumentOutOfRangeException(nameof(version), "Version لا يكون سالبًا (CK_PublicEntities_VersionNonNegative).");
        _entity.Version = version;
        return this;
    }

    public PublicEntity Build() => _entity;

    /// <summary>يوحّد الطابع إلى UTC كما يفعل `UtcDateTimeConverter` (Local→UTC، Unspecified تُثبَّت UTC).</summary>
    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
