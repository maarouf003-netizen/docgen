using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Application.Tests;

/// <summary>
/// ربط محرك الإحصاءات التاريخية بقاعدة البيانات (PostgresFact): التفعيل عبر
/// <see cref="StatisticsOptions.HistoricalMode"/>، as-of، الحركة، الفترات، الرسم،
/// جدول المحامين بالمقياس، واستئنافات المحامي.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HistoricalStatisticsRepositoryCollection
{
    public const string Name = "historical-statistics-postgres";
}

[Collection(HistoricalStatisticsRepositoryCollection.Name)]
public class HistoricalStatisticsRepositoryTests : PostgresDbTest
{
    private readonly StatisticsRepository _stats;

    public HistoricalStatisticsRepositoryTests()
    {
        _db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" });
        _db.Users.AddRange(
            new User { Username = "u1", FullName = "محامي 1", Role = UserRole.Lawyer, BranchId = 1, IsActive = true },
            new User { Username = "u2", FullName = "محامي 2", Role = UserRole.Lawyer, BranchId = 1, IsActive = true });
        _db.SaveChanges();
        _stats = new StatisticsRepository(
            _db, TestClock.Provider, TestClock.TimeZone,
            new StatisticsOptions { HistoricalMode = true, ActivationDate = "1/7/2026" });
    }

    private async Task<Document> SeedDocAsync(
        int createdById,
        DateTime createdAtUtc,
        DateTime? registrationDate,
        string side = GeneralEntitySideCatalog.Applicant,
        string execStatus = "",
        decimal amount = 0,
        decimal? collected = null,
        string? contractType = ContractTypeCatalog.Banking)
    {
        var doc = new Document
        {
            BranchId = 1,
            CreatedById = createdById,
            IsDraft = false,
            GeneralEntitySide = side,
            CreatedAt = createdAtUtc,
            UpdatedAt = createdAtUtc,
            ExecStatus = execStatus,
            ExecutedStatus = string.Empty,
            AmountNumeric = amount,
            Currency = "ليرة سورية",
            CollectedAmount = collected,
            CollectedCurrency = "ليرة سورية",
            ContractTypeSelector = contractType,
            RegistrationDate = registrationDate is null
                ? null
                : new DocumentRegistrationDate
                {
                    Date = "1/1/2026",
                    DateParsed = registrationDate,
                },
        };
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc;
    }

    private async Task AddHistoryAsync(
        int documentId,
        DateOnly effectiveDate,
        string toBucket,
        string? fromBucket = null,
        string? toExecStatus = null,
        string? fromExecStatus = null,
        string? toExecSubStatus = null,
        string? toExecutedStatus = null,
        string side = GeneralEntitySideCatalog.Applicant,
        int? sourceDelegationId = null,
        string? details = null)
    {
        var sameDayCount = await _db.DocumentStatusHistories.CountAsync(h =>
            h.DocumentId == documentId && h.EffectiveDate == effectiveDate);
        _db.DocumentStatusHistories.Add(new DocumentStatusHistory
        {
            DocumentId = documentId,
            EffectiveDate = effectiveDate,
            RecordedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc).AddSeconds(sameDayCount),
            FromBucket = fromBucket,
            ToBucket = toBucket,
            FromExecStatus = fromExecStatus,
            ToExecStatus = toExecStatus,
            ToExecSubStatus = toExecSubStatus,
            ToExecutedStatus = toExecutedStatus,
            Side = side,
            SourceDelegationId = sourceDelegationId,
            Source = DocumentStatusHistorySourceCatalog.System,
            Confidence = DocumentStatusHistoryConfidenceCatalog.Exact,
            Details = details,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task Historical_ManagerStats_AsOfAndMovement_JuneAugustExample()
    {
        var doc = await SeedDocAsync(1,
            new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 6, 1),
            execStatus: ExecutionStatusCatalog.ExecutedBySettlement,
            amount: 1000,
            collected: 500);
        await AddHistoryAsync(doc.Id, new DateOnly(2026, 6, 1), "Circulating");
        await AddHistoryAsync(doc.Id, new DateOnly(2026, 8, 1), "Executed",
            fromBucket: "Circulating", toExecStatus: ExecutionStatusCatalog.ExecutedBySettlement);

        var june = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1, 2026, 6);
        Assert.True(june.ApproximatePeriod);
        Assert.Equal(0, june.ApproximateStateCount);
        Assert.Equal(1, june.TotalFiles);
        Assert.Equal(1, june.Circulating);
        Assert.Equal(1, june.RegisteredFiles);
        Assert.Equal(1000m, june.RegisteredAmounts.Single().Amount);
        Assert.Equal(0, june.ExecutedTotal);

        var august = await _stats.GetManagerStatsAsync(StatsPeriod.Monthly, 1, 2026, 8);
        Assert.False(august.ApproximatePeriod);
        Assert.Equal(0, august.TotalFiles);
        Assert.Equal(1, august.SettledCount);
        Assert.Equal(500m, august.SettledCollected);
        Assert.Equal(1, august.ExecutedTotal);
        Assert.Equal(0, august.RegisteredFiles);
        Assert.Equal(1, august.InventoryFiles);
    }

    [PostgresFact]
    public async Task Historical_LawyerMetrics_UseInventoryAndMovementAndAppeals()
    {
        var first = await SeedDocAsync(1,
            new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 6, 1));
        await AddHistoryAsync(first.Id, new DateOnly(2026, 6, 1), "Circulating");
        await AddHistoryAsync(first.Id, new DateOnly(2026, 7, 5), "Executed",
            fromBucket: "Circulating", toExecStatus: ExecutionStatusCatalog.ExecutedBySettlement);

        var second = await SeedDocAsync(2,
            new DateTime(2026, 6, 2, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 6, 2));
        await AddHistoryAsync(second.Id, new DateOnly(2026, 6, 2), "Circulating");

        var all = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, 2026, 7, metric: ManagerLawyerMetric.All);
        var lawyer1All = Assert.Single(all, l => l.LawyerId == 1);
        var lawyer2All = Assert.Single(all, l => l.LawyerId == 2);
        Assert.Equal(1, lawyer1All.TotalCount); // الملف منفذ لكنه غير مشطوب ⇒ ضمن كل الملفات
        Assert.Equal(1, lawyer2All.TotalCount);
        Assert.NotEmpty(lawyer1All.Points);

        var circulating = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, 2026, 7, metric: ManagerLawyerMetric.Circulating);
        Assert.Equal(0, Assert.Single(circulating, l => l.LawyerId == 1).TotalCount);
        Assert.Equal(1, Assert.Single(circulating, l => l.LawyerId == 2).TotalCount);
        Assert.Empty(Assert.Single(circulating, l => l.LawyerId == 1).Points);

        var executed = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, 2026, 7, metric: ManagerLawyerMetric.Executed);
        Assert.Equal(1, Assert.Single(executed, l => l.LawyerId == 1).TotalCount);
        Assert.Equal(0, Assert.Single(executed, l => l.LawyerId == 2).TotalCount);

        _db.DocumentAppeals.Add(new DocumentAppeal
        {
            DocumentId = first.Id,
            Status = AppealStatusCatalog.Pending,
            AssignedLawyerId = 1,
            CreatedById = 1,
            CreatedAt = new DateTime(2026, 6, 10, 9, 0, 0, DateTimeKind.Utc),
        });
        await _db.SaveChangesAsync();
        var appeals = await _stats.GetManagerLawyerStatsAsync(
            StatsPeriod.Monthly, 1, 2026, 7, metric: ManagerLawyerMetric.Appeals);
        Assert.Equal(1, Assert.Single(appeals, l => l.LawyerId == 1).TotalCount);
    }

    [PostgresFact]
    public async Task Historical_AvailablePeriods_And_Trend()
    {
        var doc = await SeedDocAsync(1,
            new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 6, 1));
        await AddHistoryAsync(doc.Id, new DateOnly(2026, 6, 1), "Circulating");
        await AddHistoryAsync(doc.Id, new DateOnly(2026, 7, 15), "Executed",
            fromBucket: "Circulating", toExecStatus: ExecutionStatusCatalog.ExecutedBySettlement);

        var periods = await _stats.GetAvailablePeriodsAsync(1, null);
        Assert.Equal(new[] { (2026, 6), (2026, 7), (2026, 8) },
            periods.Select(p => (p.Year, p.Month)).ToArray());
        Assert.Equal(1, periods.Single(p => p.Month == 6).Count);
        Assert.Equal(0, periods.Single(p => p.Month == 7).Count);

        var registered = await _stats.GetTrendAsync(StatsTrendMetric.Registered, 2026, 1);
        Assert.Equal(12, registered.Count);
        Assert.Equal(1, registered.Single(p => p.Month == 6).Count);
        var executed = await _stats.GetTrendAsync(StatsTrendMetric.Executed, 2026, 1);
        Assert.Equal(1, executed.Single(p => p.Month == 7).Count);
        var circulating = await _stats.GetTrendAsync(StatsTrendMetric.Circulating, 2026, 1);
        Assert.Equal(1, circulating.Single(p => p.Month == 6).Count);
        Assert.Equal(0, circulating.Single(p => p.Month == 7).Count);
    }

    [PostgresFact]
    public async Task Historical_PersonalAppeals_FollowAsOfAndPeriodSemantics()
    {
        var doc = await SeedDocAsync(1,
            new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 6, 1));
        await AddHistoryAsync(doc.Id, new DateOnly(2026, 6, 1), "Circulating");
        _db.DocumentAppeals.AddRange(
            new DocumentAppeal
            {
                DocumentId = doc.Id,
                Status = AppealStatusCatalog.Decided,
                Outcome = AppealOutcomeCatalog.InFavor,
                AssignedLawyerId = 1,
                CreatedById = 1,
                CreatedAt = new DateTime(2026, 6, 10, 9, 0, 0, DateTimeKind.Utc),
                DecisionDate = new DateTime(2026, 7, 5),
            },
            new DocumentAppeal
            {
                DocumentId = doc.Id,
                Status = AppealStatusCatalog.Decided,
                Outcome = AppealOutcomeCatalog.Against,
                AssignedLawyerId = 1,
                CreatedById = 1,
                CreatedAt = new DateTime(2026, 6, 11, 9, 0, 0, DateTimeKind.Utc),
                DecisionDate = new DateTime(2026, 8, 5),
            });
        await _db.SaveChangesAsync();

        var july = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, 2026, 7);
        Assert.NotNull(july.Appeals);
        Assert.Equal(1, july.Appeals!.PendingCount);
        Assert.Equal(1, july.Appeals.DecidedInFavor);
        Assert.Equal(0, july.Appeals.DecidedAgainst);

        var august = await _stats.GetPersonalStatsAsync(StatsPeriod.Monthly, 1, 2026, 8);
        Assert.Equal(0, august.Appeals!.PendingCount);
        Assert.Equal(1, august.Appeals.DecidedAgainst);
    }
}
