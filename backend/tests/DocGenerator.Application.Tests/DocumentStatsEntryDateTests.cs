using DocGenerator.Application.Common;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// تاريخ دخول الملف إلى الإحصاء (خطة §1.4): تاريخ القيد للطالبة/الترميم، وتاريخ التدخل
/// للمتدخلة، وورود الإخطار لجهة منفذ عليها/إيداع، وإلا الإنشاء — محوَّلًا لتاريخ دمشق المحلي.
/// </summary>
public class DocumentStatsEntryDateTests
{
    [Fact]
    public void Applicant_UsesRegistrationDate_NotCreatedAt()
    {
        var doc = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            CreatedAt = new DateTime(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc),
            RegistrationDate = new DocumentRegistrationDate
            {
                DateParsed = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            },
        };

        Assert.Equal(new DateOnly(2026, 6, 1),
            DocumentStatsEntryDate.Resolve(doc, TestClock.TimeZone));
    }

    [Fact]
    public void ExecutedLike_UsesFileReceiptDate()
    {
        var doc = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Deposit,
            CreatedAt = new DateTime(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc),
            FileReceiptDate = new DateTime(2026, 6, 5, 9, 0, 0, DateTimeKind.Utc),
        };

        Assert.Equal(new DateOnly(2026, 6, 5),
            DocumentStatsEntryDate.Resolve(doc, TestClock.TimeZone));
    }

    [Fact]
    public void Intervener_UsesInterventionDate()
    {
        var doc = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Intervener,
            CreatedAt = new DateTime(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc),
            InterventionDate = new DateTime(2026, 6, 7, 9, 0, 0, DateTimeKind.Utc),
        };

        Assert.Equal(new DateOnly(2026, 6, 7),
            DocumentStatsEntryDate.Resolve(doc, TestClock.TimeZone));
    }

    [Fact]
    public void FallbackToCreatedAt_ConvertsUtcToDamascusLocalDate()
    {
        // 22:00 UTC = 01:00 من اليوم التالي في دمشق (+03) — لا تُنسب لليوم السابق.
        var doc = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            CreatedAt = new DateTime(2026, 6, 1, 22, 0, 0, DateTimeKind.Utc),
        };

        Assert.Equal(new DateOnly(2026, 6, 2),
            DocumentStatsEntryDate.Resolve(doc, TestClock.TimeZone));
    }
}
