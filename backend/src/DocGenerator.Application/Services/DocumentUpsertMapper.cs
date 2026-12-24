using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Services;

/// <summary>
/// تطبيع طلبات إنشاء/تعديل المستند وتطبيقها على الكيان — منطق كتابة خالص يستهلكه
/// معالجَا <c>CreateDocumentCommand</c>/<c>UpdateDocumentCommand</c>. كان ضمن خدمة
/// المستندات قبل أن تنتقل قراءاتها إلى معالجات استعلام (`P4-01cq`).
/// </summary>
internal static class DocumentUpsertMapper
{
    internal static void ApplyRequest(Document doc, DocumentUpsertRequest r)
    {
        // W1/B3: تحقق مالي مركزي قبل أي إسناد — لا سالب/تجاوز/كسور أكثر من منزلتين.
        DocumentAmountPolicy.EnsureValid(r.AmountNumeric, "المبلغ");
        DocumentAmountPolicy.EnsureValid(r.Amount2Numeric, "المبلغ الثاني");
        DocumentAmountPolicy.EnsureValid(r.Amount3Numeric, "المبلغ الثالث");
        DocumentAmountPolicy.EnsureValid(r.InclusionAmountNumeric, "مبلغ الضم");
        DocumentAmountPolicy.EnsureValid(r.InclusionAmount2Numeric, "مبلغ الضم الثاني");
        DocumentAmountPolicy.EnsureValid(r.InclusionAmount3Numeric, "مبلغ الضم الثالث");
        DocumentAmountPolicy.EnsureValid(r.ExecutedRequiredAmount, "المبلغ المطلوب");
        DocumentAmountPolicy.EnsureValid(r.ExecutedRequiredAmount2, "المبلغ المطلوب الثاني");
        DocumentAmountPolicy.EnsureValid(r.ExecutedRequiredAmount3, "المبلغ المطلوب الثالث");
        DocumentAmountPolicy.EnsureValid(r.ExecutedPaidAmount, "المبلغ المدفوع");
        DocumentAmountPolicy.EnsureValid(r.ExecutedPaidAmount2, "المبلغ المدفوع الثاني");
        DocumentAmountPolicy.EnsureValid(r.ExecutedPaidAmount3, "المبلغ المدفوع الثالث");
        // صفة الملف تُثبَّت عند الإنشاء ولا تُغيَّر عند التعديل (الموافقة المعتمدة):
        // على التعديل يبقى جانب الملف كما هو مهما أُرسل في الطلب.
        // (ValidateSide تطبَّعت القيمة مسبقًا إلى قيمة صالحة غير فارغة).
        if (doc.Id == 0 || doc.GeneralEntitySide == r.GeneralEntitySide)
            doc.GeneralEntitySide = r.GeneralEntitySide!;

        // خريطة قدرات الصفة: مصدر واحد للقرارات غير الاستعلامية أدناه (الكتابة/التصفير).
        var sideProfile = GeneralEntitySideProfiles.Of(doc.GeneralEntitySide);

        doc.DocumentType = r.DocumentType;
        doc.BorrowerName = r.BorrowerName;
        doc.BorrowerFather = r.BorrowerFather;
        doc.BorrowerFamily = r.BorrowerFamily;
        doc.BorrowerMother = r.BorrowerMother;
        doc.BorrowerBirth = r.BorrowerBirth;
        doc.BorrowerRegister = r.BorrowerRegister;
        doc.BorrowerNationalId = r.BorrowerNationalId;
        doc.BorrowerAddress = r.BorrowerAddress;
        doc.BorrowerAddressType = r.BorrowerAddressType;

        var rep = DocumentText.NormalizeRepresentativeFields(
            r.BorrowerRepresentativeName, r.BorrowerRepresentativeFather, r.BorrowerRepresentativeFamily,
            r.BorrowerRepresentativeCapacity, r.BorrowerRepresentativeAddressType, r.BorrowerRepresentativeAddress);
        doc.BorrowerRepresentativeName = rep.Name;
        doc.BorrowerRepresentativeFather = rep.Father;
        doc.BorrowerRepresentativeFamily = rep.Family;
        doc.BorrowerRepresentativeCapacity = rep.Capacity;
        doc.BorrowerRepresentativeAddressType = rep.AddressType;
        doc.BorrowerRepresentativeAddress = rep.Address;

        // طبيعة المقترض: الاعتباري يحمل اسم الشخص الاعتباري في BorrowerName وتُصفَّر حقول الهوية
        // الطبيعية والممثل الشرعي والورثة (مفاهيم تخص الشخص الطبيعي)، ويُحتفظ برقم التسجيل ومن يمثله.
        // الطبيعي يُصفِّر الحقول الاعتبارية.
        doc.BorrowerNature = DocumentText.NormalizePartyNature(r.BorrowerNature);
        if (PartyNatureCatalog.IsLegal(doc.BorrowerNature))
        {
            doc.BorrowerFather = null;
            doc.BorrowerFamily = null;
            doc.BorrowerMother = null;
            doc.BorrowerBirth = null;
            doc.BorrowerRegister = null;
            doc.BorrowerNationalId = null;
            doc.BorrowerRegistrationNumber = (r.BorrowerRegistrationNumber ?? string.Empty).Trim();
            doc.BorrowerRepresentedBy = (r.BorrowerRepresentedBy ?? string.Empty).Trim();
            doc.BorrowerRepresentativeName = null;
            doc.BorrowerRepresentativeFather = null;
            doc.BorrowerRepresentativeFamily = null;
            doc.BorrowerRepresentativeCapacity = null;
            doc.BorrowerRepresentativeAddressType = null;
            doc.BorrowerRepresentativeAddress = null;
        }
        else
        {
            doc.BorrowerRegistrationNumber = null;
            doc.BorrowerRepresentedBy = null;
        }

        doc.ContractType = r.ContractType;
        // دفاع مزدوج مع ValidateContractType: القيمة المخزَّنة مطبَّعة دائمًا (تشذيب الفراغ،
        // مع حفظ null) فلا تتباعد دلالة «عادي/مصرفي» بين SQL/C#/الواجهة.
        doc.ContractTypeSelector = ContractTypeCatalog.Normalize(r.ContractTypeSelector);
        doc.PrecautionaryType = ContractTypeCatalog.IsPrecautionary(doc.ContractTypeSelector)
            ? PrecautionaryTypeCatalog.Normalize(r.PrecautionaryType)
            : null;
        doc.LawsuitBaseNumber = ContractTypeCatalog.IsPrecautionary(doc.ContractTypeSelector)
            ? NormalizeOptionalText(r.LawsuitBaseNumber)
            : null;
        doc.ContractNumber = r.ContractNumber;
        doc.ContractDate = r.ContractDate;
        // الملاحق: الجدول الفرعي هو المصدر. الأعمدة المفردة القديمة تبقى كما هي
        // (قراءة فقط) ولا تُكتب بعد الآن.
        doc.Annexes.Clear();
        foreach (var annex in DocumentAnnexText.Build(r))
            doc.Annexes.Add(annex);
        doc.InclusionText = r.InclusionText;
        // «الملاحظات» أُزيلت من نوع السند «احتياطي» (قرار المالك) فلا تُكتب له.
        doc.InclusionNotes = ContractTypeCatalog.IsPrecautionary(doc.ContractTypeSelector)
            ? null
            : r.InclusionNotes;
        // المبالغ: الأرقام والعملات من الطلب، والتفقيط مشتقّ خادميًا من الرقم الجديد
        // (`DocumentText.DeriveAmountWords`) — لا يُقبل نص العميل أصلًا.
        doc.AmountWords = DocumentText.DeriveAmountWords(doc.AmountNumeric, r.AmountNumeric ?? 0, r.Currency, doc.AmountWords);
        doc.AmountNumeric = r.AmountNumeric ?? 0;
        doc.Currency = r.Currency;
        doc.Amount2Words = DocumentText.DeriveAmountWords(doc.Amount2Numeric, r.Amount2Numeric ?? 0, r.Currency2, doc.Amount2Words);
        doc.Amount2Numeric = r.Amount2Numeric ?? 0;
        doc.Currency2 = r.Currency2;
        doc.Amount3Words = DocumentText.DeriveAmountWords(doc.Amount3Numeric, r.Amount3Numeric ?? 0, r.Currency3, doc.Amount3Words);
        doc.Amount3Numeric = r.Amount3Numeric ?? 0;
        doc.Currency3 = r.Currency3;
        doc.InclusionAmountWords = DocumentText.DeriveAmountWords(doc.InclusionAmountNumeric, r.InclusionAmountNumeric ?? 0, r.InclusionCurrency, doc.InclusionAmountWords);
        doc.InclusionAmountNumeric = r.InclusionAmountNumeric ?? 0;
        doc.InclusionCurrency = r.InclusionCurrency;
        doc.InclusionAmount2Words = DocumentText.DeriveAmountWords(doc.InclusionAmount2Numeric, r.InclusionAmount2Numeric ?? 0, r.InclusionCurrency2, doc.InclusionAmount2Words);
        doc.InclusionAmount2Numeric = r.InclusionAmount2Numeric ?? 0;
        doc.InclusionCurrency2 = r.InclusionCurrency2;
        doc.InclusionAmount3Words = DocumentText.DeriveAmountWords(doc.InclusionAmount3Numeric, r.InclusionAmount3Numeric ?? 0, r.InclusionCurrency3, doc.InclusionAmount3Words);
        doc.InclusionAmount3Numeric = r.InclusionAmount3Numeric ?? 0;
        doc.InclusionCurrency3 = r.InclusionCurrency3;
        // العقد: الخادم يشتق Court/CourtNorm من الدائرة ويتجاهل نص العميل دائمًا (لا 400) —
        // يُضبط في Create/Update عبر ApplyCircuitDerivation بعد ApplyRequest.
        // التطبيع الرقمي مركزيًا: الثقب 123 مقابل ١٢٣ يُغلق هنا للإنشاء/التعديل.
        doc.FileNumber = DigitNormalizer.NormalizeDigitsOrNull(r.FileNumber);
        doc.FileType = r.FileType;
        doc.FileYear = DigitNormalizer.NormalizeDigitsOrNull(r.FileYear);
        // حقول «الملف المرمم» تخص صفة الترميم وحدها وتُصفَّر بغيرها. الرقم/السنة
        // يُطبَّعان رقميًا كـ`FileNumber`/`FileYear`، والنوع نص حر مشذَّب.
        if (sideProfile.HasRestoredFile)
        {
            doc.RestoredFileNumber = DigitNormalizer.NormalizeDigitsOrNull(r.RestoredFileNumber);
            doc.RestoredFileType = NormalizeOptionalText(r.RestoredFileType);
            doc.RestoredFileYear = DigitNormalizer.NormalizeDigitsOrNull(r.RestoredFileYear);
        }
        else
        {
            doc.RestoredFileNumber = null;
            doc.RestoredFileType = null;
            doc.RestoredFileYear = null;
        }
        doc.FileIncoming = r.FileIncoming;
        doc.FileIncomingDate = r.FileIncomingDate;
        doc.UnderFilingNumber = r.UnderFilingNumber;
        doc.BranchName = r.BranchName;
        doc.SeizureDate = r.SeizureDate;
        doc.ImmediateActions = r.ImmediateActions;
        doc.Notes = r.Notes;

        // حقلا ورود الملف خاصان بوضع «طالبة تنفيذ» و«طالبة ترميم» فقط ويُصفَّران بغيرهما
        // («منفذ عليها/عرض وايداع» و«الجهة العامة متدخلة»).
        if (sideProfile.HasFileArrival)
        {
            var arrivalNumber = (r.FileArrivalNumber ?? string.Empty).Trim();
            var arrivalDate = (r.FileArrivalDate ?? string.Empty).Trim();
            doc.FileArrivalNumber = string.IsNullOrEmpty(arrivalNumber) ? null : arrivalNumber;
            doc.FileArrivalDate = string.IsNullOrEmpty(arrivalDate) ? null : arrivalDate;
        }
        else
        {
            doc.FileArrivalNumber = null;
            doc.FileArrivalDate = null;
        }

        // حقول عائلة وضع «منفذ عليه» (Executed + Deposit): تُطبَّق على ملفات هذه الصفة فقط،
        // وتُصفَّر خارجها. صفة العرض لا تحمل وصفًا إضافيًا (ExecutedDescription) بل تاريخ إيداع.
        if (sideProfile.IsExecutedLike)
        {
            var executedStatus = string.IsNullOrWhiteSpace(r.ExecutedStatus)
                ? ExecutedStatusCatalog.None
                : r.ExecutedStatus.Trim();
            if (!ExecutedStatusCatalog.ValidStatuses.Contains(executedStatus))
                throw new ArgumentException("حالة وضع (متداول/منفذ/مشطوب) غير صالحة");

            // شطبٌ جديد بتاريخ مصرّح يُحفظ كما هو؛ شطبٌ جديد بتاريـخ فارغ يحمل تاريخ الآن؛
            // وإعادة شطب (كان مشطوبًا قبل التعديل) بلا تاريخ صريح تُبقي تاريخها السابق —
            // فلا يُعاد استخدام تاريخ شطب قديمٍ كحدثٍ جديد (يوحّد مع قاعدة Status.cs).
            var wasStruckOff = ExecutedStatusCatalog.IsStruckOff(doc.ExecutedStatus);
            doc.ExecutedStatus = ExecutedStatusCatalog.IsStored(executedStatus) ? executedStatus : ExecutedStatusCatalog.None;
            if (doc.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
            {
                var submitted = DocumentValidator.ParseDateTime(r.StruckOffDate, "تاريخ الشطب");
                if (submitted is not null)
                    doc.StruckOffDate = submitted;
                else if (!wasStruckOff)
                    doc.StruckOffDate = DateTime.UtcNow;
            }
            doc.ExecutedDescription = doc.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                ? (r.ExecutedDescription ?? string.Empty).Trim()
                : null;
            doc.FileReceiptDate = DocumentValidator.ParseDateTime(r.FileReceiptDate, "تاريخ ورود الاخطار");
            doc.FileReceiptNumber = (r.FileReceiptNumber ?? string.Empty).Trim();
            doc.ExecutedRequiredAmount = r.ExecutedRequiredAmount;
            doc.ExecutedRequiredCurrency = r.ExecutedRequiredCurrency;
            doc.ExecutedRequiredAmount2 = r.ExecutedRequiredAmount2;
            doc.ExecutedRequiredCurrency2 = r.ExecutedRequiredCurrency2;
            doc.ExecutedRequiredAmount3 = r.ExecutedRequiredAmount3;
            doc.ExecutedRequiredCurrency3 = r.ExecutedRequiredCurrency3;
            doc.ExecutedPaidAmount = r.ExecutedPaidAmount;
            doc.ExecutedPaidCurrency = r.ExecutedPaidCurrency;
            doc.ExecutedPaidAmount2 = r.ExecutedPaidAmount2;
            doc.ExecutedPaidCurrency2 = r.ExecutedPaidCurrency2;
            doc.ExecutedPaidAmount3 = r.ExecutedPaidAmount3;
            doc.ExecutedPaidCurrency3 = r.ExecutedPaidCurrency3;
            doc.ExecutedDepositDate = doc.GeneralEntitySide == GeneralEntitySideCatalog.Deposit
                ? DocumentValidator.ParseDateTime(r.ExecutedDepositDate, "تاريخ ايداعه حساب الجهة العامة")
                : null;
            doc.ExecutedExecutionDate = doc.GeneralEntitySide == GeneralEntitySideCatalog.Executed
                ? DocumentValidator.ParseDateTime(r.ExecutedExecutionDate, "تاريخ التنفيذ")
                : null;
            // W1/B1: «سبق تنفيذ الإيداع» كان يُضبط في مسار تغيير الحالة وحده، فملف أُنشئ/
            // عُدّل بحالة «منفذ» من النموذج يبقى false؛ وإرجاعه لاحقًا يُسقط مبلغه من
            // إحصاءات المدير. يُثبَّت هنا مركزيًا ولا يُعاد إلى false أبدًا (تاريخي).
            if (doc.GeneralEntitySide == GeneralEntitySideCatalog.Deposit
                && doc.ExecutedStatus == ExecutedStatusCatalog.Executed)
            {
                doc.WasDepositExecuted = true;
            }
        }
        else
        {
            doc.ExecutedStatus = ExecutedStatusCatalog.None;
            doc.ExecutedDescription = null;
            doc.FileReceiptDate = null;
            doc.FileReceiptNumber = null;
            doc.ExecutedRequiredAmount = null;
            doc.ExecutedRequiredCurrency = null;
            doc.ExecutedRequiredAmount2 = null;
            doc.ExecutedRequiredCurrency2 = null;
            doc.ExecutedRequiredAmount3 = null;
            doc.ExecutedRequiredCurrency3 = null;
            doc.ExecutedPaidAmount = null;
            doc.ExecutedPaidCurrency = null;
            doc.ExecutedPaidAmount2 = null;
            doc.ExecutedPaidCurrency2 = null;
            doc.ExecutedPaidAmount3 = null;
            doc.ExecutedPaidCurrency3 = null;
            doc.ExecutedDepositDate = null;
            doc.ExecutedExecutionDate = null;
            // صفة «الجهة العامة متدخلة»: تستخدم حقلي ورود الإخطار (لا ورود الملف)، وتُملأ
            // حقولها الخاصة: تاريخ التدخل (مرساة الفترة) + كتاب الجهة العامة + موضوع التدخل.
            if (sideProfile.IsIntervener)
            {
                doc.FileReceiptDate = DocumentValidator.ParseDateTime(r.FileReceiptDate, "تاريخ ورود الاخطار");
                doc.FileReceiptNumber = (r.FileReceiptNumber ?? string.Empty).Trim();
                doc.InterventionDate = DocumentValidator.ParseDateTime(r.InterventionDate, "تاريخ التدخل");
                doc.PublicEntityLetterNumber = NormalizeOptionalText(r.PublicEntityLetterNumber);
                doc.PublicEntityLetterDate = DocumentValidator.ParseDateTime(r.PublicEntityLetterDate, "تاريخ كتاب الجهة العامة");
                doc.InterventionSubject = NormalizeOptionalText(r.InterventionSubject);
            }
            else
            {
                doc.InterventionDate = null;
                doc.PublicEntityLetterNumber = null;
                doc.PublicEntityLetterDate = null;
                doc.InterventionSubject = null;
            }
            // لا يُمس StruckOffDate هنا: يديره DocumentStatusService، ويبقى تاريخًا
            // محفوظًا بعد إعادة الملف المشطوب إلى المتداول لعرضه في السجل.
        }

        // أطراف عائلة «منفذ عليها/عرض وايداع»: الطرف حيٌّ دائمًا (صفته ومورثه حقولٌ عليه)،
        // فلا قائمة ورثة تحت الطرف.
        doc.ExecutionApplicants.Clear();
        foreach (var a in NormalizeExecutionApplicants(r.ExecutionApplicants))
            doc.ExecutionApplicants.Add(a);

        doc.ExecutedPublicEntities.Clear();
        foreach (var e in NormalizeExecutedPublicEntities(r.ExecutedPublicEntities))
            doc.ExecutedPublicEntities.Add(e);

        // قائمة الجهات طالبة التنفيذ/الترميم: تخص وضعي «طالبة تنفيذ» و«طالبة ترميم» فقط
        // وتُصفَّر بغيرهما. لا تُستخدم `!IsExecutedLike` هنا: أي صفة مستقبلية ليست منفذًا
        // عليها كانت ستُحوِّل نص `Applicant` القديم إلى صف جهة عامة وهمي بلا RegistryId،
        // ولا تُستخدم `IsApplicantLike` لأنها تشمل «الجهة العامة متدخلة» ذات القائمة الخاصة.
        doc.ApplicantPublicEntities.Clear();
        if (sideProfile.HasApplicantEntities)
        {
            var applicantList = r.ApplicantPublicEntities;
            // توافق مع الطلبات القديمة: نص «طالب التنفيذ» المرسل بلا قائمة يُعامَل كجهة واحدة.
            if ((applicantList is null || applicantList.Count == 0) && !string.IsNullOrWhiteSpace(r.Applicant))
                applicantList = new List<ApplicantPublicEntityDto> { new(null, r.Applicant, null) };
            foreach (var a in DocumentText.NormalizeApplicantPublicEntities(applicantList))
                doc.ApplicantPublicEntities.Add(a);
        }
        else
        {
            // النص القديم `Applicant` لا يخصّ أوضاع «منفذ عليه/عرض وايداع»؛ تصفيره يمنع
            // بقاء اسم طالب تنفيذ قديم في حقل عرض يُقرأ احتياطيًا في الواجهة.
            doc.Applicant = null;
        }

        doc.ExecutedNaturalPersons.Clear();
        foreach (var p in NormalizeExecutedNaturalPersons(r.ExecutedNaturalPersons))
            doc.ExecutedNaturalPersons.Add(p);

        // صفة «الجهة العامة متدخلة»: الجهة المتدخلة (صف واحد) والأطراف الأصلية (طالب/منفذ عليه).
        doc.IntervenerPublicEntities.Clear();
        doc.IntervenerParties.Clear();
        if (sideProfile.IsIntervener)
        {
            foreach (var e in NormalizeIntervenerPublicEntities(r.IntervenerPublicEntities))
                doc.IntervenerPublicEntities.Add(e);
            foreach (var p in NormalizeIntervenerParties(r.IntervenerParties))
                doc.IntervenerParties.Add(p);
        }

        doc.Guarantors.Clear();
        foreach (var g in r.Guarantors.OrderBy(g => g.GuarantorNumber))
            doc.Guarantors.Add(DocumentText.BuildGuarantor(g));

        // الورثة: صفوف بلا اسم ثلاثي تُتجاهل، ونوع العنوان غير الصالح يُعيَّر إلى «عنوان».
        // لا ورثة لشخص اعتباري (ورثة تخص الشخص الطبيعي المتوفى فقط).
        doc.Heirs.Clear();
        if (!PartyNatureCatalog.IsLegal(doc.BorrowerNature))
            foreach (var h in DocumentText.NormalizeHeirs(r.BorrowerHeirs, null))
                doc.Heirs.Add(h);
        foreach (var g in r.Guarantors)
            if (!PartyNatureCatalog.IsLegal(DocumentText.NormalizePartyNature(g.Nature)))
                foreach (var h in DocumentText.NormalizeHeirs(g.Heirs, g.GuarantorNumber))
                    doc.Heirs.Add(h);

        doc.Assets.Clear();
        foreach (var re in r.Assets)
            doc.Assets.Add(DocumentText.BuildAsset(re));
    }

    /// <summary>
    /// تطبيع طلبات التنفيذ: يُتجاهل الطلب بلا اسم ثلاثي، ويُقيَّد نوع التمثيل بالقيم المسموح بها
    /// («أصالة»/«إضافة لتركة»/«أصالة وإضافة») مع معاملة أي قيمة أخرى أو فارغة كـ«أصالة»،
    /// ويلزم اسم المورث مع صفتي التركة. الطرف حيٌّ دائمًا (لا قائمة ورثة تحته — كل وارث صفّ
    /// مستقل)، ويُطبَّع الممثل الشرعي (إن وُجد بغير اسم ثلاثي فارغ) فيُصفَّر عند الغياب.
    /// </summary>
    private static List<ExecutionApplicant> NormalizeExecutionApplicants(IEnumerable<ExecutionApplicantDto>? applicants)
    {
        var result = new List<ExecutionApplicant>();
        if (applicants is null)
            return result;

        foreach (var a in applicants)
        {
            var name = (a.Name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var nature = DocumentText.NormalizePartyNature(a.Nature);
            var isLegal = PartyNatureCatalog.IsLegal(nature);

            // الشخص الاعتباري بلا تمثيل بالتركة ولا ممثل شرعي: تُصفَّر حقول الهوية الطبيعية
            // ويُحتفظ برقم التسجيل ومن يمثلها ونوع العنوان وعنوانه.
            var representationType = isLegal
                ? "أصالة"
                : NormalizeApplicantRepresentation(a.RepresentationType);
            var hasEstate = !isLegal && RepresentationTypeCatalog.IsEstate(representationType);
            var hasRep = !isLegal && !DocumentText.IsEmptyRepresentative(a.RepresentativeName, a.RepresentativeFather, a.RepresentativeFamily);
            // §5.2: المورث المتوفى إلزامي مع صفة التركة — لا وارث بلا مورث معروف.
            if (hasEstate && string.IsNullOrWhiteSpace(a.DeceasedName))
                throw new ArgumentException(
                    $"اسم المورث المتوفى مطلوب عند اختيار «إضافة لتركة» أو «أصالة وإضافة» — طالب التنفيذ {name}");

            var applicant = new ExecutionApplicant
            {
                Name = name,
                ApplicantNature = nature,
                ApplicantRegistrationNumber = isLegal ? (a.RegistrationNumber ?? string.Empty).Trim() : null,
                ApplicantRepresentedBy = isLegal ? (a.RepresentedBy ?? string.Empty).Trim() : null,
                ApplicantAddressType = isLegal ? (a.AddressType ?? string.Empty).Trim() : null,
                ApplicantAddress = isLegal ? (a.Address ?? string.Empty).Trim() : null,
                Father = isLegal ? null : (a.Father ?? string.Empty).Trim(),
                Family = isLegal ? null : (a.Family ?? string.Empty).Trim(),
                // الممثل الشرعي المهيكل هو المصدر حين يوجد؛ لا يُبقى «الوكيل القانوني» النصي معه
                // (الواجهة تصفّره، والخلفية تصفّره دفاعًا حتى لا يتكرر الممثل في النصوص).
                LegalRepresentative = isLegal || hasRep ? null : (a.LegalRepresentative ?? string.Empty).Trim(),
                RepresentationType = representationType,
                DeceasedName = hasEstate ? (a.DeceasedName ?? string.Empty).Trim() : null,
                DeceasedFather = hasEstate ? (a.DeceasedFather ?? string.Empty).Trim() : null,
                DeceasedFamily = hasEstate ? (a.DeceasedFamily ?? string.Empty).Trim() : null,
                RepresentativeName = hasRep ? (a.RepresentativeName ?? string.Empty).Trim() : null,
                RepresentativeFather = hasRep ? (a.RepresentativeFather ?? string.Empty).Trim() : null,
                RepresentativeFamily = hasRep ? (a.RepresentativeFamily ?? string.Empty).Trim() : null,
                RepresentativeCapacity = hasRep ? DocumentText.NormalizeRepresentativeCapacity(a.RepresentativeCapacity) : null,
                RepresentativeLegalRepresentative = hasRep ? (a.RepresentativeLegalRepresentative ?? string.Empty).Trim() : null,
                // الربط السجلي لطالب التنفيذ/العرض الاعتباري أُلغي بقرار المالك:
                // الاسم حر دائمًا، ويبقى عمود RegistryId التاريخي غير مستخدم.
                RegistryId = null,
            };
            result.Add(applicant);
        }

        return result;
    }

    /// <summary>
    /// تطبيع المنفذ عليهم الاعتباريين (جهة عامة أو شخص اعتباري): يُتجاهل ما بلا اسم، ويُقصّ
    /// اسمه وفرعه. عند الطبيعة (legal) تُعبَّأ حقول الشخص الاعتباري (رقم التسجيل/من يمثلها/العنوان)
    /// ويُصفَّر فرع الجهة العامة؛ وعند (public) تُصفَّر حقول الشخص الاعتباري.
    /// </summary>
    private static List<ExecutedPublicEntity> NormalizeExecutedPublicEntities(IEnumerable<ExecutedPublicEntityDto>? entities)
    {
        var result = new List<ExecutedPublicEntity>();
        if (entities is null)
            return result;

        foreach (var e in entities)
        {
            var name = (e.EntityName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var nature = NormalizeEntityNature(e.Nature);
            var isLegal = PartyNatureCatalog.IsLegal(nature);
            result.Add(new ExecutedPublicEntity
            {
                EntityName = name,
                EntityBranch = isLegal ? null : (e.EntityBranch ?? string.Empty).Trim(),
                Governorate = (e.Governorate ?? string.Empty).Trim(),
                // ربط السجل المرجعي خاص بجهات الدولة العامة لا بالأشخاص الاعتباريين.
                RegistryId = isLegal ? null : e.RegistryId,
                EntityNature = nature,
                RegistrationNumber = isLegal ? (e.RegistrationNumber ?? string.Empty).Trim() : null,
                RepresentedBy = isLegal ? (e.RepresentedBy ?? string.Empty).Trim() : null,
                AddressType = isLegal ? (e.AddressType ?? string.Empty).Trim() : null,
                Address = isLegal ? (e.Address ?? string.Empty).Trim() : null,
            });
        }

        return result;
    }


    /// <summary>
    /// تطبيع الأشخاص الطبيعيين المنفذ عليهم: يُتجاهل ما بلا اسم ثلاثي، ويُقيَّد نوع العنوان
    /// («عنوان»/«وكيل») مع معاملة أي قيمة أخرى كـ«عنوان»، ونوع التمثيل («أصالة»/«إضافة لتركة»/
    /// «أصالة وإضافة») مع معاملة أي قيمة أخرى كـ«أصالة» وإلزام اسم المورث مع صفتي التركة.
    /// الطرف حيٌّ (لا قائمة ورثة تحته)، ويُطبَّع الممثل الشرعي (إن وُجد) فيُصفَّر عند الغياب.
    /// </summary>
    private static List<ExecutedNaturalPerson> NormalizeExecutedNaturalPersons(IEnumerable<ExecutedNaturalPersonDto>? persons)
    {
        var result = new List<ExecutedNaturalPerson>();
        if (persons is null)
            return result;

        foreach (var p in persons)
        {
            var name = (p.Name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var addressType = (p.AddressType ?? string.Empty).Trim();
            if (addressType != "وكيل")
                addressType = "عنوان";

            var representationType = (p.RepresentationType ?? string.Empty).Trim();
            if (!RepresentationTypeCatalog.IsEstate(representationType))
                representationType = RepresentationTypeCatalog.Original;
            var hasEstate = RepresentationTypeCatalog.IsEstate(representationType);
            // §5.2: المورث المتوفى إلزامي مع صفة التركة — لا وارث بلا مورث معروف.
            if (hasEstate && string.IsNullOrWhiteSpace(p.DeceasedName))
                throw new ArgumentException(
                    $"اسم المورث المتوفى مطلوب عند اختيار «إضافة لتركة» أو «أصالة وإضافة» — المنفذ عليه {name}");
            var rep = DocumentText.NormalizeRepresentativeFields(
                p.RepresentativeName, p.RepresentativeFather, p.RepresentativeFamily,
                p.RepresentativeCapacity, p.RepresentativeAddressType, p.RepresentativeAddress);

            var person = new ExecutedNaturalPerson
            {
                Name = name,
                Father = (p.Father ?? string.Empty).Trim(),
                Family = (p.Family ?? string.Empty).Trim(),
                AddressType = addressType,
                AddressOrRepresentative = (p.AddressOrRepresentative ?? string.Empty).Trim(),
                RepresentationType = representationType,
                DeceasedName = hasEstate ? (p.DeceasedName ?? string.Empty).Trim() : null,
                DeceasedFather = hasEstate ? (p.DeceasedFather ?? string.Empty).Trim() : null,
                DeceasedFamily = hasEstate ? (p.DeceasedFamily ?? string.Empty).Trim() : null,
                RepresentativeName = rep.Name,
                RepresentativeFather = rep.Father,
                RepresentativeFamily = rep.Family,
                RepresentativeCapacity = rep.Capacity,
                RepresentativeAddressType = rep.AddressType,
                RepresentativeAddress = rep.Address,
            };
            result.Add(person);
        }

        return result;
    }

    /// <summary>
    /// طبيعة المنفذ عليه الاعتباري في وضع «منفذ عليه»: جهة عامة (public) أو شخص اعتباري (legal)؛
    /// أي قيمة أخرى أو فارغة تُعيَّر إلى «جهة عامة».
    /// </summary>
    private static string NormalizeEntityNature(string? nature)
    {
        var value = (nature ?? string.Empty).Trim();
        return PartyNatureCatalog.ValidEntityNatures.Contains(value) ? value : PartyNatureCatalog.PublicEntity;
    }

    /// <summary>
    /// نوع تمثيل طالب التنفيذ المقبول: أصالة / إضافة لتركة / أصالة وإضافة؛ أي قيمة أخرى أو فارغة
    /// تُعيَّر إلى «أصالة».
    /// </summary>
    private static string NormalizeApplicantRepresentation(string? representationType)
    {
        var value = (representationType ?? string.Empty).Trim();
        return RepresentationTypeCatalog.Normalize(value);
    }

    /// <summary>
    /// تطبيع «الجهة العامة طالبة التدخل»: صف واحد فقط (غيرها يدخل من «إضافة متدخل»)،
    /// ويُتجاهل الصف الفارغ تمامًا (بلا اسم وبلا قيد سجلي).
    /// </summary>
    private static List<IntervenerPublicEntity> NormalizeIntervenerPublicEntities(
        IEnumerable<IntervenerPublicEntityDto>? entities)
    {
        var result = new List<IntervenerPublicEntity>();
        if (entities is null)
            return result;

        var entity = entities.FirstOrDefault(e => e is not null
            && (!string.IsNullOrWhiteSpace(e.Name) || e.RegistryId is not null));
        if (entity is null)
            return result;

        result.Add(new IntervenerPublicEntity
        {
            Name = (entity.Name ?? string.Empty).Trim(),
            Branch = (entity.Branch ?? string.Empty).Trim(),
            Governorate = (entity.Governorate ?? string.Empty).Trim(),
            RegistryId = entity.RegistryId,
        });
        return result;
    }

    /// <summary>
    /// تطبيع الأطراف الأصلية في ملف «الجهة العامة متدخلة» (جدول موحّد بعمود الدور والطبيعة):
    /// يُتجاهل ما بلا اسم، ويُقيَّد الدور (طالب/منفذ عليه) والطبيعة (طبيعي/اعتباري/جهة عامة)،
    /// ويُعامل الطرف الطبيعي بـ«الوارث أولًا» (صفة تمثيل + مورث إلزامي مع صفتي التركة، بلا
    /// قائمة ورثة)، ويُطبَّع الممثل الشرعي الاختياري. الجهة العامة تُربط بالسجل المرجعي.
    /// </summary>
    private static List<IntervenerParty> NormalizeIntervenerParties(
        IEnumerable<IntervenerPartyDto>? parties)
    {
        var result = new List<IntervenerParty>();
        if (parties is null)
            return result;

        foreach (var p in parties)
        {
            if (p is null)
                continue;

            var name = (p.Name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var role = NormalizeIntervenerRole(p.Role);
            var nature = NormalizeIntervenerPartyNature(p.Nature);
            var isNatural = nature == PartyNatureCatalog.Natural;
            var isLegal = nature == PartyNatureCatalog.Legal;
            var isPublic = nature == PartyNatureCatalog.PublicEntity;

            var representationType = isNatural
                ? NormalizeApplicantRepresentation(p.RepresentationType)
                : RepresentationTypeCatalog.Original;
            var hasEstate = isNatural && RepresentationTypeCatalog.IsEstate(representationType);
            // §5.2 (W13): لا وارث بلا مورث معروف.
            if (hasEstate && string.IsNullOrWhiteSpace(p.DeceasedName))
                throw new ArgumentException(
                    $"اسم المورث المتوفى مطلوب عند اختيار «إضافة لتركة» أو «أصالة وإضافة» — {IntervenerPartyRoleCatalog.ToLabel(role)} {name}");

            var rep = DocumentText.NormalizeRepresentativeFields(
                p.RepresentativeName, p.RepresentativeFather, p.RepresentativeFamily,
                p.RepresentativeCapacity, p.RepresentativeAddressType, p.RepresentativeAddress);

            result.Add(new IntervenerParty
            {
                Role = role,
                PartyNature = nature,
                Name = name,
                Father = isNatural ? (p.Father ?? string.Empty).Trim() : null,
                Family = isNatural ? (p.Family ?? string.Empty).Trim() : null,
                Mother = isNatural ? (p.Mother ?? string.Empty).Trim() : null,
                Birth = isNatural ? (p.Birth ?? string.Empty).Trim() : null,
                Register = isNatural ? (p.Register ?? string.Empty).Trim() : null,
                NationalId = isNatural ? (p.NationalId ?? string.Empty).Trim() : null,
                AddressType = isNatural
                    ? NormalizeIntervenerAddressType(p.AddressType)
                    : isLegal ? NormalizeOptionalText(p.AddressType) : null,
                Address = isNatural || isLegal ? NormalizeOptionalText(p.Address) : null,
                RepresentationType = representationType,
                DeceasedName = hasEstate ? (p.DeceasedName ?? string.Empty).Trim() : null,
                DeceasedFather = hasEstate ? (p.DeceasedFather ?? string.Empty).Trim() : null,
                DeceasedFamily = hasEstate ? (p.DeceasedFamily ?? string.Empty).Trim() : null,
                RepresentativeName = rep.Name,
                RepresentativeFather = rep.Father,
                RepresentativeFamily = rep.Family,
                RepresentativeCapacity = rep.Capacity,
                RepresentativeAddressType = rep.AddressType,
                RepresentativeAddress = rep.Address,
                EntityBranch = isPublic ? (p.EntityBranch ?? string.Empty).Trim() : null,
                Governorate = isLegal || isPublic ? (p.Governorate ?? string.Empty).Trim() : null,
                RegistrationNumber = isLegal ? (p.RegistrationNumber ?? string.Empty).Trim() : null,
                RepresentedBy = isLegal ? (p.RepresentedBy ?? string.Empty).Trim() : null,
                RegistryId = isPublic ? p.RegistryId : null,
            });
        }

        return result;
    }

    /// <summary>دور الطرف الأصلي: applicant/executed؛ الفارغ → طالب، والمجهول غير الفارغ يُرفض.</summary>
    private static string NormalizeIntervenerRole(string? role)
    {
        var value = (role ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(value))
            return IntervenerPartyRoleCatalog.Applicant;
        if (!IntervenerPartyRoleCatalog.ValidRoles.Contains(value))
            throw new ArgumentException("دور الطرف في ملف التدخل غير صالح");
        return value;
    }

    /// <summary>طبيعة الطرف الأصلي: natural/legal/public؛ الفارغ → طبيعي، والمجهول غير الفارغ يُرفض.</summary>
    private static string NormalizeIntervenerPartyNature(string? nature)
    {
        var value = (nature ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(value))
            return PartyNatureCatalog.Natural;
        if (!PartyNatureCatalog.ValidPartyNatures.Contains(value))
            throw new ArgumentException("طبيعة الطرف في ملف التدخل غير صالحة");
        return value;
    }

    /// <summary>نوع عنوان الطرف الأصلي: عنوان / موطن مختار / وكيل (الافتراضي «عنوان»).</summary>
    private static string NormalizeIntervenerAddressType(string? value)
        => DocumentText.NormalizeHeirAddressType(value);

    /// <summary>نص اختياري: الفارغ/الأبيض → null، وإلا يُشذَّب.</summary>
    private static string? NormalizeOptionalText(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    /// <summary>
    /// تطبيق تاريخ التسجيل الحر (نص) على كيان `DocumentRegistrationDate` — مشترك بين
    /// الإنشاء والتعديل (معالجَيهما) بالمنطق نفسه: الفارغ يُزيل الصف، وغيره يُنشئه
    /// أو يحدّثه ويحلّل `DateParsed` عبر `ActionDateParser`.
    /// </summary>
    internal static void ApplyRegistrationDate(
        Document doc, string? value, IRepository<DocumentRegistrationDate> registrationDates)
    {
        var date = value?.Trim();
        if (string.IsNullOrWhiteSpace(date))
        {
            if (doc.RegistrationDate is not null)
            {
                registrationDates.Remove(doc.RegistrationDate);
                doc.RegistrationDate = null;
            }
            return;
        }

        if (doc.RegistrationDate is null)
            doc.RegistrationDate = new DocumentRegistrationDate { Date = date };
        else
            doc.RegistrationDate.Date = date;

        doc.RegistrationDate.DateParsed = ActionDateParser.TryParse(date);
    }
}
