using System.Globalization;
using DocGenerator.Application.Common.Audit;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// اختبارات محرك تتبع تغيّرات الحقول: الالتقاط والمقارنة والتنسيق والتسميات
/// وتوقيعات المجموعات — أداة المراجعة المؤسسية على مستوى الحقل.
/// </summary>
[Trait("Category", "Unit")]
public class DocumentChangeTrackerTests
{
    private static Document NewDocument() => new()
    {
        BorrowerName = "أحمد",
        BorrowerFamily = "العلي",
        AmountNumeric = 1000m,
        Currency = "ليرة سورية",
        ExecStatus = string.Empty,
    };

    [Fact]
    public void Diff_DetectsChangedFields_WithArabicLabelsAndFormatting()
    {
        var before = DocumentChangeTracker.Capture(NewDocument());
        var after = NewDocument();
        after.BorrowerName = "أحمد محمد";
        after.AmountNumeric = 2500.5m;
        after.StruckOffDate = new DateTime(2026, 8, 1);
        after.GeneralEntitySide = GeneralEntitySideCatalog.Executed;

        var changes = DocumentChangeTracker.Diff(before, after);

        var byKey = changes.ToDictionary(c => c.FieldKey);
        Assert.Equal(4, changes.Count);
        Assert.Equal("اسم المنفذ عليه", byKey[nameof(Document.BorrowerName)].FieldLabel);
        Assert.Equal("أحمد", byKey[nameof(Document.BorrowerName)].OldValue);
        Assert.Equal("أحمد محمد", byKey[nameof(Document.BorrowerName)].NewValue);
        Assert.Equal("2500.5", byKey[nameof(Document.AmountNumeric)].NewValue);
        Assert.Equal("2026-08-01", byKey[nameof(Document.StruckOffDate)].NewValue);
        // خرائط القيم المرمزة تُعرض عربيًا
        Assert.Equal("الجهة العامة منفذ عليها", byKey[nameof(Document.GeneralEntitySide)].NewValue);
    }

    [Fact]
    public void Diff_ReportsIntervenerPartyAddressAndRepresentativeChanges()
    {
        var doc = NewDocument();
        doc.IntervenerParties.Add(new IntervenerParty
        {
            Role = IntervenerPartyRoleCatalog.Applicant,
            PartyNature = PartyNatureCatalog.Natural,
            Name = "طالب",
            AddressType = "عنوان",
            Address = "دمشق",
        });
        var before = DocumentChangeTracker.Capture(doc);

        var party = doc.IntervenerParties.First();
        party.AddressType = "موطن مختار";
        party.RepresentativeName = "ممثل";
        party.RepresentativeCapacity = "وصي";

        var changes = DocumentChangeTracker.Diff(before, doc);

        var row = Assert.Single(changes, c => c.FieldKey == "__Col_IntervenerParties");
        Assert.Contains("موطن مختار", row.NewValue);
        Assert.Contains("ممثل", row.NewValue);
    }

    [Fact]
    public void Diff_ReportsAnnexCollectionChanges()
    {
        var doc = NewDocument();
        var before = DocumentChangeTracker.Capture(doc);

        doc.Annexes.Add(new DocumentAnnex
        {
            Sequence = 1,
            AnnexType = "تعديل",
            AnnexNumber = "A-1",
            AnnexDate = "1/1/2026",
        });

        var changes = DocumentChangeTracker.Diff(before, doc);

        var row = Assert.Single(changes);
        Assert.Equal("__Col_Annexes", row.FieldKey);
        Assert.Equal("ملاحق السند التنفيذي", row.FieldLabel);
        Assert.Null(row.OldValue);
        Assert.Contains("A-1", row.NewValue);
    }

    [Fact]
    public void Diff_IgnoresEqualValues_TechnicalFields_AndEmptyVsNull()
    {
        var doc = NewDocument();
        doc.ImmediateActions = "";
        var before = DocumentChangeTracker.Capture(doc);

        doc.UpdatedAt = DateTime.UtcNow.AddDays(3);
        doc.BorrowerName = " أحمد "; // فراغ طرفي لا يعد تغييرًا بعد التطبيع
        doc.ImmediateActions = null;  // فارغ ↔ null لا يعد تغييرًا

        var changes = DocumentChangeTracker.Diff(before, doc);

        Assert.DoesNotContain(changes, c => c.FieldKey == nameof(Document.UpdatedAt));
        Assert.DoesNotContain(changes, c => c.FieldKey == nameof(Document.BorrowerName));
        Assert.Empty(changes);
    }

    [Fact]
    public void Diff_ReportsCollectionSignatureChanges_AsSingleReadableRow()
    {
        var doc = NewDocument();
        var before = DocumentChangeTracker.Capture(doc);

        doc.Guarantors.Add(new Guarantor { GuarantorName = "خالد", GuarantorFamily = "زكي" });

        var changes = DocumentChangeTracker.Diff(before, doc);

        var row = Assert.Single(changes);
        Assert.Equal("__Col_Guarantors", row.FieldKey);
        Assert.Equal("الكفلاء", row.FieldLabel);
        Assert.Null(row.OldValue);
        Assert.Contains("خالد زكي", row.NewValue);
    }

    [Fact]
    public void Diff_ReportsAssetIdentityChanges_NumberDistrictAndCase()
    {
        // R1: الحقول التي تُطلق إشعار «تعديل أصل الإنابة» يجب أن تترك صف تدقيق حقلي
        // (قرار المالك D3: تدقيق + إخطار). رقم العقار والمنطقة كانا خارج التوقيع سابقًا.
        var doc = NewDocument();
        doc.Assets.Add(new Asset
        {
            AssetKind = AssetKindCatalog.RealEstate,
            PropertyNumber = "77",
            PropertyDistrict = "المزة",
            CaseNumber = "45/2026",
        });
        var before = DocumentChangeTracker.Capture(doc);

        var asset = doc.Assets.First();
        asset.PropertyNumber = "78";
        asset.PropertyDistrict = "الميدان";

        var changes = DocumentChangeTracker.Diff(before, doc);
        var row = Assert.Single(changes);
        Assert.Equal("__Col_Assets", row.FieldKey);
        Assert.Contains("77", row.OldValue);
        Assert.Contains("المزة", row.OldValue);
        Assert.Contains("78", row.NewValue);
        Assert.Contains("الميدان", row.NewValue);

        // رقم المحضر وحده أيضًا يُسجَّل.
        var beforeCase = DocumentChangeTracker.Capture(doc);
        asset.CaseNumber = "46/2026";
        var caseRow = Assert.Single(DocumentChangeTracker.Diff(beforeCase, doc));
        Assert.Equal("__Col_Assets", caseRow.FieldKey);
        Assert.Contains("45/2026", caseRow.OldValue);
        Assert.Contains("46/2026", caseRow.NewValue);
    }

    [Fact]
    public void Diff_ReportsOtherMovablesDescriptionChange()
    {
        var doc = NewDocument();
        doc.Assets.Add(new Asset
        {
            AssetKind = AssetKindCatalog.OtherMovables,
            MovableDescription = "ثلاجة كهربائية",
        });
        var before = DocumentChangeTracker.Capture(doc);

        doc.Assets.First().MovableDescription = "غسالة";

        var row = Assert.Single(DocumentChangeTracker.Diff(before, doc));
        Assert.Equal("__Col_Assets", row.FieldKey);
        Assert.Contains("ثلاجة كهربائية", row.OldValue);
        Assert.Contains("غسالة", row.NewValue);
    }

    [Fact]
    public void Capture_FormatsBooleans_AndDatesWithTime()
    {
        var doc = NewDocument();
        doc.WasDepositExecuted = true;
        doc.ExecutedDepositDate = new DateTime(2026, 8, 1, 10, 30, 0);

        var snapshot = DocumentChangeTracker.Capture(doc);

        Assert.Equal("نعم", snapshot[nameof(Document.WasDepositExecuted)]);
        Assert.Equal("2026-08-01 10:30:00", snapshot[nameof(Document.ExecutedDepositDate)]);
        Assert.False(snapshot.ContainsKey(nameof(Document.SearchText)));
        Assert.False(snapshot.ContainsKey(nameof(Document.PrintCount)));
    }

    [Fact]
    public void Capture_UnderArabicCulture_FormatsNumericsInvariant()
    {
        // حتمية R0-4: تحت ثقافة بفاصل عشري مختلف (ar-EG: ٫) يجب أن تبقى
        // التنسيقات حتمية. ملاحظة دقيقة: تنسيق الصحيح (int/long) لاتيني أصلًا
        // على .NET (لا استبدال أرقام) فسطرا RegistryId قفل توصيفي، بينما سطر
        // العشرية حارس انحدار حقيقي (بدون Invariant لكانت "2500٫5").
        var current = CultureInfo.CurrentCulture;
        var currentUi = CultureInfo.CurrentUICulture;
        try
        {
            var arabic = new CultureInfo("ar-EG");
            CultureInfo.CurrentCulture = arabic;
            CultureInfo.CurrentUICulture = arabic;

            var doc = NewDocument();
            doc.AmountNumeric = 2500.5m;
            doc.ExecutionApplicants.Add(new ExecutionApplicant { Name = "سامي", Family = "الحمصي" });

            var before = DocumentChangeTracker.Capture(NewDocument());
            var changes = DocumentChangeTracker.Diff(before, doc);
            var byKey = changes.ToDictionary(c => c.FieldKey);

            Assert.Equal("2500.5", byKey[nameof(Document.AmountNumeric)].NewValue);
            Assert.Contains("سامي", byKey["__Col_ExecutionApplicants"].NewValue, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = current;
            CultureInfo.CurrentUICulture = currentUi;
        }
    }

    [Fact]
    public void Capture_ManyGuarantors_TruncatesSignatureToColumnLimit()
    {
        // مع 49 كفيلًا بأسماء طويلة يتجاوز الربط حد العمود (2000) فيُرفض الحفظ
        // على Postgres — فيُقصّ بعلامة استمرار بدل الانهيار عند الحفظ.
        var doc = NewDocument();
        for (var n = 1; n <= PartyLimitsCatalog.MaxGuarantors; n++)
        {
            doc.Guarantors.Add(new Guarantor
            {
                GuarantorNumber = n,
                GuarantorName = new string('ك', 60),
                GuarantorFather = new string('ف', 60),
                GuarantorFamily = new string('ع', 60),
            });
        }

        var snapshot = DocumentChangeTracker.Capture(doc);
        var signature = snapshot["__Col_Guarantors"];

        Assert.NotNull(signature);
        Assert.Equal(DocumentChangeTracker.MaxSignatureLength, signature.Length);
        Assert.EndsWith("…", signature[..^DocumentChangeTracker.SignatureDigestLength]);
        Assert.Matches("^[0-9A-F]{16}$", signature[^DocumentChangeTracker.SignatureDigestLength..]);
    }

    [Fact]
    public void Diff_ChangeBeyondTruncationLimit_IsStillDetected()
    {
        // تعديل يقع بعد حد القص لا يظهر في البادئة المحفوظة؛ بلا بصمة يتطابق التوقيعان
        // فيضيع صفّ التدقيق صامتًا. البصمة تجعله مرئيًا.
        var doc = NewDocument();
        for (var n = 1; n <= PartyLimitsCatalog.MaxGuarantors; n++)
        {
            doc.Guarantors.Add(new Guarantor
            {
                GuarantorNumber = n,
                GuarantorName = new string('ك', 60),
                GuarantorFather = new string('ف', 60),
                GuarantorFamily = new string('ع', 60),
            });
        }

        var before = DocumentChangeTracker.Capture(doc);
        doc.Guarantors.Last().GuarantorFamily = new string('ع', 59) + "ى";
        var after = DocumentChangeTracker.Capture(doc);

        Assert.NotEqual(before["__Col_Guarantors"], after["__Col_Guarantors"]);
        var changes = DocumentChangeTracker.Diff(before, doc);
        Assert.Contains(changes, c => c.FieldKey == "__Col_Guarantors");
    }

    [Fact]
    public void Capture_ShortSignature_NotTruncated()
    {
        var doc = NewDocument();
        doc.Guarantors.Add(new Guarantor { GuarantorName = "خالد", GuarantorFamily = "زكي" });

        var snapshot = DocumentChangeTracker.Capture(doc);

        Assert.Equal("خالد زكي", snapshot["__Col_Guarantors"]);
    }
}
