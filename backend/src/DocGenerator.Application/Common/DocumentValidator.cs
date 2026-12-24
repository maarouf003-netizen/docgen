using System.Globalization;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Common;

/// <summary>
/// قواعد التحقق النقية لطلب إنشاء/تعديل الملف (بلا حالة ولا اعتماديات تخزين).
/// استُخرجت من خدمة المستندات القديمة ضمن إعادة الهيكلة المتدرجة — السلوك مطابق حرفيًا.
/// </summary>
public static class DocumentValidator
{

    /// <summary>
    /// صفة الملف تُثبَّت عند الإنشاء: تُقبل القيم الصالحة فقط
    /// (applicant/executed/deposit/intervener/restoration)،
    /// والقيمة الفارغة تُفسَّر على أنها «الجهة العامة طالبة التنفيذ» للحفاظ على توافق الطلبات القائمة.
    /// </summary>
    public static void ValidateSide(DocumentUpsertRequest request)
    {
        var side = string.IsNullOrWhiteSpace(request.GeneralEntitySide)
            ? GeneralEntitySideCatalog.Applicant
            : request.GeneralEntitySide.Trim();

        if (!GeneralEntitySideCatalog.ValidSides.Contains(side))
            throw new ArgumentException("صفة الجهة العامة غير صالحة");

        request.GeneralEntitySide = side;
    }

    /// <summary>
    /// تطبيع «نوع السند» (`ContractTypeSelector`) عند الكتابة: تشذيب الفراغ مع حفظ `null`
    /// كما هو. يمنع دخول قيم ذات فراغ (ASCII أو Unicode) تُباعد تصنيف «عادي/مصرفي» بين
    /// SQL و C# والواجهة. لا يرفض قيمًا خارج الكتالوج (تُعامل مصرفية كما ينص الكتالوج).
    /// </summary>
    public static void ValidateContractType(DocumentUpsertRequest request)
        => request.ContractTypeSelector = ContractTypeCatalog.Normalize(request.ContractTypeSelector);

    /// <summary>
    /// قواعد نوع السند «احتياطي» ونوع الحجز الاحتياطي:
    /// - «احتياطي» لصفة «الجهة العامة طالبة التنفيذ» فقط، ويُنشأ احتياطيًا في الأصل (لا تحويل).
    /// - نوع الحجز (عادي/مصرفي) إلزامي مع الاحتياطي وممنوع مع غيره، ويبقى قابلًا للتصحيح بالتعديل.
    /// </summary>
    public static void ValidatePrecautionary(DocumentUpsertRequest request, Document? existing)
    {
        var requestedIsPrecautionary = ContractTypeCatalog.IsPrecautionary(request.ContractTypeSelector);
        var requestedType = PrecautionaryTypeCatalog.Normalize(request.PrecautionaryType);
        request.PrecautionaryType = requestedType;
        // رقم أساس الدعوى: أرقام عربية/فارسية تُطبَّع إلى ASCII، والفراغ/الأبيض → null.
        var requestedLawsuitBaseNumber = DigitNormalizer.NormalizeDigitsOrNull(request.LawsuitBaseNumber);
        request.LawsuitBaseNumber = requestedLawsuitBaseNumber;

        if (existing is null)
        {
            if (requestedIsPrecautionary)
            {
                if (!string.Equals(request.GeneralEntitySide, GeneralEntitySideCatalog.Applicant, StringComparison.Ordinal))
                    throw new ArgumentException("نوع السند «احتياطي» متاح فقط لملف «الجهة العامة طالبة التنفيذ»");
                if (!PrecautionaryTypeCatalog.IsValid(requestedType))
                    throw new ArgumentException("اختر نوع الحجز الاحتياطي: عادي أو مصرفي");
            }
            else
            {
                if (requestedType is not null)
                    throw new ArgumentException("نوع الحجز الاحتياطي يُحدَّد فقط عند اختيار نوع السند «احتياطي»");
                if (requestedLawsuitBaseNumber is not null)
                    throw new ArgumentException("رقم أساس الدعوى يُحدَّد فقط عند اختيار نوع السند «احتياطي»");
            }
            return;
        }

        var storedIsPrecautionary = ContractTypeCatalog.IsPrecautionary(existing.ContractTypeSelector);
        if (storedIsPrecautionary != requestedIsPrecautionary)
        {
            throw new ArgumentException(requestedIsPrecautionary
                ? "لا يمكن تحويل ملف قائم إلى نوع السند «احتياطي» — يُنشأ الملف احتياطيًا منذ الإدخال"
                : "لا يمكن تغيير نوع السند لملف «احتياطي» بعد إنشائه");
        }

        if (requestedIsPrecautionary)
        {
            if (!PrecautionaryTypeCatalog.IsValid(requestedType))
                throw new ArgumentException("اختر نوع الحجز الاحتياطي: عادي أو مصرفي");
        }
        else
        {
            if (requestedType is not null)
                throw new ArgumentException("نوع الحجز الاحتياطي يُحدَّد فقط عند اختيار نوع السند «احتياطي»");
            if (requestedLawsuitBaseNumber is not null)
                throw new ArgumentException("رقم أساس الدعوى يُحدَّد فقط عند اختيار نوع السند «احتياطي»");
        }
    }

    /// <summary>
    /// حارس «منفذ» الاحتياطي: هل يفرّغ طلب التعديل رقمًا أو سنة ملف سبق أن حمل أحدهما؟
    /// يُستخدم قبل تطبيق الطلب فلا يتغير الكيان عند الرفض، والملف الذي لم يُقيد أصلًا
    /// (فارغ الهوية منذ البداية) لا يُمنع تعديله لأنه لم يُفرَّغ شيء؛ والأرقام العربية
    /// تُطبَّع بنفس `DigitNormalizer` المستخدم في `DocumentUpsertMapper`.
    /// </summary>
    public static bool ClearsExecutedPrecautionaryIdentity(Document existing, DocumentUpsertRequest request)
    {
        if (!ContractTypeCatalog.IsPrecautionary(existing.ContractTypeSelector)
            || existing.ExecStatus != ExecutionStatusCatalog.PrecautionaryExecuted)
            return false;
        var clearsNumber = !string.IsNullOrWhiteSpace(existing.FileNumber)
            && string.IsNullOrWhiteSpace(DigitNormalizer.NormalizeDigitsOrNull(request.FileNumber));
        var clearsYear = !string.IsNullOrWhiteSpace(existing.FileYear)
            && string.IsNullOrWhiteSpace(DigitNormalizer.NormalizeDigitsOrNull(request.FileYear));
        return clearsNumber || clearsYear;
    }

    /// <summary>
    /// قيود عائلة وضع «الجهة العامة منفذ عليها» (Executed + Deposit): عادي فقط (لا مصرفي)،
    /// مقيد (لا مسودة)، وبلا مقترض/كفلاء/أموال. وتُطبق أيضًا على الملفات الحالية التي
    /// تُحرَّر بوضعها الجديد.
    /// </summary>
    public static void ValidateExecutedRequest(DocumentUpsertRequest request)
    {
        if (!GeneralEntitySideProfiles.Of(request.GeneralEntitySide).IsExecutedLike)
            return;

        var sideLabel = GeneralEntitySideCatalog.ToLabel(request.GeneralEntitySide!);

        if (string.IsNullOrWhiteSpace(request.FileNumber) || string.IsNullOrWhiteSpace(request.FileYear))
            throw new ArgumentException($"ملف «{sideLabel}» يجب أن يكون مقيدًا برقم وسنة الملف");

        // «مصرفي» صريحًا فقط يُرفض؛ الفارغ يُعامل «عادي» (كما كان) والقيم الخارجة عن الكتالوج
        // تبقى مسموحة هنا (تُعامل مصرفية في القراءة حسب `ContractTypeCatalog`).
        if (ContractTypeCatalog.IsExplicitBanking(request.ContractTypeSelector)
            || ContractTypeCatalog.IsPrecautionary(request.ContractTypeSelector))
            throw new ArgumentException($"ملف «{sideLabel}» يكون بعقد عادي فقط (لا مصرفي ولا احتياطي)");

        if (!string.IsNullOrWhiteSpace(request.BorrowerName)
            || request.Guarantors.Count > 0
            || request.Assets.Count > 0
            || request.BorrowerHeirs.Count > 0)
            throw new ArgumentException($"ملف «{sideLabel}» لا يتضمن مقترضًا أو كفلاء أو أموالًا");
    }

    /// <summary>
    /// قيود صفة «الجهة العامة متدخلة» (intervener): ملف مستقل مقيد برقم وسنة الملف (لا مسودة)،
    /// يستخدم «مصرفي/عادي» معًا، ولا يتضمن مقترضًا/كفلاء/أموالًا، ويشترط جهة عامة متدخلة واحدة
    /// مربوطة بالسجل المرجعي + تاريخ التدخل (مرساة الفترة) + طرفًا أصليًا لكل دور (طالب/منفذ عليه).
    /// </summary>
    public static void ValidateIntervenerRequest(DocumentUpsertRequest request)
    {
        if (!GeneralEntitySideProfiles.Of(request.GeneralEntitySide).IsIntervener)
            return;

        const string sideLabel = "الجهة العامة متدخلة";

        if (string.IsNullOrWhiteSpace(request.FileNumber) || string.IsNullOrWhiteSpace(request.FileYear))
            throw new ArgumentException($"ملف «{sideLabel}» يجب أن يكون مقيدًا برقم وسنة الملف");

        if (!string.IsNullOrWhiteSpace(request.BorrowerName)
            || request.Guarantors.Count > 0
            || request.Assets.Count > 0
            || request.BorrowerHeirs.Count > 0)
            throw new ArgumentException($"ملف «{sideLabel}» لا يتضمن مقترضًا أو كفلاء أو أموالًا");

        // تاريخ التدخل إلزامي: مرساة الفترة الإحصائية بدل «تاريخ قيد الملف» الذي لا وجود له هنا.
        if (string.IsNullOrWhiteSpace(request.InterventionDate))
            throw new ArgumentException("تاريخ التدخل مطلوب لملف «الجهة العامة متدخلة»");

        // الجهة العامة طالبة التدخل: صف واحد فقط، مربوطة بالسجل المرجعي (غيرها من «إضافة متدخل»).
        var initiators = (request.IntervenerPublicEntities ?? new())
            .Where(e => e is not null && (!string.IsNullOrWhiteSpace(e.Name) || e.RegistryId is not null))
            .ToList();
        if (initiators.Count == 0)
            throw new ArgumentException("اختر الجهة العامة المتدخلة من السجل المرجعي");
        if (initiators.Count > 1)
            throw new ArgumentException(
                "الجهة العامة المتدخلة واحدة فقط — أضف أي جهة أخرى من زر «إضافة متدخل»");
        if (initiators[0].RegistryId is null)
            throw new ArgumentException("الجهة العامة المتدخلة يجب أن تكون مربوطة بالسجل المرجعي");

        // طرف أصلي لكل دور: طالب تنفيذ + منفذ عليه (كلاهما بنموذج كامل).
        var parties = request.IntervenerParties ?? new();
        var hasApplicant = parties.Any(p => p is not null
            && !string.IsNullOrWhiteSpace(p.Name)
            && (string.IsNullOrWhiteSpace(p.Role)
                || string.Equals(p.Role.Trim(), IntervenerPartyRoleCatalog.Applicant, StringComparison.Ordinal)));
        var hasExecuted = parties.Any(p => p is not null
            && !string.IsNullOrWhiteSpace(p.Name)
            && string.Equals((p.Role ?? string.Empty).Trim(), IntervenerPartyRoleCatalog.Executed, StringComparison.Ordinal));

        if (!hasApplicant)
            throw new ArgumentException("يجب إدخال طالب تنفيذ أصلي واحد على الأقل");
        if (!hasExecuted)
            throw new ArgumentException("يجب إدخال منفذ عليه أصلي واحد على الأقل");

        // الطرف الجهة العامة يجب أن يكون مربوطًا بالسجل المرجعي (وإلا لا يُحلّ اسمه/فرعه).
        if (parties.Any(p => p is not null
            && PartyNatureCatalog.IsPublic(p.Nature)
            && !string.IsNullOrWhiteSpace(p.Name)
            && p.RegistryId is null))
            throw new ArgumentException("الطرف الجهة العامة يجب أن يكون مربوطًا بالسجل المرجعي");
    }

    /// <summary>
    /// حقول «الملف المرمم» لصفة «الجهة العامة طالبة ترميم» وحدها: رقم الملف المرمم
    /// وسنته إلزاميان (نوع الملف اختياري)، والسنة لا تكون مستقبلية. غير الترميم بلا أثر
    /// (والمطبِّع يُصفّر الحقول الثلاثة بغيرها).
    /// </summary>
    public static void ValidateRestorationSourceFields(DocumentUpsertRequest request, int currentYear)
    {
        if (!GeneralEntitySideProfiles.Of(request.GeneralEntitySide).HasRestoredFile)
            return;

        const string sideLabel = "الجهة العامة طالبة ترميم";

        if (string.IsNullOrWhiteSpace(request.RestoredFileNumber))
            throw new ArgumentException($"رقم الملف المرمم مطلوب لملف «{sideLabel}»");

        if (string.IsNullOrWhiteSpace(request.RestoredFileYear))
            throw new ArgumentException($"سنة الملف المرمم مطلوبة لملف «{sideLabel}»");

        // نفس قاعدة «سنة الملف» العامة ورسالتها (متضمنة تطبيع الأرقام العربية/الفارسية).
        ValidateFileYearNotFuture(request.RestoredFileYear, currentYear);
    }

    /// <summary>
    /// تطبيع القوائم القابلة للفراغ قبل أي تحقق: مُهيَّئات `= new()` لا تحمي من
    /// `null` صريح في JSON (ولا من عناصر `null` داخل المصفوفة) فينكسر `.Count`
    /// والترتيب والتكرار بـ `NullReferenceException` (500) بدل رفض 400 — تُستبدل
    /// بالفارغ وتُسقَط العناصر الفارغة (كـ`NormalizeHeirs` وسائر المطبِّعات).
    /// القوائم الأخرى تُستهلَك عبر مطبِّعات آمنة للفراغ فلا حاجة لها هنا.
    /// </summary>
    public static void NormalizeCollections(DocumentUpsertRequest request)
    {
        request.Guarantors = request.Guarantors?.Where(g => g is not null).ToList() ?? new();
        request.Assets = request.Assets?.Where(a => a is not null).ToList() ?? new();
        request.BorrowerHeirs = request.BorrowerHeirs?.Where(h => h is not null).ToList() ?? new();
        request.ExecutionApplicants = request.ExecutionApplicants?.Where(a => a is not null).ToList() ?? new();
        request.ExecutedNaturalPersons = request.ExecutedNaturalPersons?.Where(p => p is not null).ToList() ?? new();
        request.IntervenerPublicEntities = request.IntervenerPublicEntities?.Where(e => e is not null).ToList() ?? new();
        request.IntervenerParties = request.IntervenerParties?.Where(p => p is not null).ToList() ?? new();
    }

    /// <summary>
    /// قاعدة «لا يجتمع الممثل الشرعي مع الورثة»: المقترض/الكفيل في «طالبة تنفيذ» إمّا حيّ
    /// له ممثل شرعي، أو متوفى له ورثة — لا الاثنان.
    /// عائلة «منفذ عليها/عرض وايداع» خارج القاعدة: الطرف فيها حيٌّ دائمًا (وارث بصفته أو صاحب
    /// مصلحة)، والمورث المتوفى حقلٌ لا طرف؛ فلا ورثة تحت الطرف ولا تعارض مع الممثل.
    /// الشخص الاعتباري خارج القاعدة: ممثله «من يمثلها» لا الممثل الشرعي.
    /// </summary>
    public static void ValidateRepresentativeHeirExclusivity(DocumentUpsertRequest request)
    {
        var borrowerNature = DocumentText.NormalizePartyNature(request.BorrowerNature);
        if (!PartyNatureCatalog.IsLegal(borrowerNature)
            && DocumentText.NormalizeHeirs(request.BorrowerHeirs, null).Count > 0
            && !DocumentText.IsEmptyRepresentative(
                request.BorrowerRepresentativeName,
                request.BorrowerRepresentativeFather,
                request.BorrowerRepresentativeFamily))
        {
            throw new ArgumentException(
                "لا يجتمع الممثل الشرعي مع الورثة — المقترض: احذف الممثل الشرعي أو الورثة أولًا");
        }

        foreach (var g in request.Guarantors)
        {
            var nature = DocumentText.NormalizePartyNature(g.Nature);
            if (PartyNatureCatalog.IsLegal(nature)
                || DocumentText.NormalizeHeirs(g.Heirs, g.GuarantorNumber).Count == 0
                || DocumentText.IsEmptyRepresentative(g.RepresentativeName, g.RepresentativeFather, g.RepresentativeFamily))
                continue;

            throw new ArgumentException(
                $"لا يجتمع الممثل الشرعي مع الورثة — الكفيل {g.GuarantorNumber}: احذف الممثل الشرعي أو الورثة أولًا");
        }

        // عائلة «منفذ عليها/عرض وايداع»: الطرف حيٌّ دائمًا والمورث المتوفى حقلٌ لا طرف،
        // فلا ورثة تحت الطرف — لا حاجة لقاعدة الاجتماع هنا، والممثل سليم على أي صفة.
    }

    /// <summary>
    /// وجود أطراف الملف: عائلة «منفذ عليها/عرض وايداع» تتطلب ≥1 «طالب تنفيذ/عرض» و≥1
    /// «منفذ عليه» صريحين (الطرف حيٌّ يحمل صفته ومورثه). أما «الجهة العامة طالبة تنفيذ»
    /// فالدولة هي الطالبة ضمنًا، ويبقى شرطها القائم: مقترض باسم (المنفذ عليه).
    /// يُستدعى بعد تطبيع الصفة (`ValidateSide`) فلا يبقى `generalEntitySide` فارغًا.
    /// </summary>
    public static void ValidatePartiesPresent(DocumentUpsertRequest request)
    {
        var profile = GeneralEntitySideProfiles.Of(request.GeneralEntitySide);
        // صفة «الجهة العامة متدخلة»: أطرافها (طالب/منفذ عليه/جهة متدخلة) تُتحقق في
        // `ValidateIntervenerRequest`؛ لا تتبع نموذج المقترض/الكفلاء.
        if (profile.IsIntervener)
            return;

        if (profile.IsExecutedLike)
        {
            var hasApplicant = request.ExecutionApplicants?
                .Any(a => a is not null && !string.IsNullOrWhiteSpace(a.Name)) ?? false;
            var hasExecuted = (request.ExecutedPublicEntities?
                    .Any(e => e is not null && !string.IsNullOrWhiteSpace(e.EntityName)) ?? false)
                || (request.ExecutedNaturalPersons?
                    .Any(p => p is not null && !string.IsNullOrWhiteSpace(p.Name)) ?? false);

            if (!hasApplicant)
                throw new ArgumentException("يجب إدخال طالب تنفيذ/عرض واحد على الأقل");
            if (!hasExecuted)
                throw new ArgumentException("يجب إدخال منفذ عليه واحد على الأقل");
            return;
        }

        // «طالبة تنفيذ/ترميم»: المنفذ عليه (المقترض) إلزامي؛ الجهة الطالبة هي الدولة ضمنًا.
        if (!profile.HasBorrowerParties)
            return;
        if (string.IsNullOrWhiteSpace(request.BorrowerName))
            throw new ArgumentException("اسم المقترض مطلوب");
    }

    /// <summary>
    /// سقف ملاحق السند التنفيذي: الصفوف الفارغة تُتجاهل، والحد الأقصى 5. يُقرأ الطلب
    /// القديم (بلا قائمة) كملحق واحد للتوافق الخلفي.
    /// </summary>
    public static void ValidateAnnexes(DocumentUpsertRequest request)
    {
        var rows = DocumentAnnexText.Build(request);
        if (rows.Count > AnnexLimitsCatalog.MaxAnnexes)
            throw new ArgumentException(
                $"عدد ملاحق السند التنفيذي يتجاوز الحد الأقصى ({AnnexLimitsCatalog.MaxAnnexes})");
    }

    /// <summary>
    /// سقف أطراف الملف في صفة «الجهة العامة طالبة التنفيذ» (مصرفي/عادي):
    /// إجمالي المنفذ عليهم 50 شاملًا المقترض، أي حتى 49 صف كفلاء/منفذ عليهم آخرين
    /// (قرار المالك — `PartyLimitsCatalog`). ورثة الكفلاء والممثلون بلا سقف.
    /// رقم الكفيل هوية مستقرة فلا يقبل التكرار (يُفسد ربط الورثة والمقارنات)،
    /// ولا يتجاوز نطاق خانات القالب (1–49) وإلا سقط صامتًا من التوليد.
    /// </summary>
    public static void ValidateGuarantorCount(DocumentUpsertRequest request)
    {
        if (request.Guarantors.Count > PartyLimitsCatalog.MaxGuarantors)
            throw new ArgumentException(
                $"عدد الكفلاء/المنفذ عليهم الآخرين يتجاوز الحد الأقصى ({PartyLimitsCatalog.MaxGuarantors}) — الإجمالي مع المقترض {PartyLimitsCatalog.MaxTotalDebtors}");

        var outOfRange = request.Guarantors
            .Select(g => g.GuarantorNumber)
            .Where(n => n < 1 || n > PartyLimitsCatalog.MaxGuarantors)
            .Distinct()
            .ToList();
        if (outOfRange.Count > 0)
            throw new ArgumentException(
                $"أرقام الكفلاء خارج النطاق (1–{PartyLimitsCatalog.MaxGuarantors}): {string.Join("، ", outOfRange)} — لا خانات لها في القالب");

        var duplicates = request.Guarantors
            .GroupBy(g => g.GuarantorNumber)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        if (duplicates.Count > 0)
            throw new ArgumentException(
                $"أرقام الكفلاء مكررة: {string.Join("، ", duplicates)} — يجب أن يكون رقم كل كفيل فريدًا");
    }

    /// <summary>
    /// الملف المقيّد (بعد إدخال رقم الملف وسنة الملف) لا بد أن يحمل تاريخ قيد صالحًا،
    /// لأنه المعيار الوحيد في إحصاءات المتداول. وتُستثنى عائلة وضع «الجهة العامة منفذ عليها»
    /// لأن ملفها يقيده الخصم لا محامي الدولة، فتاريخ ورود الاخطار يغني عن تاريخ القيد.
    /// </summary>
    public static void ValidateRegistrationDate(DocumentUpsertRequest request)
    {
        // عائلة «منفذ عليها/عرض وايداع» و«الجهة العامة متدخلة» بلا «تاريخ قيد الملف»
        // (للتدخل مرساة مستقلة هي «تاريخ التدخل»)، و«طالبة تنفيذ/ترميم» تتطلبه.
        if (!GeneralEntitySideProfiles.Of(request.GeneralEntitySide).RequiresRegistrationDate)
            return;

        var hasFileNumber = !string.IsNullOrWhiteSpace(request.FileNumber);
        var hasFileYear = !string.IsNullOrWhiteSpace(request.FileYear);
        if (!hasFileNumber || !hasFileYear)
            return;

        if (string.IsNullOrWhiteSpace(request.FileRegistrationDate))
            throw new ArgumentException("تاريخ قيد الملف مطلوب عند إدخال رقم الملف وسنة الملف");

        if (!TryParseDate(request.FileRegistrationDate, out _))
            throw new ArgumentException("تاريخ قيد الملف غير صالح — استخدم مثال: 1/8/2026");
    }

    public static bool TryParseDate(string? value, out DateTime date)
    {
        var parsed = ActionDateParser.TryParse(value);
        if (parsed is { } result)
        {
            date = result;
            return true;
        }
        date = default;
        return false;
    }

    /// <summary>
    /// قاعدة عامة تسري على كل الكود: سنة الملف (رقم القيد/الأساس/الإعادة) لا تكون
    /// سنة مستقبلية — الحد الأقصى السنة الجارية بتوقيت دمشق. الفارغ مباح (مسودة/
    /// حقل اختياري)، وغير الرقمي يُترك لمساره القائم (لا تشديد جديد هنا).
    /// التطبيع الرقمي (عربية/فارسية ← لاتينية) قبل التحليل ليُمسك «٢٠٢٧» أيضًا.
    /// </summary>
    public static void ValidateFileYearNotFuture(string? fileYear, int currentYear)
    {
        var normalized = DigitNormalizer.NormalizeDigitsOrNull(fileYear);
        if (string.IsNullOrEmpty(normalized))
            return;
        if (int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
            && year > currentYear)
            throw new ArgumentException($"سنة الملف ({normalized}) لم تأتِ بعد — الحد الأقصى السنة الجارية ({currentYear})");
    }

    /// <summary>
    /// التاريخ في وضع «منفذ عليه» يُرسَل نصًا حرًا (مثال: 1/8/2026) فيُفسَّر ويُخزَّن زمنيًا
    /// في القاعدة. الفارغ يعني null، وغير الصالح يُرفض برسالة تحمل اسم الحقل.
    /// </summary>
    public static DateTime? ParseDateTime(string? value, string fieldName)
        => FreeDateParser.Parse(value, fieldName);

    public static void RequireField(Dictionary<string, string?> fields, string key, string label)
    {
        if (string.IsNullOrWhiteSpace(fields.GetValueOrDefault(key)))
            throw new ArgumentException($"يجب إدخال {label} على الأقل");
    }
}
