using DocGenerator.Application.Common;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// مصفوفة المصنّف الواحد (خطة إحصاءات نهاية الفترة §1.3 و§6.1): كل تركيبة صفة×حالة×فرعية
/// تُسقط في سلّة واحدة، ولا سقوط صامت لحالة غير معروفة. لا تحتاج قاعدة بيانات.
/// </summary>
public class DocumentStatsBucketClassifierTests
{
    private static DocumentStatsClassification Classify(
        bool isDraft = false,
        string? execStatus = null,
        string? execSubStatus = null,
        string? side = GeneralEntitySideCatalog.Applicant,
        string? executedStatus = null,
        int? sourceDelegationId = null)
        => DocumentStatsBucketClassifier.Classify(
            isDraft, execStatus, execSubStatus, side, executedStatus, sourceDelegationId);

    [Theory]
    [InlineData(ExecutedStatusCatalog.StruckOff, null)]
    [InlineData(null, ExecutionStatusCatalog.StateStruckOff)]
    public void StruckOff_WinsOverEveryOtherField(string? executedStatus, string? execStatus)
    {
        var result = Classify(
            execStatus: execStatus ?? ExecutionStatusCatalog.Deferred,
            side: GeneralEntitySideCatalog.Applicant,
            executedStatus: executedStatus);

        Assert.Equal(DocumentStatsBucket.StruckOff, result.Bucket);
        Assert.False(result.CountsInMainStats);
    }

    [Theory]
    [InlineData(GeneralEntitySideCatalog.Executed)]
    [InlineData(GeneralEntitySideCatalog.Deposit)]
    public void ExecutedLike_StatusComesFromExecutedStatus(string side)
    {
        Assert.Equal(DocumentStatsBucket.Circulating,
            Classify(side: side, executedStatus: "").Bucket);
        Assert.Equal(DocumentStatsBucket.Executed,
            Classify(side: side, execStatus: ExecutionStatusCatalog.Deferred,
                executedStatus: ExecutedStatusCatalog.Executed).Bucket);
        Assert.Equal(DocumentStatsBucket.Unknown,
            Classify(side: side, executedStatus: "قيمة شاذة").Bucket);
        Assert.False(Classify(side: side, executedStatus: "قيمة شاذة").CountsInMainStats);
    }

    [Fact]
    public void Applicant_DraftAndStatusTogether_StatusWins()
    {
        var result = Classify(isDraft: true, execStatus: ExecutionStatusCatalog.Deferred);
        Assert.Equal(DocumentStatsBucket.Deferred, result.Bucket);
        Assert.True(result.CountsInMainStats);
    }

    [Theory]
    [InlineData(ExecutionStatusCatalog.ExecutedBySettlement, null, DocumentStatsBucket.Executed, false)]
    [InlineData(ExecutionStatusCatalog.ExecutedForcibly, ExecutionStatusCatalog.SubFullyExecuted, DocumentStatsBucket.Executed, false)]
    [InlineData(ExecutionStatusCatalog.ExecutedForcibly, null, DocumentStatsBucket.Executed, false)]
    [InlineData(ExecutionStatusCatalog.ExecutedForcibly, ExecutionStatusCatalog.SubPartiallyExecuted, DocumentStatsBucket.Circulating, true)]
    [InlineData(ExecutionStatusCatalog.Deferred, null, DocumentStatsBucket.Deferred, true)]
    [InlineData(ExecutionStatusCatalog.ReferredToStart, null, DocumentStatsBucket.ReferredToStart, false)]
    [InlineData("", null, DocumentStatsBucket.Circulating, true)]
    public void ApplicantFamily_FollowsTheMatrix(
        string execStatus, string? subStatus, DocumentStatsBucket expected, bool counts)
    {
        var result = Classify(execStatus: execStatus, execSubStatus: subStatus);
        Assert.Equal(expected, result.Bucket);
        Assert.Equal(counts, result.CountsInMainStats);
    }

    [Fact]
    public void Applicant_UnknownStatus_IsUnknown_NotCirculating()
    {
        var result = Classify(execStatus: "حالة غير معروفة");
        Assert.Equal(DocumentStatsBucket.Unknown, result.Bucket);
        Assert.False(result.CountsInMainStats);
        Assert.True(result.IsAnomaly);
    }

    [Fact]
    public void IntervenerAndRestoration_UseApplicantFamilyMachinery()
    {
        Assert.Equal(DocumentStatsBucket.Executed,
            Classify(side: GeneralEntitySideCatalog.Restoration,
                execStatus: ExecutionStatusCatalog.ExecutedBySettlement).Bucket);
        Assert.Equal(DocumentStatsBucket.Circulating,
            Classify(side: GeneralEntitySideCatalog.Intervener).Bucket);
    }

    [Fact]
    public void Delegation_Active_CountsAsCirculatingWithoutMainAmountsFlag()
    {
        var result = Classify(sourceDelegationId: 5);
        Assert.Equal(DocumentStatsBucket.Circulating, result.Bucket);
        Assert.Equal(DelegationStatsState.Active, result.Delegation);
        Assert.True(result.CountsInMainStats);
        Assert.True(result.IsDelegation);
    }

    [Theory]
    [InlineData(ExecutionStatusCatalog.DelegationExecuted, DocumentStatsBucket.Executed, DelegationStatsState.Executed)]
    [InlineData(ExecutionStatusCatalog.Recovered, DocumentStatsBucket.Executed, DelegationStatsState.Recovered)]
    [InlineData(ExecutionStatusCatalog.Deferred, DocumentStatsBucket.Deferred, DelegationStatsState.InheritedDeferred)]
    public void Delegation_TerminalOrInheritedStates_DoNotEnterMainStats(
        string execStatus, DocumentStatsBucket expectedBucket, DelegationStatsState expectedDelegation)
    {
        var result = Classify(sourceDelegationId: 5, execStatus: execStatus);
        Assert.Equal(expectedBucket, result.Bucket);
        Assert.Equal(expectedDelegation, result.Delegation);
        Assert.False(result.CountsInMainStats);
    }

    [Fact]
    public void Delegation_ReferredToStart_IsAnomalyAndExcluded()
    {
        var result = Classify(sourceDelegationId: 5, execStatus: ExecutionStatusCatalog.ReferredToStart);
        Assert.Equal(DocumentStatsBucket.ReferredToStart, result.Bucket);
        Assert.Equal(DelegationStatsState.Anomalous, result.Delegation);
        Assert.False(result.CountsInMainStats);
        Assert.True(result.IsAnomaly);
    }

    [Fact]
    public void EmptySide_IsTreatedAsApplicantLegacy()
    {
        var result = Classify(side: null);
        Assert.Equal(DocumentStatsBucket.Circulating, result.Bucket);
        Assert.True(result.IsLegacySide);
    }

    [Fact]
    public void Delegation_Settlement_IsAnomalousAndExcludedFromMainTotals()
    {
        var result = Classify(
            sourceDelegationId: 5, execStatus: ExecutionStatusCatalog.ExecutedBySettlement);
        Assert.Equal(DocumentStatsBucket.Executed, result.Bucket);
        Assert.Equal(DelegationStatsState.Anomalous, result.Delegation);
        Assert.True(result.IsAnomaly);
        Assert.False(result.CountsInMainStats);
    }

    [Fact]
    public void UnknownSide_IsUnknown()
    {
        var result = Classify(side: "غير معروفة");
        Assert.Equal(DocumentStatsBucket.Unknown, result.Bucket);
        Assert.False(result.CountsInMainStats);
    }

    [Fact]
    public void PortalProjection_PreservesLegacyDisplayForUnknown()
    {
        Assert.Equal(ExecutionStatusCatalog.StateCirculating,
            DocumentStatsBucketClassifier.ClassifyPortalDisplay(
                false, "", null, GeneralEntitySideCatalog.Applicant, null));
        Assert.Equal(ExecutionStatusCatalog.ExecutedFilter,
            DocumentStatsBucketClassifier.ClassifyPortalDisplay(
                false, "", null, GeneralEntitySideCatalog.Executed, "قيمة شاذة"));
        // شارات العرض القديمة: «منفذ إنابة»/«مسترد» على غير المناب كانت «منفذ» في البوابة.
        Assert.Equal(ExecutionStatusCatalog.ExecutedFilter,
            DocumentStatsBucketClassifier.ClassifyPortalDisplay(
                false, ExecutionStatusCatalog.DelegationExecuted, null, GeneralEntitySideCatalog.Applicant, null));
        Assert.Equal(ExecutionStatusCatalog.ExecutedFilter,
            DocumentStatsBucketClassifier.ClassifyPortalDisplay(
                false, ExecutionStatusCatalog.Recovered, null, GeneralEntitySideCatalog.Applicant, null));
    }

    [Theory]
    [InlineData(DocumentStatsBucket.Circulating, true)]
    [InlineData(DocumentStatsBucket.Draft, true)]
    [InlineData(DocumentStatsBucket.Deferred, true)]
    [InlineData(DocumentStatsBucket.Executed, false)]
    [InlineData(DocumentStatsBucket.ReferredToStart, false)]
    [InlineData(DocumentStatsBucket.StruckOff, false)]
    [InlineData(DocumentStatsBucket.Unknown, false)]
    public void CountsInEndOfPeriod_IsExactlyTheThreeTotalBuckets(
        DocumentStatsBucket bucket, bool expected)
    {
        Assert.Equal(expected, DocumentStatsBucketCatalog.CountsInEndOfPeriod(bucket));
    }
}
