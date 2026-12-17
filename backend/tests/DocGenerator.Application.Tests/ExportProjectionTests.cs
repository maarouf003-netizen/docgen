using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Application.UseCases.Documents;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Extensions.Options;

using DocGenerator.Application.Tests.TestHelpers;

namespace DocGenerator.Application.Tests;

/// <summary>
/// الإسقاط العمودي للتصدير: القوائم الصغيرة (طالبو التنفيذ/المنفذ عليهم/الإجراءات/
/// أرقام الأساس) والرقم الفعّال والحالة تُسقط بقيم مطابقة لمسار الكيان الكامل —
/// حماية عقد الورقة بعد إسقاط `Include` الشجرة.
/// </summary>
public class ExportProjectionTests : PostgresDbTest
{
    private readonly FakeAuditLogger _audit = new();
    private int _userId;


    private (DocumentReadHandlers Reads, ExecutionActionHandlers Actions, DocumentSearchHandlers Search, IDocumentStatusService Status, DocumentStatusHandlers StatusCommands, ICommandHandler<UpdateDocumentCommand, DocumentResponse?> UpdateDocument, ICommandHandler<DeleteDocumentCommand, bool> DeleteDocument, ICommandHandler<TransferDocumentCommand, DocumentResponse> TransferDocument, ICommandHandler<TransferAllDocumentsCommand, int> TransferAllDocuments, ICommandHandler<SaveDocumentBaseNumbersCommand, bool> SaveBaseNumbers, ICommandHandler<CreateDocumentCommand, DocumentResponse> CreateDocument) Build()
    {
        _db.Branches.Add(new Branch { Name = "دمشق", Code = "DAM" });
        _db.Users.Add(new User
        {
            Username = "lawyer_proj",
            FullName = "محامي الإسقاط",
            Role = UserRole.Lawyer,
            BranchId = 1,
            PasswordHash = new PasswordHasher().Hash("123456"),
        });
        _db.SaveChanges();
        _userId = _db.Users.First(u => u.Username == "lawyer_proj").Id;

        return DocumentServiceFactory.Create(_db, _audit, exportOptions: new ExportOptions { MaxRows = 10 });
    }

    [PostgresFact]
    public async Task ExportAsync_ProjectsRelatedListsAndEffectiveIdentity()
    {
        var bundle = Build();
        var svc = bundle.Reads.GetDocument;
        var create = bundle.CreateDocument;
        var created = await create.CreateAsync(new DocumentUpsertRequest
        {
            BorrowerName = "مقترض الإسقاط",
            Applicant = "المصرف",
            Court = "دمشق",
            Guarantors = new List<GuarantorDto>(),
            Assets = new List<AssetDto>(),
            BorrowerHeirs = new List<HeirDto>(),
            ExecutionApplicants = new List<ExecutionApplicantDto>(),
            ExecutedPublicEntities = new List<ExecutedPublicEntityDto>(),
            ExecutedNaturalPersons = new List<ExecutedNaturalPersonDto>(),
        }, _userId, "tester", branchId: 1);

        _db.ExecutionApplicants.Add(new ExecutionApplicant { DocumentId = created.Id, Name = "طالب", Father = "أب", Family = "عائلة" });
        _db.ExecutedPublicEntities.Add(new ExecutedPublicEntity { DocumentId = created.Id, EntityName = "الجهة المنفذ عليها" });
        _db.ExecutedNaturalPersons.Add(new ExecutedNaturalPerson { DocumentId = created.Id, Name = "طبيعي", Father = "أ", Family = "ع" });
        _db.ExecutionActions.Add(new ExecutionAction { DocumentId = created.Id, Text = "إجراء أول", CreatedById = _userId, CreatedAt = new DateTime(2024, 5, 1, 8, 0, 0, DateTimeKind.Utc) });
        _db.ExecutionActions.Add(new ExecutionAction { DocumentId = created.Id, Text = "إجراء ثانٍ", CreatedById = _userId, CreatedAt = new DateTime(2024, 5, 2, 8, 0, 0, DateTimeKind.Utc) });
        _db.BaseNumbers.Add(new DocumentBaseNumber { DocumentId = created.Id, Year = 2024, BaseNumber = "777", CreatedById = _userId, CreatedAt = new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc) });
        await _db.SaveChangesAsync();

        var rows = await bundle.Search.ExportAsync(null, null, null, null, null, null, null, null, null);
        var row = Assert.Single(rows);

        Assert.Equal("مقترض الإسقاط", row.BorrowerName);
        Assert.Equal("المصرف", row.Applicant);
        var applicant = Assert.Single(row.ExecutionApplicants);
        Assert.Equal("طالب", applicant.Name);
        Assert.Equal("أب", applicant.Father);
        Assert.Equal("عائلة", applicant.Family);
        Assert.Equal(new[] { "الجهة المنفذ عليها" }, row.ExecutedPublicEntities.Select(e => e.EntityName).ToList());
        Assert.Equal("طبيعي", Assert.Single(row.ExecutedNaturalPersons).Name);
        // الأحدث حصريًا (Take(1)) — مطابق لعرض التفاصيل، لا الأقدم.
        Assert.Equal("إجراء ثانٍ", Assert.Single(row.ExecutionActions).Text);
        // الرقم الفعّال من البذور (2024 ≤ السنة الحالية).
        Assert.Equal("777", row.DisplayFileNumber);
        Assert.Equal("2024", row.DisplayFileYear);
        // الحالة على الصف تطابق الكيان الكامل عبر المحلّل نفسه.
        var full = await svc.GetAsync(created.Id);
        Assert.NotNull(full);
        Assert.Equal(full!.DisplayStatus, DocumentStatusResolver.Resolve(row));
    }

    [PostgresFact]
    public async Task ExportAsync_JoinedNamesFollowProjectedOrder()
    {
        // عائلة «منفذ عليه»: الاسم المعروض أول طالب تنفيذ غير فارغ — الأول الفارغ
        // يُتخطى والثاني المسمّى يفوز، فيثبت حفظ الترتيب عبر الإسقاط إلى الورقة.
        var bundle = Build();
        var svc = bundle.Reads.GetDocument;
        var create = bundle.CreateDocument;
        var created = await create.CreateAsync(new DocumentUpsertRequest
        {
            BorrowerName = "مقترض الترتيب",
            Guarantors = new List<GuarantorDto>(),
            Assets = new List<AssetDto>(),
            BorrowerHeirs = new List<HeirDto>(),
            ExecutionApplicants = new List<ExecutionApplicantDto>(),
            ExecutedPublicEntities = new List<ExecutedPublicEntityDto>(),
            ExecutedNaturalPersons = new List<ExecutedNaturalPersonDto>(),
        }, _userId, "tester", branchId: 1);

        var doc = await _db.Documents.FindAsync(created.Id);
        Assert.NotNull(doc);
        doc!.GeneralEntitySide = "executed";
        _db.ExecutionApplicants.Add(new ExecutionApplicant { DocumentId = created.Id, Name = null, Father = null, Family = null });
        _db.ExecutionApplicants.Add(new ExecutionApplicant { DocumentId = created.Id, Name = "ثانٍ", Father = "أب", Family = "عائلة" });
        await _db.SaveChangesAsync();

        var rows = await bundle.Search.ExportAsync(null, null, null, null, null, null, null, null, null);
        var row = Assert.Single(rows, r => r.BorrowerName == "مقترض الترتيب");

        using var stream = new ExcelExportService().BuildDocumentsWorkbook(new[] { row }, false, false);
        var cells = WorkbookFirstDataRow(stream);
        // بلا رايات: 0 الحالة، 1 طالب التنفيذ، 2 الفرع، 3 المنفذ عليه، ...
        Assert.Equal("ثانٍ أب عائلة", cells[1]);
        Assert.Equal("ثانٍ أب عائلة", cells[3]);
    }

    [PostgresFact]
    public void BuildDocumentsWorkbook_EscapesSpecialChars()
    {
        // محارف XML الخاصة (`&`, `<`, `>`) في الخلايا يجب أن تُهرَّب في التسلسل
        // وتعود سليمة عند القراءة — حماية مسار كاتب SAX أمام نصوص حرة.
        var row = new DocumentExportRow
        {
            BorrowerName = "بحث & تطوير <هام>",
            Applicant = "مصرف > فرع",
            Court = "دمشق",
        };
        using var stream = new ExcelExportService().BuildDocumentsWorkbook(new[] { row }, false, false);
        var cells = WorkbookFirstDataRow(stream);
        // بلا رايات: 1 طالب التنفيذ، 3 المنفذ عليه.
        Assert.Equal("مصرف > فرع", cells[1]);
        Assert.Equal("بحث & تطوير <هام>", cells[3]);
    }

    private static List<string> WorkbookFirstDataRow(Stream workbook)
    {
        using var doc = SpreadsheetDocument.Open(workbook, false);
        var sheetData = doc!.WorkbookPart!.WorksheetParts.First()!.Worksheet!.GetFirstChild<SheetData>()!;
        return sheetData.Elements<Row>().Skip(1).First()
            .Elements<Cell>().Select(c => c.InlineString?.Text?.Text ?? string.Empty).ToList();
    }
}
