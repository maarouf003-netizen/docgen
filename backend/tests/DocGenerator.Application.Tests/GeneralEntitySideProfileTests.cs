using DocGenerator.Domain.Enums;
using Xunit;

namespace DocGenerator.Application.Tests;

/// <summary>
/// الجدول الذهبي لخريطة قدرات الصفة (<see cref="GeneralEntitySideProfiles"/>) — التوقعات
/// مكتوبة صراحةً من السلوك الحالي (لا مشتقة من تنفيذ الخريطة) فتكشف أي انحراف في علم قدرة.
/// ويليها حراس الآثار التي تستهلك الخريطة (آلة الحالة/الإنابة/التوليد).
/// </summary>
public sealed class GeneralEntitySideProfileTests
{
    [Fact]
    public void Profile_Covers_Every_Side_In_OrderedSides()
    {
        Assert.True(GeneralEntitySideProfiles.CoversAllSides());
        foreach (var side in GeneralEntitySideCatalog.OrderedSides)
            Assert.Equal(side, GeneralEntitySideProfiles.Of(side).Side);
    }

    [Fact]
    public void Golden_Table_Covers_Every_Side_In_OrderedSides()
    {
        // حارس اكتمال: صفة سادسة في `OrderedSides` بلا صف ذهبي تُفشل هذا الاختبار
        // (فتُجبر على تعريف قدراتها وتوقعاتها بدل أن تمرّ صامتةً).
        var goldenSides = GoldenRows().Select(row => (string)row[0]).ToHashSet();
        Assert.Equal(
            GeneralEntitySideCatalog.OrderedSides.ToHashSet(),
            goldenSides);
    }

    [Fact]
    public void Of_Blank_Defaults_To_Applicant_And_Unknown_Throws()
    {
        Assert.Equal(GeneralEntitySideCatalog.Applicant, GeneralEntitySideProfiles.Of(null).Side);
        Assert.Equal(GeneralEntitySideCatalog.Applicant, GeneralEntitySideProfiles.Of("  ").Side);
        Assert.Throws<ArgumentException>(() => GeneralEntitySideProfiles.Of("bogus-side"));
    }

    /// <summary>
    /// صف لكل صفة؛ الأعمدة: IsExecutedLike, IsIntervener, HasFileArrival, HasApplicantEntities,
    /// HasRestoredFile, HasBorrowerParties, AllowsInterventions, AllowsDelegation,
    /// RequiresRegistrationDate, GenerationAllowed — كلها من السلوك الحالي صراحةً.
    /// </summary>
    public static IEnumerable<object[]> GoldenRows()
    {
        yield return new object[]
        {
            GeneralEntitySideCatalog.Applicant,
            false, false, true, true, false, true, true, true, true, true,
        };
        yield return new object[]
        {
            GeneralEntitySideCatalog.Executed,
            true, false, false, false, false, false, true, false, false, false,
        };
        yield return new object[]
        {
            GeneralEntitySideCatalog.Deposit,
            true, false, false, false, false, false, false, false, false, false,
        };
        yield return new object[]
        {
            GeneralEntitySideCatalog.Intervener,
            false, true, false, false, false, false, true, false, false, false,
        };
        yield return new object[]
        {
            GeneralEntitySideCatalog.Restoration,
            false, false, true, true, true, true, true, true, true, false,
        };
    }

    [Theory]
    [MemberData(nameof(GoldenRows))]
    public void Golden_Capabilities_Match(
        string side,
        bool isExecutedLike,
        bool isIntervener,
        bool hasFileArrival,
        bool hasApplicantEntities,
        bool hasRestoredFile,
        bool hasBorrowerParties,
        bool allowsInterventions,
        bool allowsDelegation,
        bool requiresRegistrationDate,
        bool generationAllowed)
    {
        var p = GeneralEntitySideProfiles.Of(side);

        Assert.Equal(isExecutedLike, p.IsExecutedLike);
        Assert.Equal(isIntervener, p.IsIntervener);
        Assert.Equal(hasFileArrival, p.HasFileArrival);
        Assert.Equal(hasApplicantEntities, p.HasApplicantEntities);
        Assert.Equal(hasRestoredFile, p.HasRestoredFile);
        Assert.Equal(hasBorrowerParties, p.HasBorrowerParties);
        Assert.Equal(allowsInterventions, p.AllowsInterventions);
        Assert.Equal(allowsDelegation, p.AllowsDelegation);
        Assert.Equal(requiresRegistrationDate, p.RequiresRegistrationDate);
        Assert.Equal(generationAllowed, p.GenerationAllowed);
    }

    [Theory]
    [InlineData(GeneralEntitySideCatalog.Applicant, true)]
    [InlineData(GeneralEntitySideCatalog.Restoration, true)]
    [InlineData(GeneralEntitySideCatalog.Intervener, true)]
    [InlineData(GeneralEntitySideCatalog.Executed, true)]
    [InlineData(GeneralEntitySideCatalog.Deposit, false)]
    public void AllowsInterventions_Is_False_Only_For_Deposit(string side, bool expected)
        => Assert.Equal(expected, GeneralEntitySideProfiles.Of(side).AllowsInterventions);

    [Theory]
    [InlineData(GeneralEntitySideCatalog.Applicant, true)]
    [InlineData(GeneralEntitySideCatalog.Restoration, true)]
    [InlineData(GeneralEntitySideCatalog.Intervener, false)]
    [InlineData(GeneralEntitySideCatalog.Executed, false)]
    [InlineData(GeneralEntitySideCatalog.Deposit, false)]
    public void AllowsDelegation_Is_Applicant_And_Restoration_Only(string side, bool expected)
        => Assert.Equal(expected, GeneralEntitySideProfiles.Of(side).AllowsDelegation);

    [Theory]
    [InlineData(GeneralEntitySideCatalog.Applicant, true)]
    [InlineData(GeneralEntitySideCatalog.Restoration, false)]
    [InlineData(GeneralEntitySideCatalog.Intervener, false)]
    [InlineData(GeneralEntitySideCatalog.Executed, false)]
    [InlineData(GeneralEntitySideCatalog.Deposit, false)]
    public void GenerationAllowed_Is_Applicant_Only(string side, bool expected)
        => Assert.Equal(expected, GeneralEntitySideProfiles.Of(side).GenerationAllowed);

    [Fact]
    public void State_Machine_Selection_Full_For_Applicant_Family_Restricted_For_Intervener()
    {
        // applicant/restoration: آلة الطالبة الكاملة.
        foreach (var side in new[] { GeneralEntitySideCatalog.Applicant, GeneralEntitySideCatalog.Restoration })
        {
            var allowed = ExecutionStatusCatalog.AllowedStatusChangesForSide(
                side, ExecutionStatusCatalog.StateCirculating);
            Assert.Contains(ExecutionStatusCatalog.Deferred, allowed);
            Assert.Contains(ExecutionStatusCatalog.ReferredToStart, allowed);
            Assert.Contains(ExecutionStatusCatalog.ExecutedBySettlement, allowed);
        }

        // intervener: آلة مُقيّدة.
        var intervener = ExecutionStatusCatalog.AllowedStatusChangesForSide(
            GeneralEntitySideCatalog.Intervener, ExecutionStatusCatalog.StateCirculating);
        Assert.DoesNotContain(ExecutionStatusCatalog.Deferred, intervener);
        Assert.DoesNotContain(ExecutionStatusCatalog.ReferredToStart, intervener);
    }
}
