using DocGenerator.Application.Rendering;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;

namespace DocGenerator.Application.Tests;

public class DocumentContextBuilderTests : PostgresDbTest
{
    private readonly DocumentRepository _repository;
    private readonly DocumentContextBuilder _builder;

    public DocumentContextBuilderTests()
    {
        _repository = new DocumentRepository(_db);
        _builder = new DocumentContextBuilder(TestClock.Provider, TestClock.TimeZone);
    }

    private async Task<Dictionary<string, object>> BuildContextAsync(
        int id,
        string templateCode,
        int recipient = 0,
        int[]? estateIds = null,
        int heirId = 0)
    {
        var doc = await _repository.GetForGenerationAsync(id)
            ?? throw new KeyNotFoundException($"المستند غير موجود: {id}");
        return _builder.BuildContext(doc, templateCode, recipient, estateIds, heirId);
    }


    private async Task<int> AddAsync(Document doc)
    {
        if (doc.CreatedById == 0)
        {
            if (!_db.Users.Any(u => u.Id == 1))
            {
                // علاقة المحامي المختص إلزامية: نضمن وجود مالك صالح قبل إدراج الملف.
                // الدور الافتراضي (محامٍ) بلا فرع حالة محرّمة بالقيد، فالمالك
                // الشكلي هنا مشرف (بلا فرع بالتصميم) — الدور لا يؤثر في بناء السياق.
                _db.Users.Add(new User { Username = "seeded", FullName = "مالك افتراضي", Role = UserRole.Manager, PasswordHash = "x" });
                await _db.SaveChangesAsync();
            }
            doc.CreatedById = 1;
        }
        _db.Documents.Add(doc);
        await _db.SaveChangesAsync();
        return doc.Id;
    }

    [PostgresFact]
    public async Task BuildContext_BankingContract_SetsBaseAndContainFields()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddress = "المزة",
            BorrowerAddressType = "موطن مختار",
            AmountWords = "خمسمئة ألف ليرة سورية",
            ContractType = "تعهد",
            ContractTypeSelector = "مصرفي",
            Applicant = "المدير العام",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    GuarantorAddress = "حلب",
                    AddressType = "موطن مختار",
                },
            },
        });

        var ctx = await BuildContextAsync(id, "001");

        Assert.Equal("دمشق", ctx["court"]);
        Assert.Equal("دائرة تنفيذ دمشق", ctx["court_with_prefix"]);
        Assert.Equal("تعهد", ctx["contract_type"]);
        Assert.Equal("المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة", ctx["applicant"]);
        Assert.Contains("التزام الجهة المنفذ عليها بدفع مبلغ خمسمئة ألف ليرة سورية مع توابعه القانونية", (string)ctx["contain"]);
        Assert.Contains("الزامك بدفع مبلغ", (string)ctx["contain_notice"]);
        Assert.Equal("خمسمئة ألف ليرة سورية", ctx["amount_words_record"]);

        var singular = (string)ctx["execution_debtor_and_its_adress"];
        Assert.Contains("أحمد خالد الخطيب", singular);
        Assert.Contains("متخذا موطنا مختارا: المزة", singular);

        var rich = (string)ctx["execution_debtors_and_its_adresses"];
        Assert.Contains("<w:b/>", rich);
        Assert.Contains("أحمد خالد الخطيب", rich);
        Assert.Contains("سمير حسن علي", rich);
        Assert.Contains("متخذا موطنا مختارا حلب", rich);

        Assert.Equal("سمير", ctx["guarantor_1_name"]);
        Assert.Equal("موطناً مختاراً حلب", ctx["guarantor_1_address"]);

        Assert.Equal(string.Empty, ctx["guarantor_2_name"]);

        // قالب 001/002: اسم المقترض يُفصَل ضمن borrower_address الغني
        Assert.Equal(string.Empty, ctx["borrower_name"]);
        Assert.Contains("<w:b/>", (string)ctx["borrower_address"]);
    }

    [PostgresFact]
    public async Task BuildContext_OrdinaryContract_UsesInclusionForContain()
    {
        var id = await AddAsync(new Document
        {
            Court = "حلب",
            BorrowerName = "زيد",
            ContractTypeSelector = "عادي",
            ContractType = "تنفيذ محرر",
            InclusionText = "بتنفيذ السند",
            InclusionAmountWords = "مئة ألف ليرة",
        });

        var ctx = await BuildContextAsync(id, "002");

        Assert.Equal("قرار تنفيذ محرر", ctx["contract_type"]);
        Assert.Equal("بتنفيذ السند و دفع مبلغ مئة ألف ليرة مع فوائده القانونية", ctx["contain"]);
        Assert.Equal(string.Empty, ctx["amount_words"]);
    }

    [PostgresFact]
    public async Task BuildContext_OrdinarySelectorWithUnicodeWhitespace_IsTreatedAsOrdinary()
    {
        var id = await AddAsync(new Document
        {
            Court = "حلب",
            BorrowerName = "زيد",
            ContractTypeSelector = "عادي\u00A0",
            ContractType = "تنفيذ محرر",
            InclusionText = "بتنفيذ السند",
            InclusionAmountWords = "مئة ألف ليرة",
        });

        var ctx = await BuildContextAsync(id, "002");

        // دلالة القراءة موحّدة مع مسار الكتابة: الفراغ غير المرئي لا يقلب السند مصرفيًا،
        // والقيمة المعروضة للقالب مطبَّعة (بلا الفراغ العالق).
        Assert.Equal("عادي", ctx["contract_type_selector"]);
        Assert.Equal("قرار تنفيذ محرر", ctx["contract_type"]);
        Assert.Equal("بتنفيذ السند و دفع مبلغ مئة ألف ليرة مع فوائده القانونية", ctx["contain"]);
        Assert.Equal(string.Empty, ctx["amount_words"]);
    }

    [PostgresFact]
    public async Task BuildContext_NoticeTemplate_UsesContainNotice()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
        });

        var ctx = await BuildContextAsync(id, "003");

        Assert.Contains("الزامك بدفع مبلغ مليون ليرة", (string)ctx["contain"]);
    }

    [PostgresFact]
    public async Task BuildContext_Seizure_SetsReferenceKeys()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddress = "المزة",
            BorrowerAddressType = "موطن مختار",
            AmountWords = "مئة ألف ليرة سورية",
            ContractTypeSelector = "مصرفي",
            Applicant = "المدير العام",
            FileNumber = "520",
            FileType = "أساس",
            FileYear = "2026",
            SeizureDate = "15/03/2025",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    GuarantorAddress = "حلب",
                    AddressType = "موطن مختار",
                },
            },
        });

        var ctx = await BuildContextAsync(id, "004");

        Assert.Equal("15/03/2025", ctx[DocumentTemplateKeys.SeizureDate]);
        Assert.Equal("مئة ألف ليرة سورية", ctx[DocumentTemplateKeys.SeizureAmountWords]);
        Assert.Equal(
            "أحمد خالد الخطيب، سمير حسن علي",
            ctx[DocumentTemplateKeys.ExecutionDebtorsNames]);
        Assert.Equal(
            "المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            ctx[DocumentTemplateKeys.ApplicantParties]);
        Assert.Equal(
            TestClock.CurrentYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ctx[DocumentTemplateKeys.CurrentYear]);
        // مفاتيح القالب القديم (الجدول 1..50) لم تعد تُولَّد.
        Assert.False(ctx.ContainsKey("seizure_date1"));
        Assert.False(ctx.ContainsKey("court_with_prefix1"));
    }

    [PostgresFact]
    public async Task BuildContext_Seizure_CurrentYear_IsGenerationYearNotFileYear()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            FileNumber = "520",
            FileType = "أساس",
            FileYear = "2020",
            ContractTypeSelector = "مصرفي",
            AmountWords = "مئة ألف ليرة",
        });

        var ctx = await BuildContextAsync(id, "004");

        Assert.Equal(
            TestClock.CurrentYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ctx[DocumentTemplateKeys.CurrentYear]);
        // سنة الملف تبقى كما هي للمفاتيح العامة؛ قالب 004 يعرض سنة التوليد فقط.
        Assert.Equal("2020", ctx[DocumentTemplateKeys.FileYear]);
    }

    [PostgresFact]
    public async Task BuildContext_Seizure_GappedGuarantorNumbers_OmittedFromNames()
    {
        // أرقام الكفلاء هوية مستقرة: حذف أوسط (مصرفي) يترك فراغًا (1، 3) —
        // الأسماء تُسرد بترتيب أرقام الكفلاء الفعلية بلا فواصل/خانات فارغة.
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            FileNumber = "520",
            FileType = "أساس",
            SeizureDate = "15/03/2025",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    GuarantorAddress = "حلب",
                    AddressType = "موطن مختار",
                },
                new()
                {
                    GuarantorNumber = 3,
                    GuarantorName = "كريم",
                    GuarantorFather = "ناصر",
                    GuarantorFamily = "سالم",
                    GuarantorAddress = "حمص",
                    AddressType = "موطن مختار",
                },
            },
        });

        var ctx = await BuildContextAsync(id, "004");

        Assert.Equal("15/03/2025", ctx[DocumentTemplateKeys.SeizureDate]);
        Assert.Equal(
            "أحمد خالد الخطيب، سمير حسن علي، كريم ناصر سالم",
            ctx[DocumentTemplateKeys.ExecutionDebtorsNames]);
        Assert.Equal(string.Empty, ctx["guarantor_2_name"]);
        Assert.Equal("كريم", ctx["guarantor_3_name"]);
        Assert.False(ctx.ContainsKey("seizure_date3"));
    }

    [PostgresFact]
    public async Task BuildContext_Seizure_Ordinary_UsesInclusionAmountWords()
    {
        var id = await AddAsync(new Document
        {
            Court = "حلب",
            BorrowerName = "زيد",
            ContractTypeSelector = "عادي",
            ContractType = "محكمة البداية المدنية",
            AmountWords = "مبلغ مصرفي غير مستعمل",
            InclusionAmountWords = "مئتا ألف ليرة",
            SeizureDate = "2/8/2026",
        });

        var ctx = await BuildContextAsync(id, "004");

        Assert.Equal("2/8/2026", ctx[DocumentTemplateKeys.SeizureDate]);
        Assert.Equal("مئتا ألف ليرة", ctx[DocumentTemplateKeys.SeizureAmountWords]);
        Assert.Equal("زيد", ctx[DocumentTemplateKeys.ExecutionDebtorsNames]);
    }

    [PostgresFact]
    public async Task BuildContext_NotFound_ThrowsKeyNotFound()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => BuildContextAsync(999, "001"));
    }

    [PostgresFact]
    public async Task BuildContext_ManyGuarantors_FillsDynamicSlotsBeyondFive()
    {
        // انحدار السقف القديم (1..5): 6 كفلاء يملؤون الخانة السادسة ويظهرون في أسماء المنفذ عليهم.
        var guarantors = Enumerable.Range(1, 6).Select(n => new Guarantor
        {
            GuarantorNumber = n,
            GuarantorName = $"كفيل{n}",
            GuarantorFather = "أب",
            GuarantorFamily = "عائلة",
            GuarantorAddress = "حلب",
            AddressType = "موطن مختار",
        }).ToList();
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            ContractTypeSelector = "مصرفي",
            AmountWords = "مئة ألف ليرة سورية",
            FileNumber = "520",
            FileType = "أساس",
            SeizureDate = "15/03/2025",
            Guarantors = guarantors,
        });

        var ctx = await BuildContextAsync(id, "004");

        Assert.Equal("كفيل6", ctx["guarantor_6_name"]);
        Assert.Equal("15/03/2025", ctx[DocumentTemplateKeys.SeizureDate]);
        Assert.Equal("مئة ألف ليرة سورية", ctx[DocumentTemplateKeys.SeizureAmountWords]);
        var names = (string)ctx[DocumentTemplateKeys.ExecutionDebtorsNames];
        Assert.StartsWith("أحمد خالد الخطيب، كفيل1 أب عائلة", names);
        Assert.Contains("كفيل6", names);
        Assert.Equal(7, names.Split("، ").Length);
        var rich = (string)ctx["execution_debtors_and_its_adresses"];
        Assert.Contains("كفيل6", rich);
        var plain = (string)ctx["execution_debtors"];
        Assert.Contains("كفيل6", plain);
    }

    [PostgresFact]
    public async Task BuildContext_CurrentYearBaseNumber_ReplacesFileNumber()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            FileNumber = "520",
            FileYear = "2026",
            FileType = "حقوق",
        });
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = id,
            Year = TestClock.Today.Year,
            BaseNumber = "1500",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var ctx = await BuildContextAsync(id, "001");

        Assert.Equal("1500", ctx["file_number"]);
        Assert.Equal("1500/2026", ctx["file_number_full"]);
    }

    [PostgresFact]
    public async Task BuildContext_PreviousYearBaseNumber_IsEffective()
    {
        // القاعدة الجديدة «الأحدث هو المعتبر»: رقمُ سنةٍ سابقة (أصغر من أو يساوي سنة قيد الملف)
        // يحل محل رقم الملف — فخلافًا للقاعدة القديمة (سنة الحالية فقط) تُعتبر أرقام السنوات السابقة.
        var previousYear = TestClock.Today.Year - 1;
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            FileNumber = "520",
            FileYear = "2026",
            FileType = "حقوق",
        });
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = id,
            Year = previousYear,
            BaseNumber = "900",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var ctx = await BuildContextAsync(id, "001");

        Assert.Equal("900", ctx["file_number"]);
        Assert.Equal($"900/{previousYear}", ctx["file_number_full"]);
        // سنة الرقم المرافقة من السجل نفسه — لا سنة القيد الأصلية «2026».
        Assert.Equal(previousYear.ToString(), ctx["file_year"]);
    }

    [PostgresFact]
    public async Task BuildContext_NoEligibleBaseNumber_FallsBackToFileNumber()
    {
        // لا رقم أساس مسموح (رقم مستقبلي أعلى من سنة الفحص فقط): يعود رقم الملف وسنته الأصلية —
        // ولا يُستعمل رقم مستقبلي قبل حلول سنته.
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            FileNumber = "520",
            FileYear = "2026",
            FileType = "حقوق",
        });
        _db.BaseNumbers.Add(new DocumentBaseNumber
        {
            DocumentId = id,
            Year = TestClock.Today.Year + 1,
            BaseNumber = "900",
            CreatedById = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();

        var ctx = await BuildContextAsync(id, "001");

        Assert.Equal("520", ctx["file_number"]);
        Assert.Equal("520/2026", ctx["file_number_full"]);
    }

    [PostgresFact]
    public async Task BuildContext_GuarantorNotice_WithRecipient_UsesGuarantorData()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    GuarantorMother = "نور",
                    GuarantorBirth = "1980-01-01",
                    GuarantorRegister = "ر1",
                    GuarantorNationalId = "و1",
                    GuarantorAddress = "حلب",
                    AddressType = "موطن مختار",
                },
            },
        });

        var ctx = await BuildContextAsync(id, "003", recipient: 1);

        Assert.Equal("سمير", ctx["borrower_name"]);
        Assert.Equal("حسن", ctx["borrower_father"]);
        Assert.Equal("علي", ctx["borrower_family"]);
        Assert.Equal("موطناً مختاراً حلب", ctx["borrower_address"]);
        Assert.Contains("سمير حسن علي", (string)ctx["execution_debtor_and_its_adress"]);
        Assert.Contains("موطناً مختاراً حلب", (string)ctx["execution_debtor_and_its_adress"]);
        Assert.Contains("الزامك بدفع مبلغ مليون ليرة", (string)ctx["contain"]);
    }

    [PostgresFact]
    public async Task BuildContext_GuarantorNotice_InvalidRecipient_Throws()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
        });

        await Assert.ThrowsAsync<ArgumentException>(() => BuildContextAsync(id, "003", recipient: 9));
    }

    [PostgresFact]
    public async Task BuildContext_PropertySale_WithoutEstate_Throws()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner> { new() { Name = "أحمد محمد خالد", Order = 0 } },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "كامل",
                },
            },
        });

        await Assert.ThrowsAsync<ArgumentException>(() => BuildContextAsync(id, "005"));
    }

    [PostgresFact]
    public async Task BuildContext_PropertySale_WithEstates_SetsPropertyAndOwner()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner> { new() { Name = "أحمد محمد خالد", Order = 0 } },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "كامل",
                },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var ctx = await BuildContextAsync(id, "005", estateIds: new[] { estateId });

        Assert.Equal("تمام عقارك رقم 12 من المنطقة العقارية المزة", ctx["property"]);
        Assert.Equal("أحمد محمد خالد", ctx["property_owner"]);
        Assert.Equal("أحمد", ctx["borrower_name"]);
        Assert.Equal("محمد", ctx["borrower_father"]);
        Assert.Equal("خالد", ctx["borrower_family"]);
        Assert.Equal("مليون ليرة مع توابعه القانونية", ctx["amount_words"]);
    }

    [PostgresFact]
    public async Task BuildContext_005_MultipleOwners_JoinsNamesInSelectionOrder()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner>
                    {
                        new() { Name = "سمير حسن علي", Order = 1 },
                        new() { Name = "أحمد محمد خالد", Order = 0 },
                    },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "حصة سهمية",
                },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var ctx = await BuildContextAsync(id, "005", estateIds: new[] { estateId });

        Assert.Equal("أحمد محمد خالد و سمير حسن علي", ctx["property_owner"]);
        Assert.Equal("أحمد محمد خالد و سمير حسن علي", ctx["borrower_name"]);
        Assert.Equal(string.Empty, ctx["borrower_father"]);
        Assert.Equal(string.Empty, ctx["borrower_family"]);
        // تعدد الملاك يُلزم الحصة السهمية فيصوغ المستند «حصتك السهمية بالعقار...».
        Assert.Equal("حصتك السهمية بالعقار 12 من المنطقة العقارية المزة", ctx["property"]);
    }

    [PostgresFact]
    public async Task BuildContext_006_MultipleOwners_JoinsResolvedDebtorNames()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Guarantors = new List<Guarantor>
            {
                new() { GuarantorNumber = 1, GuarantorName = "سمير", GuarantorFather = "حسن", GuarantorFamily = "علي" },
            },
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner>
                    {
                        new() { Name = "سمير حسن علي", Order = 0 },
                        new() { Name = "أحمد محمد خالد", Order = 1 },
                    },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "حصة سهمية",
                },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var ctx = await BuildContextAsync(id, "006", estateIds: new[] { estateId });

        Assert.Equal("سمير حسن علي و أحمد محمد خالد", ctx["execution_debtor"]);
        Assert.Equal("سمير حسن علي و أحمد محمد خالد", ctx["property_owner"]);
        Assert.Equal("حصتك السهمية بالعقار 12 من المنطقة العقارية المزة", ctx["property"]);
    }

    [PostgresFact]
    public async Task BuildContext_PS_MultipleOwners_JoinsDebtorNames()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner>
                    {
                        new() { Name = "المالك الأول", Order = 0 },
                        new() { Name = "المالك الثاني", Order = 1 },
                    },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "حصة سهمية",
                },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var ctx = await BuildContextAsync(id, "PS", estateIds: new[] { estateId });

        Assert.Equal("المالك الأول و المالك الثاني", ctx["execution_debtor"]);
    }

    [PostgresFact]
    public async Task BuildContext_PropertySalePaper_WithEstates_SetsDebtor()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "محمد",
            BorrowerFamily = "خالد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner> { new() { Name = "أحمد محمد خالد", Order = 0 } },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "كامل",
                },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var ctx = await BuildContextAsync(id, "006", estateIds: new[] { estateId });

        Assert.Equal("أحمد محمد خالد", ctx["execution_debtor"]);
        Assert.Equal("أحمد محمد خالد", ctx["property_owner"]);
        Assert.Equal("تمام عقارك رقم 12 من المنطقة العقارية المزة", ctx["property"]);
        Assert.Equal("مليون ليرة مع توابعه القانونية", ctx["amount_words"]);
    }

    [PostgresFact]
    public async Task BuildContext_NoticePaper_RecipientZero_UsesBorrower()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "محمد",
            BorrowerFamily = "خالد",
            BorrowerMother = "فاطمة",
            BorrowerAddress = "المزة",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
        });

        var ctx = await BuildContextAsync(id, "007");

        Assert.Equal("أحمد محمد خالد", ctx["recipient_name"]);
        Assert.Equal("المقترض", ctx["recipient_role"]);
        Assert.Equal("أحمد محمد خالد", ctx["execution_debtor"]);
        Assert.Equal("أحمد", ctx["borrower_name"]);
        Assert.Contains("الزامك بدفع مبلغ مليون ليرة", (string)ctx["contain"]);
    }

    [PostgresFact]
    public async Task BuildContext_NoticePaper_GuarantorRecipient_UsesGuarantor()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    GuarantorAddress = "حلب",
                    AddressType = "موطن مختار",
                },
            },
        });

        var ctx = await BuildContextAsync(id, "007", recipient: 1);

        Assert.Equal("سمير حسن علي", ctx["recipient_name"]);
        Assert.Equal("الكفيل 1", ctx["recipient_role"]);
        Assert.Equal("سمير حسن علي", ctx["execution_debtor"]);
    }

    [PostgresFact]
    public async Task BuildContext_PropertySeizure_SetsFieldsAndStripsAmountPrefix()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "محمد",
            BorrowerFamily = "خالد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner> { new() { Name = "أحمد محمد خالد", Order = 0 } },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "كامل",
                    SeizureDate = new DateTime(2025, 3, 15),
                },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var ctx = await BuildContextAsync(id, "PS", estateIds: new[] { estateId });

        Assert.Equal("سجل 3", ctx["Land_Registry"]);
        Assert.Equal("أحمد محمد خالد", ctx["execution_debtor"]);
        Assert.Equal("12", ctx["property_number"]);
        Assert.Equal("المزة", ctx["property_district"]);
        Assert.Equal("مليون ليرة", ctx["amount_words"]);
        Assert.Equal("2025-03-15", ctx["estate_seizure_date"]);
    }

    [PostgresFact]
    public async Task BuildContext_PropertySeizure_WithoutEstateSeizureDate_RendersFillLine()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "محمد",
            BorrowerFamily = "خالد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner> { new() { Name = "أحمد محمد خالد", Order = 0 } },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "كامل",
                },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var ctx = await BuildContextAsync(id, "PS", estateIds: new[] { estateId });

        Assert.Equal("…………………………………………", ctx["estate_seizure_date"]);
    }

    [PostgresFact]
    public async Task BuildContext_RepresentedType_UsesYmthaluPhraseForBorrowerAndGuarantor()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddress = "المحامي فلان الفلاني",
            BorrowerAddressType = "يمثله",
            AmountWords = "خمسمئة ألف ليرة سورية",
            ContractType = "تعهد",
            ContractTypeSelector = "مصرفي",
            Applicant = "المدير العام",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    GuarantorAddress = "المحامية فلانة",
                    AddressType = "يمثله",
                },
            },
        });

        var ctx = await BuildContextAsync(id, "001");

        // المنفذ عليه: «يمثله» ثم نص الوكيل.
        var singular = (string)ctx["execution_debtor_and_its_adress"];
        Assert.Contains("أحمد خالد الخطيب", singular);
        Assert.Contains("يمثله المحامي فلان الفلاني", singular);

        // حقل العنوان المجرد للمقترض (غني في قالب 001 يتضمن الاسم).
        Assert.Contains("يمثله المحامي فلان الفلاني", (string)ctx["borrower_address"]);

        // القائمة الغنية (001/002) تشمل المقترض والكفيل معًا.
        var rich = (string)ctx["execution_debtors_and_its_adresses"];
        Assert.Contains("أحمد خالد الخطيب", rich);
        Assert.Contains("يمثله المحامي فلان الفلاني", rich);
        Assert.Contains("سمير حسن علي", rich);
        Assert.Contains("يمثله المحامية فلانة", rich);

        // حقل عنوان الكفيل.
        Assert.Equal("يمثله المحامية فلانة", ctx["guarantor_1_address"]);
    }

    [PostgresFact]
    public async Task BuildContext_OrdinaryAddressType_StillUsesUnwanuPhrase()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddress = "المزة",
            BorrowerAddressType = "سكني",
            AmountWords = "خمسمئة ألف ليرة سورية",
            ContractType = "تعهد",
            ContractTypeSelector = "مصرفي",
            Applicant = "المدير العام",
        });

        var ctx = await BuildContextAsync(id, "001");

        var singular = (string)ctx["execution_debtor_and_its_adress"];
        Assert.Contains("عنوانه المزة", singular);
        Assert.Contains("المزة", (string)ctx["borrower_address"]);
    }

    [PostgresFact]
    public async Task BuildContext_EmptyAddress_ProducesNoPrefixRegardlessOfType()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddress = string.Empty,
            BorrowerAddressType = "موطن مختار",
            AmountWords = "خمسمئة ألف ليرة سورية",
            ContractType = "تعهد",
            ContractTypeSelector = "مصرفي",
            Applicant = "المدير العام",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    GuarantorAddress = string.Empty,
                    AddressType = "يمثله",
                },
            },
        });

        // قالب 003: حقول العناوين المجردة فارغة تمامًا دون أي سابقة، حتى لموطن مختار/يمثله.
        var plainCtx = await BuildContextAsync(id, "003");

        Assert.Equal(string.Empty, plainCtx["borrower_address"]);
        Assert.Equal(string.Empty, plainCtx["guarantor_1_address"]);
        Assert.Equal("أحمد خالد الخطيب", plainCtx["execution_debtor_and_its_adress"]);

        // قالب 001: الحقل الغني يحمل الاسم فقط دون أي سابقة عنوان.
        var richCtx = await BuildContextAsync(id, "001");

        Assert.Contains("أحمد خالد الخطيب", (string)richCtx["borrower_address"]);
        Assert.DoesNotContain("موطناً مختاراً", (string)richCtx["borrower_address"]);
        Assert.DoesNotContain("متخذا موطنا مختارا", (string)richCtx["borrower_address"]);
    }

    // ── ورثة المنفذ عليهم المتوفين ──

    private Document DeceasedBorrowerDoc(string? heirAddress = "المزة", string heirAddressType = "عنوان") => new()
    {
        Court = "دمشق",
        BorrowerName = "أحمد",
        BorrowerFather = "خالد",
        BorrowerFamily = "الخطيب",
        AmountWords = "مليون ليرة",
        ContractTypeSelector = "مصرفي",
        ContractType = "تعهد",
        Heirs = new List<Heir>
        {
            new() { GuarantorNumber = null, HeirName = "محمود الحلبي", AddressType = heirAddressType, HeirAddress = heirAddress },
        },
    };

    [PostgresFact]
    public async Task BuildContext_001_DeceasedBorrower_UsesHeirsRichItem()
    {
        var id = await AddAsync(DeceasedBorrowerDoc());

        var ctx = await BuildContextAsync(id, "001");

        Assert.Equal(string.Empty, ctx["borrower_name"]);
        var rich = (string)ctx["borrower_address"];
        Assert.Contains("ورثة المتوفى أحمد خالد الخطيب", rich);
        Assert.Contains("وهم:", rich);
        Assert.Contains("محمود الحلبي", rich);
        Assert.Contains("عنوانه المزة", rich);
        Assert.Contains("إضافة لتركة مورثهم (أحمد خالد الخطيب)", rich);

        var debtors = (string)ctx["execution_debtors_and_its_adresses"];
        Assert.Contains("ورثة المتوفى أحمد خالد الخطيب", debtors);
    }

    [PostgresFact]
    public async Task BuildContext_001_DeceasedBorrower_EmptyHeirAddress_OmitsPhrase()
    {
        var id = await AddAsync(DeceasedBorrowerDoc(heirAddress: "", heirAddressType: "وكيل"));

        var ctx = await BuildContextAsync(id, "001");

        var rich = (string)ctx["borrower_address"];
        Assert.Contains("محمود الحلبي", rich);
        Assert.DoesNotContain("وكيله", rich);
        Assert.DoesNotContain("عنوانه", rich);
    }

    [PostgresFact]
    public async Task BuildContext_001_DeceasedGuarantor_InRichDebtorsList()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Guarantors = new List<Guarantor>
            {
                new() { GuarantorNumber = 1, GuarantorName = "سمير", GuarantorFather = "حسن", GuarantorFamily = "علي" },
            },
            Heirs = new List<Heir>
            {
                new() { GuarantorNumber = 1, HeirName = "فارس الخالد", AddressType = "وكيل", HeirAddress = "المحامي سامر" },
            },
        });

        var ctx = await BuildContextAsync(id, "001");

        var debtors = (string)ctx["execution_debtors_and_its_adresses"];
        Assert.Contains("ورثة المتوفى سمير حسن علي", debtors);
        Assert.Contains("فارس الخالد، يمثله المحامي سامر", debtors);
        Assert.Contains("إضافة لتركة مورثهم (سمير حسن علي)", debtors);
    }

    [PostgresFact]
    public async Task BuildContext_001_DeceasedGuarantor_AttorneyPhrase_NoDuplicateYmthalu()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Guarantors = new List<Guarantor>
            {
                new() { GuarantorNumber = 1, GuarantorName = "سمير", GuarantorFather = "حسن", GuarantorFamily = "علي" },
            },
            Heirs = new List<Heir>
            {
                new() { GuarantorNumber = 1, HeirName = "فارس الخالد", AddressType = "وكيل", HeirAddress = "يمثله المحامي سامر" },
            },
        });

        var ctx = await BuildContextAsync(id, "001");

        var debtors = (string)ctx["execution_debtors_and_its_adresses"];
        Assert.Contains("فارس الخالد، يمثله المحامي سامر", debtors);
        Assert.DoesNotContain("وكيله", debtors);
        Assert.DoesNotContain("يمثله يمثله", debtors);
    }

    [PostgresFact]
    public async Task BuildContext_003_HeirNotice_UsesHeirLineWithAddress()
    {
        var id = await AddAsync(DeceasedBorrowerDoc());

        var heirId = _db.Heirs.Single().Id;
        var ctx = await BuildContextAsync(id, "003", heirId: heirId);

        Assert.Equal("محمود الحلبي", ctx["borrower_name"]);
        Assert.Equal(
            "محمود الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)\nعنوانه المزة",
            ctx["execution_debtor_and_its_adress"]);
    }

    [PostgresFact]
    public async Task BuildContext_003_HeirNotice_OriginalAndEstate_UsesCapacityPhrase()
    {
        var doc = DeceasedBorrowerDoc();
        doc.Heirs.Single().HeirCapacity = "أصالة وإضافة";
        var id = await AddAsync(doc);

        var heirId = _db.Heirs.Single().Id;
        var ctx = await BuildContextAsync(id, "003", heirId: heirId);

        Assert.Equal(
            "محمود الحلبي أصالة عن نفسه وإضافة لتركة المتوفى (أحمد خالد الخطيب)\nعنوانه المزة",
            ctx["execution_debtor_and_its_adress"]);
    }

    [PostgresFact]
    public async Task BuildContext_003_HeirNotice_EmptyAddress_OmitsPhrase()
    {
        var id = await AddAsync(DeceasedBorrowerDoc(heirAddress: "", heirAddressType: "وكيل"));

        var heirId = _db.Heirs.Single().Id;
        var ctx = await BuildContextAsync(id, "003", heirId: heirId);

        Assert.Equal(
            "محمود الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)",
            ctx["execution_debtor_and_its_adress"]);
    }

    private Document DeceasedBorrowerWithHeirRepresentativeDoc() => new()
    {
        Court = "دمشق",
        BorrowerName = "أحمد",
        BorrowerFather = "خالد",
        BorrowerFamily = "الخطيب",
        AmountWords = "مليون ليرة",
        ContractTypeSelector = "مصرفي",
        ContractType = "تعهد",
        Heirs = new List<Heir>
        {
            new()
            {
                GuarantorNumber = null,
                HeirName = "محمود",
                HeirFather = "سامي",
                HeirFamily = "الحلبي",
                AddressType = "عنوان",
                HeirAddress = string.Empty,
                RepresentativeName = "سمير",
                RepresentativeFather = "حسن",
                RepresentativeFamily = "علي",
                RepresentativeCapacity = "ولي",
                RepresentativeAddressType = "موطن مختار",
                RepresentativeAddress = "المزة",
            },
        },
    };

    [PostgresFact]
    public async Task BuildContext_003_HeirNotice_UsesRepresentativeWithAddress()
    {
        var id = await AddAsync(DeceasedBorrowerWithHeirRepresentativeDoc());
        var heirId = _db.Heirs.Single().Id;

        var ctx = await BuildContextAsync(id, "003", heirId: heirId);

        Assert.Equal(
            "محمود سامي الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)\nممثله الشرعي الولي سمير حسن علي، موطنه المختار المزة",
            ctx["execution_debtor_and_its_adress"]);
    }

    [PostgresFact]
    public async Task BuildContext_007_HeirPaperNotice_MentionsRepresentativeWithoutAddress()
    {
        var id = await AddAsync(DeceasedBorrowerWithHeirRepresentativeDoc());
        var heirId = _db.Heirs.Single().Id;

        var ctx = await BuildContextAsync(id, "007", heirId: heirId);

        Assert.Equal(
            "محمود سامي الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)\nممثله الشرعي الولي سمير حسن علي",
            ctx["execution_debtor"]);
        Assert.Equal("محمود سامي الحلبي", ctx["recipient_name"]);
    }

    [PostgresFact]
    public async Task BuildContext_001_DeceasedBorrower_HeirRepresentativeInRichItem()
    {
        var id = await AddAsync(DeceasedBorrowerWithHeirRepresentativeDoc());

        var ctx = await BuildContextAsync(id, "001");

        var rich = (string)ctx["borrower_address"];
        Assert.Contains(
            "محمود سامي الحلبي، ممثله الشرعي الولي سمير حسن علي، موطنه المختار المزة",
            rich);
    }

    [PostgresFact]
    public async Task BuildContext_003_GuarantorHeir_ResolvesDeceasedGuarantor()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Guarantors = new List<Guarantor>
            {
                new() { GuarantorNumber = 1, GuarantorName = "سمير", GuarantorFather = "حسن", GuarantorFamily = "علي" },
            },
            Heirs = new List<Heir>
            {
                new() { GuarantorNumber = 1, HeirName = "فارس الخالد", AddressType = "عنوان", HeirAddress = "حلب الجديدة" },
            },
        });

        var heirId = _db.Heirs.Single().Id;
        var ctx = await BuildContextAsync(id, "003", heirId: heirId);

        Assert.Contains("فارس الخالد إضافة لتركة المتوفى (سمير حسن علي)", (string)ctx["execution_debtor_and_its_adress"]);
        Assert.Contains("عنوانه حلب الجديدة", (string)ctx["execution_debtor_and_its_adress"]);
    }

    [PostgresFact]
    public async Task BuildContext_003_UnknownHeir_Throws()
    {
        var id = await AddAsync(DeceasedBorrowerDoc());

        await Assert.ThrowsAsync<ArgumentException>(() => BuildContextAsync(id, "003", heirId: 999));
    }

    [PostgresFact]
    public async Task BuildContext_005_Heir_OverridesDebtorLine_WithAddress()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "محمد",
            BorrowerFamily = "خالد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner> { new() { Name = "أحمد محمد خالد", Order = 0 } },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "كامل",
                },
            },
            Heirs = new List<Heir>
            {
                new() { GuarantorNumber = null, HeirName = "محمود الحلبي", AddressType = "عنوان", HeirAddress = "المزة" },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var heirId = _db.Heirs.Single().Id;
        var ctx = await BuildContextAsync(id, "005", estateIds: new[] { estateId }, heirId: heirId);

        Assert.Equal(
            "محمود الحلبي إضافة لتركة المتوفى (أحمد محمد خالد)\nعنوانه المزة",
            ctx["execution_debtor_and_its_adress"]);
    }

    [PostgresFact]
    public async Task BuildContext_006_Heir_OverridesDebtor_WithoutAddress()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "محمد",
            BorrowerFamily = "خالد",
            AmountWords = "مليون ليرة",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            Assets = new List<Asset>
            {
                new()
                {
                    AssetKind = AssetKindCatalog.RealEstate,
                    Owners = new List<AssetOwner> { new() { Name = "أحمد محمد خالد", Order = 0 } },
                    Property = "منزل",
                    PropertyNumber = "12",
                    PropertyDistrict = "المزة",
                    LandRegistry = "سجل 3",
                    ShareType = "كامل",
                },
            },
            Heirs = new List<Heir>
            {
                new() { GuarantorNumber = null, HeirName = "محمود الحلبي", AddressType = "عنوان", HeirAddress = "المزة" },
            },
        });

        var estateId = _db.Assets.Single().Id;
        var heirId = _db.Heirs.Single().Id;
        var ctx = await BuildContextAsync(id, "006", estateIds: new[] { estateId }, heirId: heirId);

        Assert.Equal("محمود الحلبي إضافة لتركة المتوفى (أحمد محمد خالد)", ctx["execution_debtor"]);
    }

    [PostgresFact]
    public async Task BuildContext_007_HeirPaper_SetsRecipientNameAndNoAddress()
    {
        var id = await AddAsync(DeceasedBorrowerDoc());

        var heirId = _db.Heirs.Single().Id;
        var ctx = await BuildContextAsync(id, "007", heirId: heirId);

        Assert.Equal("محمود الحلبي", ctx["recipient_name"]);
        Assert.Equal("محمود الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)", ctx["execution_debtor"]);
    }

    // ── قالب الاستدعاء 001: مفاتيح البناء الجديدة ─────────────────────────

    [PostgresFact]
    public async Task BuildContext_001_StructuredApplicant_UsesRegistryCitationFormulaWithoutBranch()
    {
        var id = await AddAsync(new Document
        {
            Court = "دائرة تنفيذ دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            AmountWords = "خمسمئة ألف ليرة سورية",
            ContractTypeSelector = "مصرفي",
            ContractType = "تعهد",
            ContractNumber = "12/2024",
            ContractDate = "1/8/2026",
            Applicant = "نص قديم لا يُعتمد",
            Lawyer = "المحامي",
        });

        var group = new PublicEntityGroup
        {
            CanonicalName = "المدير العام للمصرف التجاري السوري",
            EntityType = PublicEntityTypeCatalog.Foundation,
        };
        _db.PublicEntityGroups.Add(group);
        await _db.SaveChangesAsync();

        var entry = new PublicEntity
        {
            GroupId = group.Id,
            Governorate = "دمشق",
            BranchName = "فرع المزة",
            CitationFormula = CitationFormulaCatalog.AddToPosition,
            CreatedById = 1,
        };
        _db.PublicEntities.Add(entry);
        await _db.SaveChangesAsync();

        var doc = await _db.Documents.FindAsync(id);
        doc!.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Name = "المدير العام للمصرف التجاري السوري",
            Branch = "فرع المزة",
            Governorate = "دمشق",
            RegistryId = entry.Id,
        });
        await _db.SaveChangesAsync();

        var ctx = await BuildContextAsync(id, "001");

        Assert.Equal("دائرة تنفيذ دمشق", ctx["court"]);
        Assert.Equal(
            "المدير العام للمصرف التجاري السوري إضافة لمنصبه، تمثله إدارة قضايا الدولة",
            ctx["applicant_parties"]);
        Assert.DoesNotContain("دمشق", (string)ctx["applicant_parties"]);
        Assert.DoesNotContain("فرع المزة", (string)ctx["applicant_parties"]);
        Assert.Equal("تعهد رقم 12/2024 تاريخ 1/8/2026", ctx["sanad_statement"]);
        Assert.False((bool)ctx["is_precautionary"]);
        Assert.Contains("تمثله إدارة قضايا الدولة", (string)ctx["applicant_parties"]);
    }

    [PostgresFact]
    public async Task BuildContext_001_Precautionary_SetsFlagAndDecisionSanadWithoutLawsuitBase()
    {
        var id = await AddAsync(new Document
        {
            Court = "دائرة تنفيذ حلب",
            BorrowerName = "زيد",
            BorrowerFather = "عمر",
            BorrowerFamily = "الحموي",
            ContractTypeSelector = "احتياطي",
            PrecautionaryType = "مصرفي",
            ContractType = "محكمة البداية المدنية المصرفية",
            ContractNumber = "55",
            ContractDate = "2/2/2026",
            LawsuitBaseNumber = "777",
            InclusionText = "تثبيت ملكية",
        });

        var ctx = await BuildContextAsync(id, "001");

        Assert.True((bool)ctx["is_precautionary"]);
        Assert.Equal(
            "قرار محكمة البداية المدنية المصرفية رقم 55 تاريخ 2/2/2026",
            ctx["sanad_statement"]);
        Assert.DoesNotContain("777", (string)ctx["sanad_statement"]);
        Assert.DoesNotContain("أساس", (string)ctx["sanad_statement"]);
    }

    [PostgresFact]
    public async Task BuildContext_001_LegacyApplicantFallback_WhenNoEntities()
    {
        var id = await AddAsync(new Document
        {
            Court = "دائرة تنفيذ دمشق",
            BorrowerName = "أحمد",
            Applicant = "المدير العام",
        });

        var ctx = await BuildContextAsync(id, "001");

        Assert.Equal(
            "المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            ctx["applicant_parties"]);
    }

    [PostgresFact]
    public async Task BuildContext_001_ExecutionDebtorsRich_UsesIndividualHeirLines()
    {
        var id = await AddAsync(DeceasedBorrowerDoc());

        var ctx = await BuildContextAsync(id, "001");

        var rich = (string)ctx["execution_debtors_rich"];
        Assert.Contains("<w:b", rich);
        Assert.Contains("محمود الحلبي", rich);
        Assert.Contains("إضافة لتركة مورثه أحمد خالد الخطيب", rich);
        Assert.Contains("عنوانه المزة", rich);
        Assert.DoesNotContain("ورثة المتوفى", rich);
    }

    [PostgresFact]
    public async Task BuildContext_002_Precautionary_Record_SetsStructuredKeysAndOmitsAddresses()
    {
        var id = await AddAsync(new Document
        {
            Court = "دمشق",
            BorrowerName = "أحمد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الخطيب",
            BorrowerAddressType = "عنوان",
            BorrowerAddress = "المزة",
            BorrowerRepresentativeName = "سامر",
            BorrowerRepresentativeCapacity = "ولي",
            BorrowerRepresentativeAddressType = "وكيل قانوني",
            BorrowerRepresentativeAddress = "المحامي سامر",
            ContractTypeSelector = ContractTypeCatalog.Precautionary,
            PrecautionaryType = "مصرفي",
            ContractType = "محكمة البداية المدنية المصرفية",
            ContractNumber = "55",
            ContractDate = "2/2/2026",
            LawsuitBaseNumber = "777",
            InclusionText = "تنفيذ تعهد",
            InclusionAmountWords = "مئة ألف ليرة",
            Applicant = "نص قديم لا يُعتمد",
            Guarantors = new List<Guarantor>
            {
                new()
                {
                    GuarantorNumber = 1,
                    GuarantorName = "سمير",
                    GuarantorFather = "حسن",
                    GuarantorFamily = "علي",
                    AddressType = "عنوان",
                    GuarantorAddress = "حلب",
                },
                new()
                {
                    GuarantorNumber = 2,
                    GuarantorName = "زيد",
                    GuarantorFather = "عمر",
                    GuarantorFamily = "الحموي",
                    AddressType = "موطن مختار",
                    GuarantorAddress = "حماة",
                },
            },
            Heirs = new List<Heir>
            {
                new()
                {
                    GuarantorNumber = 1,
                    HeirName = "فارس",
                    HeirFather = "سمير",
                    HeirFamily = "علي",
                    HeirCapacity = "إضافة لتركة",
                    AddressType = "عنوان",
                    HeirAddress = "حمص",
                    RepresentativeName = "نزار",
                    RepresentativeCapacity = "وصي",
                    RepresentativeAddressType = "وكيل قانوني",
                    RepresentativeAddress = "المحامي نزار",
                },
            },
        });

        var group = new PublicEntityGroup
        {
            CanonicalName = "المدير العام للمصرف التجاري السوري",
            EntityType = PublicEntityTypeCatalog.Foundation,
        };
        _db.PublicEntityGroups.Add(group);
        await _db.SaveChangesAsync();

        var entry = new PublicEntity
        {
            GroupId = group.Id,
            Governorate = "دمشق",
            BranchName = "فرع المزة",
            CitationFormula = CitationFormulaCatalog.AddToPosition,
            CreatedById = 1,
        };
        _db.PublicEntities.Add(entry);
        await _db.SaveChangesAsync();

        var doc = await _db.Documents.FindAsync(id);
        doc!.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Name = "المدير العام للمصرف التجاري السوري",
            Branch = "فرع المزة",
            Governorate = "دمشق",
            RegistryId = entry.Id,
        });
        await _db.SaveChangesAsync();

        var ctx = await BuildContextAsync(id, "002");

        Assert.Equal("دمشق", ctx[DocumentTemplateKeys.Court]);
        Assert.Equal(
            "المدير العام للمصرف التجاري السوري إضافة لمنصبه، تمثله إدارة قضايا الدولة",
            ctx[DocumentTemplateKeys.ApplicantParties]);
        Assert.DoesNotContain("فرع المزة", (string)ctx[DocumentTemplateKeys.ApplicantParties]);
        Assert.Equal(
            "قرار محكمة البداية المدنية المصرفية رقم 55 تاريخ 2/2/2026",
            ctx[DocumentTemplateKeys.SanadStatement]);
        Assert.DoesNotContain("777", (string)ctx[DocumentTemplateKeys.SanadStatement]);
        Assert.Equal(
            "تنفيذ تعهد و دفع مبلغ مئة ألف ليرة مع فوائده القانونية",
            ctx[DocumentTemplateKeys.Contain]);
        Assert.True((bool)ctx[DocumentTemplateKeys.IsPrecautionary]);

        var rich = (string)ctx[DocumentTemplateKeys.ExecutionDebtorsRich];
        Assert.Contains("<w:b", rich);
        Assert.Contains("أحمد خالد الخطيب", rich);
        Assert.Contains("يمثله وليه الشرعي سامر", rich);
        Assert.Contains("فارس سمير علي", rich);
        Assert.Contains("إضافة لتركة مورثه سمير حسن علي", rich);
        Assert.Contains("يمثله وصيه الشرعي نزار", rich);
        Assert.Contains("زيد عمر الحموي", rich);
        Assert.DoesNotContain("المزة", rich);
        Assert.DoesNotContain("المحامي سامر", rich);
        Assert.DoesNotContain("حلب", rich);
        Assert.DoesNotContain("حماة", rich);
        Assert.DoesNotContain("حمص", rich);
        Assert.DoesNotContain("المحامي نزار", rich);
        Assert.DoesNotContain("عنوانه", rich);
        Assert.DoesNotContain("متخذا موطنا مختاراً", rich);
        Assert.DoesNotContain("وكيله القانوني", rich);
    }

    [PostgresFact]
    public async Task GetForGenerationAsync_LoadsApplicantRegistryFromFreshContext()
    {
        // سياق جديد تمامًا (بلا relationship fixup من سياق البذر) يثبت أن GetForGenerationAsync
        // يحمّل Registry فعليًا عبر ThenInclude، لا أن الاختبار يمر بفضل تتبّع _db.
        var id = await AddAsync(new Document
        {
            Court = "دائرة تنفيذ دمشق",
            BorrowerName = "أحمد",
            Applicant = "نص قديم لا يُعتمد",
        });

        var group = new PublicEntityGroup
        {
            CanonicalName = "المدير العام للمصرف التجاري السوري",
            EntityType = PublicEntityTypeCatalog.Foundation,
        };
        _db.PublicEntityGroups.Add(group);
        await _db.SaveChangesAsync();

        var entry = new PublicEntity
        {
            GroupId = group.Id,
            Governorate = "دمشق",
            BranchName = "فرع المزة",
            CitationFormula = CitationFormulaCatalog.AddToPosition,
            CreatedById = 1,
        };
        _db.PublicEntities.Add(entry);
        await _db.SaveChangesAsync();

        var doc = await _db.Documents.FindAsync(id);
        doc!.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Name = "المدير العام للمصرف التجاري السوري",
            RegistryId = entry.Id,
        });
        await _db.SaveChangesAsync();

        await using var freshDb = NewContext();
        var freshRepo = new DocumentRepository(freshDb);
        var loaded = await freshRepo.GetForGenerationAsync(id);

        Assert.NotNull(loaded);
        var party = Assert.Single(loaded!.ApplicantPublicEntities);
        Assert.NotNull(party.Registry);
        Assert.Equal(CitationFormulaCatalog.AddToPosition, party.Registry!.CitationFormula);

        var ctx = _builder.BuildContext(loaded, "001");
        Assert.Equal(
            "المدير العام للمصرف التجاري السوري إضافة لمنصبه، تمثله إدارة قضايا الدولة",
            ctx["applicant_parties"]);
    }
}
