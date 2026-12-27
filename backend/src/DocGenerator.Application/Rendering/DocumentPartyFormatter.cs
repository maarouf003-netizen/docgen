using DocGenerator.Application.Common;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Rendering;

/// <summary>
/// قواعد صياغة الأطراف في المستندات المولدة (نصوص خالصة بلا EF/IO):
/// الجهة الطالبة من صفوف السجل + صيغة المناداة، والمنفذ عليهم (مقترض/كفلاء/ورثة)
/// مع الممثلين الشرعيين والعناوين.
/// </summary>
public static class DocumentPartyFormatter
{
    public const string StateDelegationPhrase = "تمثله إدارة قضايا الدولة";

    /// <summary>
    /// الجهة/الجهات الطالبة: كل جهة في سطر: «الاسم + صيغة المناداة من السجل + تمثله إدارة قضايا الدولة».
    /// تُستخدم الصفوف المهيكلة فقط (بلا الفرع/المحافظة). وإن كانت فارغة تمامًا يُستخدم النص القديم
    /// <paramref name="legacyApplicant"/> كحالة توافق خلفية.
    /// </summary>
    public static string FormatApplicantParties(
        IEnumerable<ApplicantPublicEntity>? entities,
        string? legacyApplicant = null)
    {
        var lines = new List<string>();
        foreach (var entity in (entities ?? Enumerable.Empty<ApplicantPublicEntity>()).OrderBy(e => e.Id))
        {
            var name = (entity.Name ?? string.Empty).Trim();
            if (name.Length == 0)
                continue;
            var citation = CitationFormulaCatalog.DisplayLabel(entity.Registry?.CitationFormula);
            lines.Add($"{name} {citation}، {StateDelegationPhrase}");
        }

        if (lines.Count > 0)
            return string.Join('\n', lines);

        var legacy = (legacyApplicant ?? string.Empty).Trim();
        if (legacy.Length == 0)
            return string.Empty;
        if (legacy.EndsWith(StateDelegationPhrase, StringComparison.Ordinal))
            return legacy;
        return $"{legacy} {CitationFormulaCatalog.AddToJobLabel}، {StateDelegationPhrase}";
    }

    /// <summary>
    /// سطور الجهة المنفذ عليها: المقترض أولًا، ثم الكفلاء بترتيب أرقامهم، والورثة في موضع مورثهم
    /// (الصيغة الفردية: كل وارث سطر مستقل يحل محل مورثه المتوفى).
    /// </summary>
    public static IReadOnlyList<PartyLine> BuildDebtorLines(
        Document doc,
        IEnumerable<Guarantor>? guarantors,
        IEnumerable<Heir>? heirs)
    {
        var lines = new List<PartyLine>();
        // في السند الاحتياطي تُستبعد كل عبارات العنوان/الموطن المختار/الوكيل القانوني
        // (للمنفذ عليه ولممثله الشرعي)، وتبقى الأسماء الثلاثية وعبارات التمثيل/صفة الإرث.
        var omitAddresses = ContractTypeCatalog.IsPrecautionary(doc.ContractTypeSelector);
        var guarantorList = (guarantors ?? Enumerable.Empty<Guarantor>())
            .OrderBy(g => g.GuarantorNumber)
            .ToList();
        var heirList = (heirs ?? Enumerable.Empty<Heir>())
            .OrderBy(h => h.Id)
            .ToList();

        var borrowerFull = FullName(doc.BorrowerName, doc.BorrowerFather, doc.BorrowerFamily);
        if (borrowerFull.Length > 0)
        {
            var borrowerHeirs = ValidHeirs(heirList.Where(h => h.GuarantorNumber is null));
            if (borrowerHeirs.Count > 0)
            {
                foreach (var heir in borrowerHeirs)
                    lines.Add(BuildHeirLine(heir, borrowerFull, omitAddresses));
            }
            else
            {
                lines.Add(BuildDebtorLine(
                    borrowerFull,
                    doc.BorrowerNature,
                    doc.BorrowerRepresentedBy,
                    doc.BorrowerRepresentativeName,
                    doc.BorrowerRepresentativeFather,
                    doc.BorrowerRepresentativeFamily,
                    doc.BorrowerRepresentativeCapacity,
                    doc.BorrowerRepresentativeAddressType,
                    doc.BorrowerRepresentativeAddress,
                    doc.BorrowerAddressType,
                    doc.BorrowerAddress,
                    omitAddresses));
            }
        }

        foreach (var guarantor in guarantorList)
        {
            var guarantorFull = FullName(guarantor.GuarantorName, guarantor.GuarantorFather, guarantor.GuarantorFamily);
            if (guarantorFull.Length == 0)
                continue;

            var guarantorHeirs = ValidHeirs(heirList.Where(h => h.GuarantorNumber == guarantor.GuarantorNumber));
            if (guarantorHeirs.Count > 0)
            {
                foreach (var heir in guarantorHeirs)
                    lines.Add(BuildHeirLine(heir, guarantorFull, omitAddresses));
                continue;
            }

            lines.Add(BuildDebtorLine(
                guarantorFull,
                guarantor.GuarantorNature,
                guarantor.GuarantorRepresentedBy,
                guarantor.RepresentativeName,
                guarantor.RepresentativeFather,
                guarantor.RepresentativeFamily,
                guarantor.RepresentativeCapacity,
                guarantor.RepresentativeAddressType,
                guarantor.RepresentativeAddress,
                guarantor.AddressType,
                guarantor.GuarantorAddress,
                omitAddresses));
        }

        return lines;
    }

    private static List<Heir> ValidHeirs(IEnumerable<Heir> heirs) =>
        heirs.Where(h => FullName(h.HeirName, h.HeirFather, h.HeirFamily).Length > 0).ToList();

    private static PartyLine BuildDebtorLine(
        string fullName,
        string? nature,
        string? representedBy,
        string? repName,
        string? repFather,
        string? repFamily,
        string? repCapacity,
        string? repAddressType,
        string? repAddress,
        string? addressType,
        string? address,
        bool omitAddresses)
    {
        if (PartyNatureCatalog.IsLegal(nature))
        {
            var clauses = new List<string>();
            var represented = (representedBy ?? string.Empty).Trim();
            if (represented.Length > 0)
                clauses.Add($"يمثله {represented}");
            if (!omitAddresses)
            {
                var entityAddress = PartyAddressPhrase(addressType, address);
                if (entityAddress.Length > 0)
                    clauses.Add(entityAddress);
            }
            return new PartyLine(fullName, string.Join("، ", clauses));
        }

        var representative = RepresentativePhrase(
            repName,
            repFather,
            repFamily,
            repCapacity,
            omitAddresses ? null : repAddressType,
            omitAddresses ? null : repAddress);
        var details = representative.Length > 0
            ? representative
            : omitAddresses ? string.Empty : PartyAddressPhrase(addressType, address);
        return new PartyLine(fullName, details);
    }

    /// <summary>
    /// الأسماء الثلاثية للمنفذ عليهم فقط (بلا عناوين/عبارات تفصيلية): المقترض ثم الكفلاء
    /// بترتيب أرقامهم والورثة في موضع مورثهم، مفصولة بـ «، » (قالب قرار حجز المنظومة 004).
    /// </summary>
    public static string FormatDebtorNames(
        Document doc,
        IEnumerable<Guarantor>? guarantors,
        IEnumerable<Heir>? heirs) =>
        string.Join(
            "، ",
            BuildDebtorLines(doc, guarantors, heirs)
                .Select(line => (line.Name ?? string.Empty).Trim())
                .Where(name => name.Length > 0));

    /// <summary>
    /// عبارة صفة الوريث من الحقل المخزَّن، بحالتين فقط:
    /// «إضافة لتركة مورثه {المورث}» أو «أصالة عن نفسه وإضافة لتركة مورثه {المورث}».
    /// أي قيمة أخرى/قديمة (بما فيها «أصالة» وحدها) تُطبَّع إلى الحالة الأولى.
    /// </summary>
    public static string FormatHeirCapacityPhrase(string? heirCapacity, string deceasedFull)
        => RepresentationTypeCatalog.NormalizeHeirCapacity(heirCapacity) == RepresentationTypeCatalog.OriginalAndEstate
            ? $"أصالة عن نفسه وإضافة لتركة مورثه {deceasedFull}"
            : $"إضافة لتركة مورثه {deceasedFull}";

    private static PartyLine BuildHeirLine(Heir heir, string deceasedFull, bool omitAddresses)
    {
        var name = FullName(heir.HeirName, heir.HeirFather, heir.HeirFamily);
        var estatePhrase = FormatHeirCapacityPhrase(heir.HeirCapacity, deceasedFull);

        var tail = RepresentativePhrase(
            heir.RepresentativeName,
            heir.RepresentativeFather,
            heir.RepresentativeFamily,
            heir.RepresentativeCapacity,
            omitAddresses ? null : heir.RepresentativeAddressType,
            omitAddresses ? null : heir.RepresentativeAddress);
        if (tail.Length == 0 && !omitAddresses)
            tail = PartyAddressPhrase(heir.AddressType, heir.HeirAddress);

        var details = tail.Length == 0 ? estatePhrase : $"{estatePhrase}، {tail}";
        return new PartyLine(name, details);
    }

    /// <summary>عبارة الممثل الشرعي (ولي/وصي/قيم) مع عنوانه عند وجوده؛ فارغة عند غياب الممثل.</summary>
    private static string RepresentativePhrase(
        string? name,
        string? father,
        string? family,
        string? capacity,
        string? addressType,
        string? address)
    {
        if (DocumentText.IsEmptyRepresentative(name, father, family))
            return string.Empty;

        var full = FullName(name, father, family);
        if (full.Length == 0)
            return string.Empty;

        var phrase = (capacity ?? string.Empty).Trim() switch
        {
            "ولي" => $"يمثله وليه الشرعي {full}",
            "وصي" => $"يمثله وصيه الشرعي {full}",
            "قيم" => $"يمثله القيم عليه {full}",
            _ => $"يمثله {full}",
        };

        var addressPhrase = RepresentativeAddressPhrase(addressType, address);
        return addressPhrase.Length == 0 ? phrase : $"{phrase}، {addressPhrase}";
    }

    private static string PartyAddressPhrase(string? addressType, string? address)
    {
        var value = (address ?? string.Empty).Trim();
        if (value.Length == 0)
            return string.Empty;
        return (addressType ?? string.Empty).Trim() switch
        {
            "موطن مختار" => $"متخذا موطنا مختاراً {value}",
            "يمثله" or "وكيل" => $"وكيله القانوني {value}",
            _ => $"عنوانه {value}",
        };
    }

    private static string RepresentativeAddressPhrase(string? addressType, string? address)
    {
        var value = (address ?? string.Empty).Trim();
        if (value.Length == 0)
            return string.Empty;
        return (addressType ?? string.Empty).Trim() switch
        {
            "موطن مختار" => $"موطنه المختار {value}",
            "وكيل قانوني" => $"وكيله القانوني {value}",
            _ => $"عنوانه {value}",
        };
    }

    private static string FullName(params string?[] parts) =>
        string.Join(' ', parts
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Trim()));
}
