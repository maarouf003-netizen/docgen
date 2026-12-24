using System.Text.Json;
using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

[Trait("Category", "Unit")]
public sealed class PrecautionarySeizureTests
{
    [Theory]
    [InlineData("احتياطي", true)]
    [InlineData(" احتياطي ", true)]
    [InlineData("احتياطي\u00A0", true)]
    [InlineData("\uFEFFاحتياطي", true)]
    [InlineData("احتياطي\u0085", true)]
    [InlineData("عادي", false)]
    [InlineData("مصرفي", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ContractTypeCatalog_PrecautionaryClassification(string? selector, bool expected)
    {
        Assert.Equal(expected, ContractTypeCatalog.IsPrecautionary(selector));
    }

    [Fact]
    public void ContractTypeCatalog_PrecautionaryIsNotBankingAndIsOrdinaryLike()
    {
        Assert.False(ContractTypeCatalog.IsBanking(ContractTypeCatalog.Precautionary));
        Assert.False(ContractTypeCatalog.IsOrdinary(ContractTypeCatalog.Precautionary));
        Assert.True(ContractTypeCatalog.IsOrdinaryLike(ContractTypeCatalog.Precautionary));
        Assert.True(ContractTypeCatalog.IsOrdinaryLike(ContractTypeCatalog.Ordinary));
        Assert.False(ContractTypeCatalog.IsOrdinaryLike(ContractTypeCatalog.Banking));
        // توافق السلوك القائم: الفارغ/المجهول يبقى مصرفيًا للتوافق.
        Assert.True(ContractTypeCatalog.IsBanking(null));
        Assert.True(ContractTypeCatalog.IsBanking("مجهول"));
        Assert.True(ContractTypeCatalog.IsBanking("مصرفي"));
    }

    [Theory]
    [InlineData("احتياطي", "احتياطي", "قرار حجز احتياطي")]
    [InlineData(" عادي ", "عادي", "عادي")]
    [InlineData("مصرفي", "مصرفي", "مصرفي")]
    [InlineData("", "مصرفي", "مصرفي")]
    [InlineData(null, "مصرفي", "مصرفي")]
    [InlineData("مجهول", "مصرفي", "مصرفي")]
    public void ContractTypeCatalog_ExportAndDisplayLabels(
        string? selector, string expectedExport, string expectedDisplay)
    {
        Assert.Equal(expectedExport, ContractTypeCatalog.ToExportLabel(selector));
        Assert.Equal(expectedDisplay, ContractTypeCatalog.ToDisplayLabel(selector));
    }

    [Theory]
    [InlineData("عادي", true, "عادي")]
    [InlineData(" مصرفي ", true, "مصرفي")]
    [InlineData("عادي\u00A0", true, "عادي")]
    [InlineData("\uFEFFمصرفي", true, "مصرفي")]
    [InlineData("\u0085عادي", true, "عادي")]
    [InlineData("", false, null)]
    [InlineData("   ", false, null)]
    [InlineData(null, false, null)]
    [InlineData("غير صالح", false, "غير صالح")]
    public void PrecautionaryTypeCatalog_ValidateAndNormalize(
        string? value, bool expectedValid, string? expectedNormalized)
    {
        Assert.Equal(expectedValid, PrecautionaryTypeCatalog.IsValid(value));
        Assert.Equal(expectedNormalized, PrecautionaryTypeCatalog.Normalize(value));
    }

    [Fact]
    public void PrecautionaryTypeCatalog_WhitespaceOnlyIsNull()
    {
        Assert.Null(PrecautionaryTypeCatalog.Normalize(" \u00A0\uFEFF "));
        Assert.Null(PrecautionaryTypeCatalog.Normalize(null));
        Assert.Equal(new[] { "عادي", "مصرفي" }, PrecautionaryTypeCatalog.AllValues);
    }

    [Fact]
    public void PrecautionarySeizurePolicy_BlocksInterventionsAndDelegation()
    {
        Assert.False(PrecautionarySeizurePolicy.AllowsInterventions("احتياطي"));
        Assert.False(PrecautionarySeizurePolicy.AllowsDelegation(" احتياطي "));
        Assert.True(PrecautionarySeizurePolicy.AllowsInterventions("عادي"));
        Assert.True(PrecautionarySeizurePolicy.AllowsDelegation("مصرفي"));
        Assert.True(PrecautionarySeizurePolicy.AllowsDelegation(null));
    }

    [Fact]
    public void PrecautionarySeizurePolicy_AllowedStatusChanges_OnlyDraftAndCirculatingToExecuted()
    {
        var executed = ExecutionStatusCatalog.PrecautionaryExecuted;
        foreach (var state in new[] { ExecutionStatusCatalog.DraftFilter, ExecutionStatusCatalog.StateCirculating })
        {
            Assert.Equal(new[] { executed }, PrecautionarySeizurePolicy.AllowedStatusChanges(state).ToArray());
            Assert.True(PrecautionarySeizurePolicy.IsAllowedStatusChange(state, executed));
        }
        foreach (var state in new[]
        {
            executed, ExecutionStatusCatalog.Deferred, ExecutionStatusCatalog.ExecutedBySettlement,
            ExecutionStatusCatalog.ExecutedForcibly, ExecutionStatusCatalog.DelegationExecuted,
            ExecutionStatusCatalog.Recovered, ExecutionStatusCatalog.StateStruckOff,
        })
        {
            Assert.Empty(PrecautionarySeizurePolicy.AllowedStatusChanges(state));
            Assert.False(PrecautionarySeizurePolicy.IsAllowedStatusChange(state, executed));
        }
        Assert.True(PrecautionarySeizurePolicy.AllowsRevert(executed));
        Assert.False(PrecautionarySeizurePolicy.AllowsRevert(ExecutionStatusCatalog.StateCirculating));
        Assert.False(PrecautionarySeizurePolicy.AllowsRevert(ExecutionStatusCatalog.DraftFilter));
    }

    [Fact]
    public void ExecutionStatusCatalog_PrecautionaryExecuted_StateAndResolve()
    {
        Assert.Equal("منفذ", ExecutionStatusCatalog.PrecautionaryExecuted);
        Assert.Contains(ExecutionStatusCatalog.PrecautionaryExecuted, ExecutionStatusCatalog.ValidStatuses);
        Assert.Contains(ExecutionStatusCatalog.PrecautionaryExecuted, ExecutionStatusCatalog.OrderedStatusesWithStruckOff);
        Assert.Equal(ExecutionStatus.PrecautionaryExecuted,
            ExecutionStatusCatalog.Classify(ExecutionStatusCatalog.PrecautionaryExecuted));
        Assert.Equal("منفذ", ExecutionStatusCatalog.ToLabel(ExecutionStatus.PrecautionaryExecuted));
        Assert.Equal("منفذ", ExecutionStatusCatalog.CurrentState(false, ExecutionStatusCatalog.PrecautionaryExecuted, null));
        Assert.True(ExecutionStatusCatalog.IsExecuted(ExecutionStatusCatalog.PrecautionaryExecuted, null));
        // لا تُفتح الحالة الجديدة لآلة الطالبة العادية.
        Assert.DoesNotContain(ExecutionStatusCatalog.PrecautionaryExecuted,
            ExecutionStatusCatalog.AllowedStatusChanges(ExecutionStatusCatalog.DraftFilter));
        Assert.DoesNotContain(ExecutionStatusCatalog.PrecautionaryExecuted,
            ExecutionStatusCatalog.AllowedStatusChanges(ExecutionStatusCatalog.StateCirculating));
    }

    [Fact]
    public void OccurrenceTypeCatalog_ExecutedEntry()
    {
        Assert.Contains(OccurrenceTypeCatalog.Executed, OccurrenceTypeCatalog.ValidTypes);
        Assert.Equal("منفذ", OccurrenceTypeCatalog.ToLabel(OccurrenceTypeCatalog.Executed));
        Assert.True(OccurrenceTypeCatalog.IsStatusChange(OccurrenceTypeCatalog.Executed));
        Assert.True(OccurrenceTypeCatalog.Executed.Length <= 30);
    }

    [Fact]
    public void ClassifierAndResolver_KnowsPrecautionaryExecuted()
    {
        var classification = DocumentStatsBucketClassifier.Classify(
            isDraft: false,
            execStatus: ExecutionStatusCatalog.PrecautionaryExecuted,
            execSubStatus: null,
            generalEntitySide: GeneralEntitySideCatalog.Applicant,
            executedStatus: null);
        Assert.Equal(DocumentStatsBucket.Executed, classification.Bucket);
        Assert.Equal("منفذ", DocumentStatusResolver.Resolve(new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted,
        }));
    }

    [Fact]
    public void EffectiveDates_PrecautionaryExecuted_UsesPrecautionaryExecutionDate()
    {
        var date = new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc);
        var doc = new Document
        {
            PrecautionaryExecutionDate = date,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
        };
        Assert.Equal(date,
            DocumentStatusEffectiveDates.ForApplicantStatus(doc, ExecutionStatusCatalog.PrecautionaryExecuted));
    }

    [Fact]
    public void InterventionAndDelegationRules_RejectPrecautionary()
    {
        var doc = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = ContractTypeCatalog.Precautionary,
            NeedsRegistration = false,
            IsDraft = false,
            ExecStatus = "",
        };
        var intervention = Assert.Throws<ArgumentException>(() =>
            DocumentInterventionRules.EnsureSupportedSide(doc));
        Assert.Equal("لا يمكن إضافة متدخل على قرار حجز احتياطي", intervention.Message);

        var delegation = Assert.Throws<ArgumentException>(() =>
            DocumentDelegationService.ValidateSourceForDelegation(doc));
        Assert.Equal("لا تجوز الإنابة على قرار حجز احتياطي", delegation.Message);

        var ordinary = new Document
        {
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = ContractTypeCatalog.Ordinary,
            NeedsRegistration = false,
            IsDraft = false,
            ExecStatus = "",
        };
        DocumentInterventionRules.EnsureSupportedSide(ordinary);
        DocumentDelegationService.ValidateSourceForDelegation(ordinary);
    }

    [Fact]
    public void Validator_CreatePrecautionary_RequiresApplicantAndType()
    {
        var missingType = CreateRequest("احتياطي", null, "applicant");
        var ex = Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(missingType, existing: null));
        Assert.Equal("اختر نوع الحجز الاحتياطي: عادي أو مصرفي", ex.Message);

        var invalidType = CreateRequest("احتياطي", "مجهول", "applicant");
        Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(invalidType, existing: null));

        var nonApplicant = CreateRequest("احتياطي", "عادي", "executed");
        var exSide = Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(nonApplicant, existing: null));
        Assert.Equal("نوع السند «احتياطي» متاح فقط لملف «الجهة العامة طالبة التنفيذ»", exSide.Message);

        var nonPrecautionaryWithType = CreateRequest("مصرفي", "عادي", "applicant");
        var exExtra = Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(nonPrecautionaryWithType, existing: null));
        Assert.Equal("نوع الحجز الاحتياطي يُحدَّد فقط عند اختيار نوع السند «احتياطي»", exExtra.Message);

        var valid = CreateRequest(" احتياطي ", " مصرفي ", "applicant");
        valid.LawsuitBaseNumber = " ١٢٣/٢٠٢٦ ";
        DocumentValidator.ValidatePrecautionary(valid, existing: null);
        Assert.Equal("مصرفي", valid.PrecautionaryType);
        Assert.Equal("123/2026", valid.LawsuitBaseNumber);

        var nonPrecautionaryWithLawsuitBase = CreateRequest("مصرفي", null, "applicant");
        nonPrecautionaryWithLawsuitBase.LawsuitBaseNumber = "123/2026";
        var exLawsuitBase = Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(nonPrecautionaryWithLawsuitBase, existing: null));
        Assert.Equal("رقم أساس الدعوى يُحدَّد فقط عند اختيار نوع السند «احتياطي»", exLawsuitBase.Message);
    }

    [Fact]
    public void Validator_UpdatePrecautionary_LocksConversionInBothDirections()
    {
        var storedPrecautionary = new Document { ContractTypeSelector = "احتياطي", GeneralEntitySide = "applicant" };
        var storedOrdinary = new Document { ContractTypeSelector = "عادي", GeneralEntitySide = "applicant" };

        var convert = CreateRequest("احتياطي", "عادي", "applicant");
        var exConvert = Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(convert, storedOrdinary));
        Assert.Equal("لا يمكن تحويل ملف قائم إلى نوع السند «احتياطي» — يُنشأ الملف احتياطيًا منذ الإدخال",
            exConvert.Message);

        var leave = CreateRequest("عادي", null, "applicant");
        var exLeave = Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(leave, storedPrecautionary));
        Assert.Equal("لا يمكن تغيير نوع السند لملف «احتياطي» بعد إنشائه", exLeave.Message);

        // تعديل نوع الحجز بين عادي/مصرفي مسموح لملف احتياطي.
        var changeKind = CreateRequest("احتياطي", "مصرفي", "applicant");
        changeKind.LawsuitBaseNumber = " 45 ";
        DocumentValidator.ValidatePrecautionary(changeKind, storedPrecautionary);
        Assert.Equal("مصرفي", changeKind.PrecautionaryType);
        Assert.Equal("45", changeKind.LawsuitBaseNumber);

        // ملف عادي لا يقبل رقم أساس الدعوى، ويغيّر بين عادي/مصرفي كما كان.
        var ordinaryToBanking = CreateRequest("مصرفي", null, "applicant");
        ordinaryToBanking.LawsuitBaseNumber = "45";
        var exOrdinaryLawsuitBase = Assert.Throws<ArgumentException>(() =>
            DocumentValidator.ValidatePrecautionary(ordinaryToBanking, storedOrdinary));
        Assert.Equal("رقم أساس الدعوى يُحدَّد فقط عند اختيار نوع السند «احتياطي»", exOrdinaryLawsuitBase.Message);

        var ordinaryPlain = CreateRequest("مصرفي", null, "applicant");
        DocumentValidator.ValidatePrecautionary(ordinaryPlain, storedOrdinary);
        Assert.Null(ordinaryPlain.PrecautionaryType);
        Assert.Null(ordinaryPlain.LawsuitBaseNumber);
    }

    [Fact]
    public void Validator_ValidateExecutedRequest_RejectsPrecautionary()
    {
        var request = CreateRequest("احتياطي", "عادي", "executed");
        request.FileNumber = "1";
        request.FileYear = "2026";
        var ex = Assert.Throws<ArgumentException>(() => DocumentValidator.ValidateExecutedRequest(request));
        Assert.Contains("لا مصرفي ولا احتياطي", ex.Message);
    }

    [Fact]
    public void UpsertMapper_StoresPrecautionaryTypeAndInclusionAmounts()
    {
        var doc = new Document { GeneralEntitySide = GeneralEntitySideCatalog.Applicant };
        var request = CreateRequest(" احتياطي ", " عادي ", "applicant");
        request.LawsuitBaseNumber = " ١٢٣/٢٠٢٦ ";
        request.InclusionNotes = "ملاحظة تُحفظ للاحتياطي";
        request.InclusionAmountNumeric = 500m;
        request.InclusionCurrency = "ليرة سورية";
        request.AmountNumeric = 999m;
        request.Guarantors = new();
        request.Assets = new();
        request.BorrowerHeirs = new();
        request.ExecutionApplicants = new();
        request.ExecutedPublicEntities = new();
        request.ExecutedNaturalPersons = new();
        request.ApplicantPublicEntities = new();
        request.IntervenerPublicEntities = new();
        request.IntervenerParties = new();

        DocumentUpsertMapper.ApplyRequest(doc, request);

        Assert.Equal("احتياطي", doc.ContractTypeSelector);
        Assert.Equal("عادي", doc.PrecautionaryType);
        Assert.Equal("123/2026", doc.LawsuitBaseNumber);
        Assert.Equal("ملاحظة تُحفظ للاحتياطي", doc.InclusionNotes);
        Assert.Equal(500m, doc.InclusionAmountNumeric);
        Assert.Equal(999m, doc.AmountNumeric);
    }

    [Fact]
    public void HistoricalEngine_ComputesPrecautionaryCardAndExcludesFromBinarySplit()
    {
        var doc = new Document
        {
            Id = 1,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "احتياطي",
            PrecautionaryType = "عادي",
            IsDraft = false,
            CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            RegistrationDate = new DocumentRegistrationDate
            {
                DateParsed = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            },
            InclusionAmountNumeric = 100m,
            InclusionCurrency = "ليرة سورية",
            ExecStatus = "",
        };
        var history = new List<DocumentStatusHistory>
        {
            new()
            {
                DocumentId = 1,
                EffectiveDate = new DateOnly(2026, 6, 1),
                ToBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
                ToExecStatus = "",
                Side = GeneralEntitySideCatalog.Applicant,
                Details = JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["contractTypeSelector"] = "احتياطي",
                    ["precautionaryType"] = "عادي",
                }),
            },
        };
        var stats = EndOfPeriodStatsEngine.ComputeManager(
            [new HistoricalDocumentBundle(doc, history)],
            StatsPeriod.Yearly,
            new DateTime(2026, 1, 1),
            new DateTime(2027, 1, 1),
            TimeZoneInfo.Utc);

        var precautionary = Assert.IsType<ManagerPrecautionaryStatsDto>(stats.Precautionary);
        Assert.Equal(1, precautionary.RegisteredCount);
        Assert.Equal(1, precautionary.RegisteredOrdinary.Count);
        Assert.Equal(0, precautionary.RegisteredBanking.Count);
        Assert.Equal(100m, Assert.Single(precautionary.RegisteredOrdinary.Amounts).Amount);
        Assert.Equal(0, precautionary.DraftCount);
        Assert.Equal(1, precautionary.CirculatingCount);
        Assert.Equal(0, precautionary.ExecutedCount);
        Assert.Equal(0, stats.CirculatingSplit.OrdinaryCount);
        Assert.Equal(0, stats.CirculatingSplit.BankingCount);
        Assert.Equal(100m, Assert.Single(stats.TotalAmounts).Amount);
        Assert.Equal(1, stats.RegisteredFiles);
        Assert.Equal(1, stats.RegisteredSplit!.Applicant.Count);
    }

    [Fact]
    public void HistoricalEngine_PrecautionaryExecutedAtEndOfPeriod()
    {
        var doc = new Document
        {
            Id = 2,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "احتياطي",
            PrecautionaryType = "مصرفي",
            IsDraft = false,
            CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            RegistrationDate = new DocumentRegistrationDate
            {
                DateParsed = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            },
            InclusionAmountNumeric = 250m,
            InclusionCurrency = "دولار أمريكي",
            ExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted,
            PrecautionaryExecutionDate = new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc),
        };
        var details = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["contractTypeSelector"] = "احتياطي",
            ["precautionaryType"] = "مصرفي",
        });
        var history = new List<DocumentStatusHistory>
        {
            new()
            {
                DocumentId = 2,
                EffectiveDate = new DateOnly(2026, 6, 1),
                ToBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
                ToExecStatus = "",
                Side = GeneralEntitySideCatalog.Applicant,
                Details = details,
            },
            new()
            {
                DocumentId = 2,
                EffectiveDate = new DateOnly(2026, 8, 15),
                FromBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
                ToBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Executed),
                ToExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted,
                Side = GeneralEntitySideCatalog.Applicant,
                Details = details,
            },
        };
        var stats = EndOfPeriodStatsEngine.ComputeManager(
            [new HistoricalDocumentBundle(doc, history)],
            StatsPeriod.Yearly,
            new DateTime(2026, 1, 1),
            new DateTime(2027, 1, 1),
            TimeZoneInfo.Utc);

        var precautionary = Assert.IsType<ManagerPrecautionaryStatsDto>(stats.Precautionary);
        Assert.Equal(1, precautionary.RegisteredCount);
        Assert.Equal(1, precautionary.RegisteredBanking.Count);
        Assert.Equal(250m, Assert.Single(precautionary.RegisteredBanking.Amounts).Amount);
        Assert.Equal(1, precautionary.ExecutedCount);
        Assert.Equal(0, precautionary.CirculatingCount);
        Assert.Equal(0, stats.SettledCount);
        Assert.Equal(0, stats.ForcibleCount);
        Assert.Equal(0, stats.ExecutedTotal);
    }

    [Fact]
    public void HistoricalEngine_LegacySnapshotWithoutClassificationFallsBackToDocument()
    {
        var doc = new Document
        {
            Id = 3,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "احتياطي",
            PrecautionaryType = "مصرفي",
            IsDraft = false,
            CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            RegistrationDate = new DocumentRegistrationDate
            {
                DateParsed = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            },
            InclusionAmountNumeric = 50m,
            InclusionCurrency = "دولار أمريكي",
            ExecStatus = "",
        };
        // لقطة قديمة بلا مفاتيح التصنيف: الرجوع إلى المستند الحالي (نوع السند/نوع الحجز).
        var history = new List<DocumentStatusHistory>
        {
            new()
            {
                DocumentId = 3,
                EffectiveDate = new DateOnly(2026, 6, 1),
                ToBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
                ToExecStatus = "",
                Side = GeneralEntitySideCatalog.Applicant,
                Details = null,
            },
        };
        var stats = EndOfPeriodStatsEngine.ComputeManager(
            [new HistoricalDocumentBundle(doc, history)],
            StatsPeriod.Yearly,
            new DateTime(2026, 1, 1),
            new DateTime(2027, 1, 1),
            TimeZoneInfo.Utc);

        var precautionary = Assert.IsType<ManagerPrecautionaryStatsDto>(stats.Precautionary);
        Assert.Equal(1, precautionary.RegisteredCount);
        Assert.Equal(1, precautionary.RegisteredBanking.Count);
        Assert.Equal(0, precautionary.RegisteredOrdinary.Count);
        Assert.Equal(50m, Assert.Single(precautionary.RegisteredBanking.Amounts).Amount);
        Assert.Equal(0, stats.CirculatingSplit.BankingCount);
        Assert.Equal(0, stats.CirculatingSplit.OrdinaryCount);
        Assert.Equal(50m, Assert.Single(stats.TotalAmounts).Amount);
        Assert.Equal(1, stats.RegisteredFiles);
        Assert.Equal(1, stats.RegisteredSplit!.Applicant.Count);
    }

    [Fact]
    public void HistoricalEngine_ReferredPrecautionary_ExcludedFromReferredBinarySplit()
    {
        var doc = new Document
        {
            Id = 4,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            ContractTypeSelector = "احتياطي",
            PrecautionaryType = "مصرفي",
            IsDraft = false,
            CreatedAt = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            RegistrationDate = new DocumentRegistrationDate
            {
                DateParsed = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            },
            InclusionAmountNumeric = 75m,
            InclusionCurrency = "ليرة سورية",
            ExecStatus = "",
        };
        var details = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["contractTypeSelector"] = "احتياطي",
            ["precautionaryType"] = "مصرفي",
            ["inclusionAmount"] = "75",
            ["inclusionAmountCurrency"] = "ليرة سورية",
        });
        var history = new List<DocumentStatusHistory>
        {
            new()
            {
                DocumentId = 4,
                EffectiveDate = new DateOnly(2026, 6, 1),
                ToBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
                ToExecStatus = "",
                Side = GeneralEntitySideCatalog.Applicant,
                Details = details,
            },
            new()
            {
                DocumentId = 4,
                EffectiveDate = new DateOnly(2026, 7, 1),
                FromBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.Circulating),
                ToBucket = DocumentStatsBucketCatalog.Key(DocumentStatsBucket.ReferredToStart),
                FromExecStatus = "",
                ToExecStatus = ExecutionStatusCatalog.ReferredToStart,
                Side = GeneralEntitySideCatalog.Applicant,
                Details = details,
            },
        };
        var stats = EndOfPeriodStatsEngine.ComputeManager(
            [new HistoricalDocumentBundle(doc, history)],
            StatsPeriod.Yearly,
            new DateTime(2026, 1, 1),
            new DateTime(2027, 1, 1),
            TimeZoneInfo.Utc);

        Assert.Equal(1, stats.ReferredToStartCount);
        // كالمسار الحي (`AggregateManagerStats.AccumulateContract`): لا يدخل التفصيل الثنائي.
        Assert.Equal(0, stats.ReferredSplit!.BankingCount);
        Assert.Equal(0, stats.ReferredSplit.OrdinaryCount);
        Assert.Empty(stats.ReferredSplit.BankingAmounts);
        Assert.Empty(stats.ReferredSplit.OrdinaryAmounts);
        Assert.Equal(1, stats.Precautionary!.RegisteredCount);
    }

    [Fact]
    public void ExecutedPrecautionaryIdentityGuard_RejectsClearingEitherFieldAndAllowsArabicDigits()
    {
        Document Executed(string? number, string? year) => new()
        {
            ContractTypeSelector = ContractTypeCatalog.Precautionary,
            ExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted,
            FileNumber = number,
            FileYear = year,
        };

        // كل حقل كان غير فارغ لا يُفرَّغ منفردًا (حتى لو كان الحقل الآخر فارغًا).
        Assert.True(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            Executed("123", "2026"), new DocumentUpsertRequest { FileNumber = "", FileYear = "2026" }));
        Assert.True(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            Executed("123", "2026"), new DocumentUpsertRequest { FileNumber = "123", FileYear = " " }));
        Assert.True(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            Executed("123", null), new DocumentUpsertRequest { FileNumber = "", FileYear = "" }));
        Assert.True(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            Executed(null, "2026"), new DocumentUpsertRequest { FileNumber = "", FileYear = "" }));

        // الأرقام العربية تُطبَّع فلا تُعتبر تفريغًا، وتعديل الرقم/السنة مسموح.
        Assert.False(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            Executed("123", "2026"), new DocumentUpsertRequest { FileNumber = "١٢٣", FileYear = "٢٠٢٦" }));
        Assert.False(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            Executed("123", "2026"), new DocumentUpsertRequest { FileNumber = "456", FileYear = "2026" }));

        // ملف منفذ لم يحمل هوية أصلًا يُعدَّل بحرية (لم يُفرَّغ شيء)، وغير الاحتياطي خارج الحارس.
        Assert.False(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            Executed(null, null), new DocumentUpsertRequest { FileNumber = "", FileYear = "" }));
        Assert.False(DocumentValidator.ClearsExecutedPrecautionaryIdentity(
            new Document
            {
                ContractTypeSelector = ContractTypeCatalog.Ordinary,
                ExecStatus = ExecutionStatusCatalog.PrecautionaryExecuted,
                FileNumber = "123",
                FileYear = "2026",
            },
            new DocumentUpsertRequest { FileNumber = "", FileYear = "" }));
    }

    [Fact]
    public void Excel_IncludesContractTypeColumnWithRawLabels()
    {
        var service = new ExcelExportService();
        foreach (var (selector, expected) in new[]
        {
            ("احتياطي", "احتياطي"), ("عادي", "عادي"), ("مصرفي", "مصرفي"), ((string?)null, "مصرفي"),
        })
        {
            var row = new DocumentExportRow { ContractTypeSelector = selector, Court = "دمشق" };
            using var stream = service.BuildDocumentsWorkbook([row], includeAdministrativeBranch: false, includeAssignedLawyer: false);
            using var doc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(stream, false);
            var rows = doc.WorkbookPart!.WorksheetParts.First().Worksheet!.GetFirstChild<DocumentFormat.OpenXml.Spreadsheet.SheetData>()!
                .Elements<DocumentFormat.OpenXml.Spreadsheet.Row>().ToList();
            var headers = rows[0].Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(c => c.InlineString?.Text?.Text ?? string.Empty).ToList();
            var values = rows[1].Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(c => c.InlineString?.Text?.Text ?? string.Empty).ToList();
            var index = headers.IndexOf("نوع السند");
            Assert.True(index >= 0);
            Assert.Equal(expected, values[index]);

            using var portalStream = service.BuildPortalWorkbook(
                [new PortalWorkbookRow(new DocumentResponse { ContractTypeSelector = selector }, Array.Empty<PortalScopeEntryDto>())]);
            using var portalDoc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(portalStream, false);
            var portalRows = portalDoc.WorkbookPart!.WorksheetParts.First().Worksheet!
                .GetFirstChild<DocumentFormat.OpenXml.Spreadsheet.SheetData>()!
                .Elements<DocumentFormat.OpenXml.Spreadsheet.Row>().ToList();
            var portalHeaders = portalRows[0].Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(c => c.InlineString?.Text?.Text ?? string.Empty).ToList();
            var portalValues = portalRows[1].Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(c => c.InlineString?.Text?.Text ?? string.Empty).ToList();
            var portalIndex = portalHeaders.IndexOf("نوع السند");
            Assert.True(portalIndex >= 0);
            Assert.Equal(expected, portalValues[portalIndex]);
        }
    }

    private static DocumentUpsertRequest CreateRequest(string contractTypeSelector, string? precautionaryType, string side) => new()
    {
        ContractTypeSelector = contractTypeSelector,
        PrecautionaryType = precautionaryType,
        GeneralEntitySide = side,
    };
}
