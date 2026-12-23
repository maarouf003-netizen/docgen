using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Documents;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>
/// W8b-F3 (تكامل): الإنشاء عبر الخدمة بقيمة «عادي» تحمل فراغ Unicode يجب أن يُخزَّن مطبَّعًا
/// («عادي»)، وبهذا تُصنَّف عاديًا في لوحة الإحصاءات (مسار SQL) بدل أن تُخزَّن خامًا فيتباعد
/// تصنيف المبلغ بين SQL و C#.
/// </summary>
public class ContractTypeNormalizationPostgresTests : PostgresDbTest
{
    private readonly ICommandHandler<CreateDocumentCommand, DocumentResponse> _create;
    private readonly IQueryHandler<GetDocumentQuery, DocumentResponse?> _read;
    private readonly FakeAuditLogger _audit = new();

    public ContractTypeNormalizationPostgresTests()
    {
        _db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" });
        _db.Users.Add(new User
        {
            Username = "lawyer1",
            FullName = "محامي أول",
            Role = UserRole.Lawyer,
            BranchId = 1,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        _db.SaveChanges();

        var factory = DocumentServiceFactory.Create(_db, _audit);
        _create = factory.CreateDocument;
        _read = factory.Reads.GetDocument;
    }

    private static DocumentUpsertRequest Sample(string selector) => new()
    {
        GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
        BorrowerName = "أحمد",
        BorrowerFather = "خالد",
        BorrowerFamily = "الخطيب",
        AmountNumeric = 1000,
        InclusionAmountNumeric = 1500,
        Currency = "ليرة سورية",
        FileNumber = "520",
        FileYear = "2024",
        FileRegistrationDate = "1/1/2024",
        ContractTypeSelector = selector,
    };

    [PostgresFact]
    public async Task Create_WithUnicodeWhitespaceSelector_StoresCanonicalOrdinary_AndDashboardUsesInclusionAmount()
    {
        var created = await _create.CreateAsync(Sample("عادي\u00A0"), 1, "lawyer1", 1);

        var stored = await _read.GetAsync(created.Id);
        Assert.NotNull(stored);
        Assert.Equal(ContractTypeCatalog.Ordinary, stored!.ContractTypeSelector);

        // (ب) بعد التطبيع تُصنَّف «عادي» فتُستخدم InclusionAmountNumeric (1500) لا AmountNumeric (1000)
        // في لوحة الإحصاءات (مسار SQL). يثبت سلسلة الكتابة → التخزين المطبَّع → التصنيف.
        var stats = new StatisticsRepository(_db, TestClock.Provider, TestClock.TimeZone);
        var dashboard = await stats.GetDashboardStatsAsync(branchId: null);
        Assert.Equal(1500m, dashboard.TotalAmount);
    }

    [PostgresFact]
    public async Task Dashboard_ExecutedPrecautionary_CountsAsExecuted_NotActive()
    {
        var branch = _db.Branches.Single();
        var user = _db.Users.Single();
        _db.Documents.Add(new Document
        {
            CreatedById = user.Id,
            BranchId = branch.Id,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = ContractTypeCatalog.Precautionary,
            PrecautionaryType = PrecautionaryTypeCatalog.Ordinary,
            ExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted,
            PrecautionaryExecutionDate = new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc),
            AmountNumeric = 1000,
            InclusionAmountNumeric = 1500,
            Currency = "ليرة سورية",
            IsDraft = false,
            NeedsRegistration = false,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var stats = new StatisticsRepository(_db, TestClock.Provider, TestClock.TimeZone);
        var dashboard = await stats.GetDashboardStatsAsync(branchId: null);
        Assert.Equal(1, dashboard.TotalExecuted);
        Assert.Equal(0, dashboard.TotalActive);
        Assert.Equal(1500m, dashboard.TotalAmount);
    }
}
