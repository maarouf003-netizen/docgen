using DocGenerator.Application.Common;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocGenerator.Application.Common.Security;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Services;

/// <summary>
/// توليد ملف xlsx حقيقي للملفات التنفيذية عبر DocumentFormat.OpenXml
/// (موجودة أصلًا في المشروع) دون أي اعتماد خارجي جديد.
/// الأعمدة تُبنى حسب أذونات الدور المُمرّرة من المتحكم.
///
/// مساران بعقدين منفصلين عمدًا (لا رايات متضاربة تُنسى):
/// ‎<see cref="BuildDocumentsWorkbook"/>‎ للمدير/المحامي (يُعمَّم على رايات الدور)،
/// و‎<see cref="BuildPortalWorkbook"/>‎ لبوابة المندوب (قائمة أعمدة ثابتة مضبوطة سلفًا).
/// </summary>
public interface IExcelExportService
{
    /// <summary>
    /// كل المصنفات تُبنى بتوليد `SAX` (`OpenXmlWriter`) في دفق ذاكرة واحد
    /// وتُعاد كـ`Stream` (موضعه البداية) — بلا شجرة `DOM` للخلايا.
    /// <para>
    /// تنبيه دقة: صفوف القيم تُجمع (`ToList`) قبل الكتابة، والصفوف المصدر
    /// تُحمَّل كاملة في الذاكرة؛ فالأثر <c>O(الصفوف)</c> لا <c>O(1)</c>، ويحرسه
    /// سقف `ExportOptions.MaxRows` (لا ذاكرة غير محدودة).
    /// </para>
    /// </summary>
    Stream BuildDocumentsWorkbook(
        IReadOnlyList<DocumentExportRow> documents,
        bool includeAdministrativeBranch,
        bool includeAssignedLawyer);

    /// <summary>
    /// مصنّف بوابة المندوب: أعمدة ثابتة لا رايات. «ملحق العقد» غير موجود فيه
    /// بحكم التصميم، وعمود «الإجراءات والملاحظات» يحمل **أحدث إجراء علني واحدًا**
    /// فقط (أول عنصر بعد تنقية `ScrubForPortal`: النوع `action` حصرًا، الأحدث
    /// `CreatedAt` ثم `Id` — الملاحظات الداخلية لا تصل إلى العمود أصلًا)،
    /// وعمود الفرع يحمل <b>فروع نطاق المندوب نفسه</b> (المصدر الآمن
    /// `MatchedEntries`) لا `DocumentResponse.BranchName` الداخلي المحجوب.
    /// </summary>
    Stream BuildPortalWorkbook(IReadOnlyList<PortalWorkbookRow> rows);

    Stream BuildChangeEventsWorkbook(IReadOnlyList<EntityChangeEventDto> events);

    /// <summary>
    /// مصنّف إحصاءات الدوائر (§12): الجدول الرباعي بعمود شعبة — بالنطاق نفسه
    /// المحسوب في نقطة `stats/export` (القسم/الشعبة/الفرع ككل).
    /// </summary>
    Stream BuildCircuitStatsWorkbook(IReadOnlyList<CircuitStatsDto> rows);
}

public sealed class ExcelExportService : IExcelExportService
{
    private static readonly string[] BaseColumns =
    {
        "الحالة", "طالب التنفيذ", "الفرع", "المنفذ عليه", "دائرة التنفيذ",
        "الشعبة", "رقم الملف", "لعام", "نوع السند", "ملحق العقد",
    };

    /// <summary>
    /// أعمدة بوابة المندوب — تعريف مغلق ومحكوم بالقائمة الحرفية أدناه
    /// (الاختبار `Export_PortalHeadersMatchDeclaredAllowlist` يقارن التسلسل كاملًا).
    /// العنوان «فرع الجهة» لا «الفرع» عمدًا: في تصدير المدير «الفرع» هو فرع الإدارة
    /// الداخلي، وفي هذا المصنّف هو فروع نطاق المندوب — فتسمية واحدة بمعنيين يقرأه
    /// المدقق تناقضًا.
    /// </summary>
    private static readonly string[] PortalColumns =
    {
        "الحالة", "طالب التنفيذ", "فرع الجهة", "المنفذ عليه", "دائرة التنفيذ",
        "رقم الملف", "لعام", "نوع السند", "الإجراءات والملاحظات",
    };

    public Stream BuildDocumentsWorkbook(
        IReadOnlyList<DocumentExportRow> documents,
        bool includeAdministrativeBranch,
        bool includeAssignedLawyer)
    {
        var headers = BuildHeaders(includeAdministrativeBranch, includeAssignedLawyer);
        return WriteWorkbook(
            "الملفات التنفيذية",
            headers,
            documents.Select(doc => BuildValues(
                doc,
                includeAdministrativeBranch, includeAssignedLawyer)).ToList());
    }

    public Stream BuildPortalWorkbook(IReadOnlyList<PortalWorkbookRow> rows)
        => WriteWorkbook(
            "الملفات التنفيذية",
            PortalColumns,
            rows.Select(r => BuildPortalValues(r)).ToList());

    /// <summary>صف جدول الدوائر: الدائرة والفرع والشعبة (القسم لدوائر القسم) والعدّادات.</summary>
    public Stream BuildCircuitStatsWorkbook(IReadOnlyList<CircuitStatsDto> rows)
        => WriteWorkbook(
            "إحصاءات الدوائر",
            new[] { "الدائرة", "الفرع", "الشعبة", "الملفات", "المحامون النشطون", "المعلقات" },
            rows.Select(r => new List<string>
            {
                r.CircuitName ?? string.Empty,
                // (ب): الصف الاصطناعي «بلا دائرة» لمدير يرى الكل (`CircuitId = 0` بلا
                // اسم فرع) يُوسم «كل الفروع» بدل الخلية الفارغة المضللة — لرئيس القسم
                // اسم فرعه موجود أصلًا فلا تغيير له، والصفوف العادية كما كانت.
                r.CircuitId == 0 && r.BranchName is null ? "كل الفروع" : (r.BranchName ?? string.Empty),
                r.SectionName ?? "القسم",
                r.FileCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                r.LawyerCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                r.PendingCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
            }).ToList());

    private static List<string> BuildPortalValues(PortalWorkbookRow row)
    {
        var doc = row.Document;
        return new List<string>
        {
            StatusText(doc),
            ApplicantText(doc),
            PortalBranchText(row.ScopedEntries),
            FullName(doc),
            doc.Court ?? string.Empty,
            FileNumberText(doc),
            doc.DisplayFileYear ?? doc.FileYear ?? string.Empty,
            ContractTypeCatalog.ToExportLabel(doc.ContractTypeSelector),
            // أحدث إجراء علني وحده: `ScrubForPortal` رشّح `ExecutionActions` إلى
            // النوع `action` مرتّبًا (الأحدث أولًا) قبل بناء الصف، فالأول هنا هو
            // الأحدث حتمًا، والملاحظات الداخلية لا تصل إلى هذا العمود أصلًا.
            HtmlInputSanitizer.ToPlainText(doc.ExecutionActions.FirstOrDefault()?.Text),
        };
    }

    /// <summary>
    /// عمود «فرع الجهة»: كل الفروع المطابقة من نطاق المندوب، كاملة بلا اقتطاع
    /// (خلافًا لبطاقة الواجهة التي تختصر أول فرعين وتلحق «+N» لحجر البصر — الاقتطاع
    /// في ملف إكسل يفقد بيانات بصمت ويجعل الخلية غير قابلة للفرز على كل قيمها).
    /// الترتيب ليس ترتيب الإدراج ولا ترتيب قاعدة البيانات: هو ترتيب
    /// `BuildMatchedEntries` أي ترتيب `PortalScopeResolution.Entries` — لغوي
    /// عربي (المحافظة ثم الفرع بمقارن ثقافة `ar` في `PortalRepository`)،
    /// وهو نفسه ترتيب قائمة الفرع في واجهة المندوب، فالخلية تطابق قائمته.
    /// </summary>
    private static string PortalBranchText(IReadOnlyList<PortalScopeEntryDto> entries)
        => entries.Count == 0
            ? string.Empty
            : string.Join(" · ", entries.Select(e => PublicEntityBranchCatalog.Label(e.Governorate, e.BranchName)));

    /// <summary>
    /// المحرك المشترك لكتابة المصنَّف (بنية الملف + AutoFilter + الصفوف) — مصدر
    /// واحد يبقي مسارات التصدير متطابقة بنيويًا بلا ازدواج، ويبقى حساب نطاق
    /// `AutoFilter` مشتقًا من عدد العناوين الفعلي فلا يبقى يدويًا يخطئ عند أي
    /// إضافة أو حذف عمود.
    /// <summary>
    /// توليد `SAX` (`OpenXmlWriter`) أمامي فقط: بلا شجرة `DOM` للخلايا، ويُعاد
    /// دفق ذاكرة واحد موضعه البداية (بلا نسخة `ToArray` إضافية). **ليس O(1)**:
    /// الصفوف المصدر وصفوف القيم محمّلة سلفًا، فالأثر O(الصفوف) ويحرسه سقف
    /// `ExportOptions.MaxRows`. المرجع محسوب مسبقًا (العدد معروف) فيُكتب بترتيبه
    /// المخططي الصحيح بعد `SheetData`. التسلسل الناتج مطابق لبنية `DOM` السابقة
    /// فيُفتح ويُقرأ بالأدوات نفسها.
    /// </summary>
    private static MemoryStream WriteWorkbook(
        string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook(new Sheets());
            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            using (var writer = OpenXmlWriter.Create(worksheetPart))
            {
                writer.WriteStartElement(new Worksheet());
                writer.WriteStartElement(new SheetData());
                WriteRow(writer, headers);
                foreach (var values in rows)
                    WriteRow(writer, values);
                writer.WriteEndElement(); // SheetData
                // نطاق AutoFilter يبدأ من صف العنوان إلى آخر صف بيانات ليكون صالحًا في إكسل
                // (AutoFilter بلا Reference منتج ملفًا غير مطابق للمخطط ويُطلب إصلاحه).
                writer.WriteElement(new AutoFilter
                {
                    Reference = $"A1:{ColumnLetter(headers.Count)}{1 + rows.Count}"
                });
                writer.WriteEndElement(); // Worksheet
            }
            var sheets = workbookPart.Workbook.GetFirstChild<Sheets>()!;
            sheets.AppendChild(new Sheet
            {
                Id = workbookPart.GetIdOfPart(worksheetPart),
                SheetId = 1,
                Name = sheetName,
            });
            workbookPart.Workbook.Save();
        }
        stream.Position = 0;
        return stream;
    }

    private static void WriteRow(OpenXmlWriter writer, IReadOnlyList<string> values)
    {
        writer.WriteStartElement(new Row());
        foreach (var value in values)
        {
            writer.WriteStartElement(new Cell { DataType = CellValues.InlineString });
            writer.WriteStartElement(new InlineString());
            writer.WriteElement(new Text(value ?? string.Empty));
            writer.WriteEndElement(); // InlineString
            writer.WriteEndElement(); // Cell
        }
        writer.WriteEndElement(); // Row
    }

    private static List<string> BuildHeaders(bool includeAdministrativeBranch, bool includeAssignedLawyer)
    {
        var headers = new List<string>();
        if (includeAdministrativeBranch)
            headers.Add("فرع الإدارة");
        headers.AddRange(BaseColumns);
        if (includeAssignedLawyer)
            headers.Add("المحامي المختص");
        headers.Add("الإجراءات والملاحظات");
        return headers;
    }

    private static List<string> BuildValues(
        IDocumentSheetFields doc,
        bool includeAdministrativeBranch,
        bool includeAssignedLawyer)
    {
        var values = new List<string>();
        if (includeAdministrativeBranch)
            values.Add(doc.AdministrativeBranchName ?? string.Empty);
        values.Add(StatusText(doc));
        values.Add(ApplicantText(doc));
        values.Add(doc.BranchName ?? string.Empty);
        values.Add(FullName(doc));
        values.Add(doc.Court ?? string.Empty);
        // عمود الشعبة (§12/قرار 29): اسم الشعبة المالكة، و"القسم" لدوائر القسم وبلا دائرة.
        values.Add(doc.SectionName ?? "القسم");
        values.Add(FileNumberText(doc));
        values.Add(doc.DisplayFileYear ?? doc.FileYear ?? string.Empty);
        values.Add(ContractTypeCatalog.ToExportLabel(doc.ContractTypeSelector));
        values.Add(AnnexText(doc));
        if (includeAssignedLawyer)
            values.Add(doc.Lawyer ?? string.Empty);
        values.Add(HtmlInputSanitizer.ToPlainText(doc.ExecutionActions.FirstOrDefault()?.Text));
        return values;
    }

    /// <summary>
    /// عمود «ملحق العقد»: ملحق واحد يعرض رقمه (سلوك التصدير القائم)، وتعدد الملاحق
    /// يُدمج في خلية واحدة «ملحق 1: نوع — رقم — تاريخ؛ ملحق 2: …» حفاظًا على عمود واحد.
    /// </summary>
    private static string AnnexText(IDocumentSheetFields doc)
    {
        var annexes = doc.Annexes
            .Where(a => !string.IsNullOrWhiteSpace(a.AnnexType)
                || !string.IsNullOrWhiteSpace(a.AnnexNumber)
                || !string.IsNullOrWhiteSpace(a.AnnexDate))
            .ToList();
        if (annexes.Count == 0)
            return doc.AnnexNumber ?? string.Empty;
        if (annexes.Count == 1)
            return annexes[0].AnnexNumber ?? string.Empty;
        return string.Join("؛ ", annexes.Select((a, i) =>
        {
            var parts = new[] { a.AnnexType, a.AnnexNumber, a.AnnexDate }
                .Where(v => !string.IsNullOrWhiteSpace(v));
            return $"ملحق {i + 1}: {string.Join(" — ", parts)}";
        }));
    }

    /// <summary>اسم طالب التنفيذ/العرض: في عائلة وضع «منفذ عليه» يُؤخذ من أول «طالب تنفيذ/عرض» (اسم ثلاثي)، وإلا الحقل المباشر.</summary>
    private static string ApplicantText(IDocumentSheetFields doc)
    {
        if (GeneralEntitySideCatalog.IsIntervener(doc.GeneralEntitySide))
            return doc.IntervenerEntityName ?? string.Empty;
        if (GeneralEntitySideCatalog.IsExecutedLike(doc.GeneralEntitySide))
        {
            var applicant = doc.ExecutionApplicants
                .Select(a => string.Join(' ', a.Name, a.Father, a.Family))
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            if (!string.IsNullOrWhiteSpace(applicant))
                return applicant;
        }
        return doc.Applicant ?? string.Empty;
    }

    private static string StatusText(IDocumentSheetFields doc)
        => DocumentStatusResolver.Resolve(doc);

    private static string FullName(IDocumentSheetFields doc)
    {
        if (GeneralEntitySideCatalog.IsIntervener(doc.GeneralEntitySide))
            return doc.IntervenerEntityName ?? string.Empty;
        // ملف عائلة وضع «منفذ عليه» (Executed + Deposit): الاسم المعروض هو أول طرف
        // (طالب التنفيذ/العرض أولًا، ثم الجهة/الشخص المنفذ عليه) — بلا مقترض.
        if (GeneralEntitySideCatalog.IsExecutedLike(doc.GeneralEntitySide))
        {
            var applicant = doc.ExecutionApplicants
                .Select(a => string.Join(' ', a.Name, a.Father, a.Family))
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            if (!string.IsNullOrWhiteSpace(applicant))
                return applicant;
            var entity = doc.ExecutedPublicEntities
                .Select(e => e.EntityName)
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            if (!string.IsNullOrWhiteSpace(entity))
                return entity;
            return doc.ExecutedNaturalPersons
                .Select(p => string.Join(' ', p.Name, p.Father, p.Family))
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
        }
        return string.Join(' ',
            new[] { doc.BorrowerName, doc.BorrowerFather, doc.BorrowerFamily }.Where(v => !string.IsNullOrWhiteSpace(v)));
    }

    private static string FileNumberText(IDocumentSheetFields doc)
    {
        if (doc.IsDraft) return string.Empty;
        var number = doc.DisplayFileNumber ?? doc.FileNumber ?? string.Empty;
        var type = doc.FileType ?? string.Empty;
        return type.Length > 0 ? $"{number} {type}".Trim() : number;
    }

    public Stream BuildChangeEventsWorkbook(IReadOnlyList<EntityChangeEventDto> events)
    {
        var headers = new[] { "التاريخ", "الفاعل", "النوع", "الجهة", "المحافظة", "المرسوم", "التفاصيل" };
        return WriteWorkbook(
            "سجل التغييرات",
            headers,
            events.Select(e => (IReadOnlyList<string>)new[]
            {
                e.CreatedAtUtc ?? string.Empty,
                e.ActorName ?? string.Empty,
                e.ActionKindLabel,
                e.CanonicalName ?? string.Empty,
                e.Governorate ?? string.Empty,
                string.Join(" ", new[] { e.DecreeKind, e.DecreeNumber, e.DecreeDate }
                    .Where(v => !string.IsNullOrWhiteSpace(v))),
                // السطر المبتور موسوم نصًا داخل خلية التفاصيل — المصنّف بلا عمود جديد (عقد الأعمدة السبعة محفوظ).
                e.SummaryDegraded ? $"ملخص منقوص — {e.SummaryAr}" : e.SummaryAr,
            }).ToList());
    }

    /// <summary>حرف العمود المقابل لفهرس عمود (1 = A، 2 = B، ...) مع دعم أعمدة AA+.</summary>
    private static string ColumnLetter(int index)
    {
        var letters = string.Empty;
        while (index > 0)
        {
            var rem = (index - 1) % 26;
            letters = (char)('A' + rem) + letters;
            index = (index - 1) / 26;
        }
        return letters;
    }
}
