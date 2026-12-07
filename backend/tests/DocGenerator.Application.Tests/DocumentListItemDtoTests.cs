using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// حقل «المنفذ عليه الأصلي» المحسوب لإسقاط قائمة الملفات لصفة «الجهة العامة متدخلة»:
/// أول طرف بدور <c>executed</c>، بتنسيق الاسم حسب طبيعته (طبيعي = ثلاثي، اعتباري/جهة = الاسم)،
/// ويبقى <c>null</c> لغير صفة المتدخلة. اختبار نقية بلا قاعدة بيانات (تعمل ضمن بوابة `backend`).
/// </summary>
[Trait("Category", "Unit")]
public class DocumentListItemDtoTests
{
    private static DocumentListRow IntervenerRow(params IntervenerParty[] parties) => new()
    {
        Id = 1,
        GeneralEntitySide = GeneralEntitySideCatalog.Intervener,
        IntervenerPublicEntities = { new IntervenerPublicEntity { Id = 1, Name = "وزارة العدل" } },
        IntervenerParties = parties.ToList(),
    };

    private static IntervenerParty Party(
        int id,
        string role,
        string nature,
        string? name,
        string? father = null,
        string? family = null) => new()
        {
            Id = id,
            Role = role,
            PartyNature = nature,
            Name = name,
            Father = father,
            Family = family,
        };

    [Fact]
    public void FromRow_Intervener_ComputesNaturalExecutedPartyTripleName()
    {
        var row = IntervenerRow(
            Party(1, IntervenerPartyRoleCatalog.Applicant, PartyNatureCatalog.Natural, "طالب", "أب", "عائلة"),
            Party(2, IntervenerPartyRoleCatalog.Executed, PartyNatureCatalog.Natural, "منفذ", "أب", "عائلة"));

        var dto = DocumentListItemDto.FromRow(row, 2026);

        Assert.Equal("منفذ أب عائلة", dto.IntervenerExecutedName);
        Assert.Equal("وزارة العدل", dto.IntervenerEntityName);
    }

    [Fact]
    public void FromRow_Intervener_LegalOrPublicExecutedPartyUsesNameOnly()
    {
        var legal = IntervenerRow(
            Party(1, IntervenerPartyRoleCatalog.Executed, PartyNatureCatalog.Legal, "شركة الهدى"));
        Assert.Equal("شركة الهدى", DocumentListItemDto.FromRow(legal, 2026).IntervenerExecutedName);

        var publicEntity = IntervenerRow(
            Party(1, IntervenerPartyRoleCatalog.Executed, PartyNatureCatalog.PublicEntity, "مؤسسة المياه"));
        Assert.Equal("مؤسسة المياه", DocumentListItemDto.FromRow(publicEntity, 2026).IntervenerExecutedName);
    }

    [Fact]
    public void FromRow_Intervener_NoExecutedParty_LeavesExecutedNameNull()
    {
        var row = IntervenerRow(
            Party(1, IntervenerPartyRoleCatalog.Applicant, PartyNatureCatalog.Natural, "طالب", "أب", "عائلة"));

        var dto = DocumentListItemDto.FromRow(row, 2026);

        Assert.Null(dto.IntervenerExecutedName);
    }

    [Fact]
    public void FromRow_NonIntervener_LeavesExecutedNameNull_EvenWithStrayParties()
    {
        // الحقل مخصص لصفة المتدخلة؛ أي أطراف متدخلة عالقة بصفة أخرى لا تُسرَّب إلى العمود.
        var row = new DocumentListRow
        {
            Id = 1,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            IntervenerParties = { Party(1, IntervenerPartyRoleCatalog.Executed, PartyNatureCatalog.Natural, "منفذ") },
        };

        var dto = DocumentListItemDto.FromRow(row, 2026);

        Assert.Null(dto.IntervenerExecutedName);
    }
}
