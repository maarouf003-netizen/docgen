using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;

namespace DocGenerator.Application.Tests;

/// <summary>
/// انحدار إزالة القراءات المكرّرة: إسقاط <see cref="DocumentRepository.GetSourceDelegationIdAsync"/>
/// الرخيص يعيد عمود المصدر وحده (قيمة لملف «مناب» و<see langword="null"/> لملف «منيب» بلا مصدر)
/// ويحترم فلتر الحذف المنطقي، بلا شجرة <c>Include</c> كاملة.
/// </summary>
public sealed class DocumentSourceDelegationIdTests : PostgresDbTest
{
    private readonly DocumentRepository _repository;

    public DocumentSourceDelegationIdTests()
    {
        _repository = new DocumentRepository(_db);
    }

    [PostgresFact]
    public async Task GetSourceDelegationId_ReturnsDelegationId_ForMirrorDocument()
    {
        var (_, mirror, delegation) = await SeedMirrorAsync();

        var result = await _repository.GetSourceDelegationIdAsync(mirror.Id);

        Assert.Equal(delegation.Id, result);
    }

    [PostgresFact]
    public async Task GetSourceDelegationId_ReturnsNull_ForSourceDocumentWithoutSourceDelegation()
    {
        var (source, _, _) = await SeedMirrorAsync();

        var result = await _repository.GetSourceDelegationIdAsync(source.Id);

        Assert.Null(result);
    }

    [PostgresFact]
    public async Task GetSourceDelegationId_ReturnsNull_ForMissingAndSoftDeletedDocuments()
    {
        var (source, mirror, _) = await SeedMirrorAsync();
        mirror.IsDeleted = true;
        await _db.SaveChangesAsync();

        Assert.Null(await _repository.GetSourceDelegationIdAsync(mirror.Id));
        Assert.Null(await _repository.GetSourceDelegationIdAsync(source.Id + 9999));
    }

    private async Task<(Document Source, Document Mirror, DocumentDelegation Delegation)> SeedMirrorAsync()
    {
        var branch = new Branch
        {
            Name = $"فرع-{Guid.NewGuid():N}"[..20],
            Code = $"SD{Guid.NewGuid():N}"[..10],
        };
        _db.Branches.Add(branch);
        await _db.SaveChangesAsync();

        var user = new User
        {
            Username = $"srcdeleg_{Guid.NewGuid():N}"[..20],
            FullName = "فاحص مصدر الإنابة",
            Role = UserRole.Head,
            BranchId = branch.Id,
            PasswordHash = "x",
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var source = new Document
        {
            BranchId = branch.Id,
            CreatedById = user.Id,
            BorrowerName = "مدين المصدر",
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
        };
        var mirror = new Document
        {
            BranchId = branch.Id,
            CreatedById = user.Id,
            BorrowerName = "مدين المناب",
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
        };
        _db.Documents.AddRange(source, mirror);
        await _db.SaveChangesAsync();

        var delegation = new DocumentDelegation
        {
            SourceDocumentId = source.Id,
            DelegatedCourt = "دائرة منابة",
            Status = DelegationStatusCatalog.Registered,
            CreatedById = user.Id,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        _db.DocumentDelegations.Add(delegation);
        await _db.SaveChangesAsync();

        mirror.SourceDelegationId = delegation.Id;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        return (source, mirror, delegation);
    }
}
