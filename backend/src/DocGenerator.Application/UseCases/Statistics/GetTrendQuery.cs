using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;

namespace DocGenerator.Application.UseCases.Statistics;

/// <summary>نقطة الرسم الزمني المستقلة (خطة §2.9): metric + year + branchId.</summary>
public sealed record GetTrendQuery(
    StatsTrendMetric Metric,
    int? Year,
    int? BranchId,
    int? OwnerSectionId = null,
    bool FullAccess = true) : IQuery<List<MonthPointDto>>;

internal sealed class GetTrendQueryHandler
    : QueryHandlerBase<GetTrendQuery, List<MonthPointDto>>
{
    private readonly IStatisticsRepository _stats;

    public GetTrendQueryHandler(
        IStatisticsRepository stats,
        IEnumerable<IPipelineBehavior<GetTrendQuery, List<MonthPointDto>>> behaviors)
        : base(behaviors)
        => _stats = stats;

    protected override Task<List<MonthPointDto>> HandleCoreAsync(
        GetTrendQuery query, CancellationToken ct)
        => _stats.GetTrendAsync(
            query.Metric,
            query.Year,
            query.BranchId,
            ct,
            query.OwnerSectionId,
            query.FullAccess);
}
