using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// مرساة الفترة الإحصائية لصفة «الجهة العامة متدخلة» (متابعة F3): `PeriodDate` يأخذ
/// `InterventionDate` (لا تاريخ القيد ولا `CreatedAt`)، مع الاحتياط إلى `CreatedAt` عند غيابها —
/// مطابقةً لمسار `StatisticsRepository.Manager`. اختبارات PostgreSQL (تُشغَّل في `backend-postgres`).
/// كان `intervener` بلا تغطية للمرساة قبل هذا الصنف.
/// </summary>
public sealed class IntervenerStatisticsAnchorTests : PostgresDbTest
{
    private readonly StatisticsRepository _stats;

    public IntervenerStatisticsAnchorTests()
        => _stats = new StatisticsRepository(_db, TestClock.Provider, TestClock.TimeZone);

    [PostgresFact]
    public async Task ManagerStats_Intervener_Anchor_Is_InterventionDate_Not_CreatedAt()
    {
        var (branchId, userId) = await SeedBranchAndOwnerAsync();
        _db.Documents.Add(NewIntervener(branchId, userId,
            interventionDate: new DateTime(2026, 5, 15, 12, 0, 0, DateTimeKind.Utc),
            createdAt: new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc)));
        await _db.SaveChangesAsync();

        var may = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, branchId, year: 2026, month: 5);
        Assert.Equal(1, may.TotalFiles);
        Assert.Equal(0, may.PeriodDateFallbackCount);

        // شهر الإنشاء لا يحتوي الملف: المرساة هي «تاريخ التدخل» لا «تاريخ الإنشاء».
        var march = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, branchId, year: 2026, month: 3);
        Assert.Equal(0, march.TotalFiles);
    }

    [PostgresFact]
    public async Task ManagerStats_Intervener_Falls_Back_To_CreatedAt_When_No_InterventionDate()
    {
        var (branchId, userId) = await SeedBranchAndOwnerAsync();
        _db.Documents.Add(NewIntervener(branchId, userId,
            interventionDate: null,
            createdAt: new DateTime(2026, 5, 20, 12, 0, 0, DateTimeKind.Utc)));
        await _db.SaveChangesAsync();

        var may = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, branchId, year: 2026, month: 5);
        Assert.Equal(1, may.TotalFiles);
        // الاحتياط إلى `CreatedAt` يُوسم صراحةً (لا يُنسب إلى «تعذّر تحليل تاريخ القيد»).
        Assert.Equal(1, may.PeriodDateFallbackCount);
    }

    private async Task<(int BranchId, int UserId)> SeedBranchAndOwnerAsync()
    {
        var branch = new Branch { Name = "دمشق", Code = "DAM" };
        _db.Branches.Add(branch);
        await _db.SaveChangesAsync();

        var user = new User { Username = "u1", FullName = "مستخدم", Role = UserRole.Lawyer, BranchId = branch.Id };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        return (branch.Id, user.Id);
    }

    private static Document NewIntervener(int branchId, int createdById, DateTime? interventionDate, DateTime createdAt)
        => new()
        {
            BranchId = branchId,
            CreatedById = createdById,
            BorrowerName = "مقترض تدخل",
            GeneralEntitySide = GeneralEntitySideCatalog.Intervener,
            ExecStatus = string.Empty,
            IsDraft = false,
            InterventionDate = interventionDate,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
}
