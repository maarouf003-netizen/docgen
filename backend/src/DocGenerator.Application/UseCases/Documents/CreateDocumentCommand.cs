using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.Common.Pipeline;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.UseCases.Documents;

/// <summary>
/// إنشاء ملف جديد: الأمر يحمل سياق الفاعل ومفتاح عدم التكرار، والمعالج يملك
/// التحققات والترقيم وسجل الأرقام والأطراف والأصول والورثة والمعاملة والتدقيق
/// ومفتاح `RF-011` بلا تغيير سلوكي.
/// </summary>
public sealed record CreateDocumentCommand(
    DocumentUpsertRequest Request,
    int UserId,
    string? ActorName,
    int? BranchId,
    string? IdempotencyKey) : ICommand<DocumentResponse>;

public sealed class CreateDocumentCommandHandler : CommandHandlerBase<CreateDocumentCommand, DocumentResponse>
{
    private readonly IDocumentRepository _documents;
    private readonly IUserRepository _users;
    private readonly IRepository<DocumentRegistrationDate> _registrationDates;
    private readonly IRepository<PublicEntity> _publicEntities;
    private readonly IRepository<PublicEntityGroup> _publicEntityGroups;
    private readonly IUnitOfWork _uow;
    private readonly ITransactionRunner _tx;
    private readonly IAuditLogger _audit;
    private readonly IExecutionActionService _actionService;
    private readonly IDocumentStatusService _statusService;
    private readonly IDocumentWriteGuard _writeGuard;
    private readonly IDocumentNumberRegistry _numberRegistry;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _timeZone;
    private readonly IIdempotencyStore? _idempotency;
    private readonly IDocumentStatusHistoryWriter _statusHistory;

    public CreateDocumentCommandHandler(
        IDocumentRepository documents,
        IUserRepository users,
        IRepository<DocumentRegistrationDate> registrationDates,
        IRepository<PublicEntity> publicEntities,
        IRepository<PublicEntityGroup> publicEntityGroups,
        IUnitOfWork uow,
        ITransactionRunner tx,
        IAuditLogger audit,
        IExecutionActionService actionService,
        IDocumentStatusService statusService,
        IDocumentWriteGuard writeGuard,
        IDocumentNumberRegistry numberRegistry,
        TimeProvider clock,
        TimeZoneInfo timeZone,
        IDocumentStatusHistoryWriter statusHistory,
        IEnumerable<IPipelineBehavior<CreateDocumentCommand, DocumentResponse>> behaviors,
        IIdempotencyStore? idempotency = null)
        : base(behaviors)
    {
        _documents = documents;
        _users = users;
        _registrationDates = registrationDates;
        _publicEntities = publicEntities;
        _publicEntityGroups = publicEntityGroups;
        _uow = uow;
        _tx = tx;
        _audit = audit;
        _actionService = actionService;
        _statusService = statusService;
        _writeGuard = writeGuard;
        _numberRegistry = numberRegistry;
        _clock = clock;
        _timeZone = timeZone;
        _statusHistory = statusHistory;
        _idempotency = idempotency;
    }

    protected override async Task<DocumentResponse> HandleCoreAsync(CreateDocumentCommand command, CancellationToken ct)
    {
        var request = command.Request;
        var userId = command.UserId;
        var actorName = command.ActorName;
        var branchId = command.BranchId;
        var idempotencyKey = command.IdempotencyKey;

        DocumentValidator.NormalizeCollections(request);
        DocumentValidator.ValidateSide(request);
        DocumentValidator.ValidateContractType(request);
        DocumentValidator.ValidatePrecautionary(request, existing: null);
        DocumentValidator.ValidatePartiesPresent(request);
        DocumentValidator.ValidateExecutedRequest(request);
        DocumentValidator.ValidateIntervenerRequest(request);
        DocumentValidator.ValidateRestorationSourceFields(request, CurrentYear());
        DocumentValidator.ValidateGuarantorCount(request);
        DocumentValidator.ValidateRegistrationDate(request);
        DocumentValidator.ValidateFileYearNotFuture(request.FileYear, CurrentYear());
        DocumentValidator.ValidateRepresentativeHeirExclusivity(request);
        DocumentValidator.ValidateAnnexes(request);

        // صفة «الجهة العامة متدخلة»: حلّ الربط المرجعي من السجل (وجود/نشاط + اعتماد الاسم).
        if (GeneralEntitySideCatalog.IsIntervener(request.GeneralEntitySide))
        {
            var (entities, parties) = await DocumentIntervenerRules.ResolveRegistryAsync(
                request.IntervenerPublicEntities, request.IntervenerParties,
                keepExistingIds: null, _publicEntities, _publicEntityGroups, ct);
            request.IntervenerPublicEntities = entities;
            request.IntervenerParties = parties;
        }

        // المحامي المختص هو الذي سجّل الدخول وأنشأ الملف: يُسنَد الملف إليه تلقائياً
        // باسمه الكامل (وليس من الطلب)، ويبقى محصّناً من أي كتابة عبر نموذج التعديل.
        var actor = await _users.GetByIdAsync(userId, ct);
        if (actor is null)
            throw new ArgumentException("المستخدم الذي ينشئ الملف غير موجود");

        var doc = new Document
        {
            BranchId = branchId,
            CreatedById = userId,
            Lawyer = string.IsNullOrWhiteSpace(actor.FullName) ? actor.Username : actor.FullName,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        DocumentUpsertMapper.ApplyRequest(doc, request);
        // سجل الدوائر: اشتقاق الدائرة (إلزامية) قبل المشتقات — يتجاهل نص العميل.
        var createCircuit = await _writeGuard.ResolveCircuitForWriteAsync(request, branchId, isExternalTarget: false, ct);
        DocumentText.ApplyCircuitDerivation(doc, createCircuit, request);
        DocumentText.FillDerivedFields(doc);
        DocumentUpsertMapper.ApplyRegistrationDate(doc, request.FileRegistrationDate, _registrationDates);

        // RF-011: حجز المفتاح بعد كل التحققات (المدخل الباطل 400 بلا حجز) وقبل أي
        // كتابة — التكرار بنفس البصمة يُعيد المخزن (`IdempotentReplayException`)،
        // والقيد المعالَج يُرفَض `409`، والبصمة المختلفة نية جديدة تُنفَّذ طازجة.
        var ticket = await IdempotencyGuard.BeginAsync(_idempotency, "documents.create",
            userId, idempotencyKey, IdempotencyGuard.Fingerprint(request), ct);

        DocumentResponse result;
        try
        {
            result = await CreateCoreAsync(doc, request, userId, actor, actorName, ct);
        }
        catch
        {
            await IdempotencyGuard.ReleaseAsync(_idempotency, ticket);
            throw;
        }

        await IdempotencyGuard.CompleteAsync(_idempotency, ticket, IdempotencyGuard.Snapshot(result));
        return result;
    }

    /// <summary>نواة الإنشاء (فحص الترقيم + المعاملة) — تُستدعى بعد حجز مفتاح عدم التكرار.</summary>
    private async Task<DocumentResponse> CreateCoreAsync(
        Document doc, DocumentUpsertRequest request, int userId, User actor, string? actorName, CancellationToken ct)
    {
        // RF-009 بتوقيع الدائرة (البند 28/34): مطابقة FK مباشرة بدل النص.
        await _writeGuard.EnsureNumberUniqueByCircuitAsync(null, doc.ExecutionCircuitId, doc.CourtNorm,
            doc.FileNumber, doc.FileType, doc.FileYear, ct);

        return await _writeGuard.WithNumberGuardAsync(() => _tx.RunAsync(async token =>
        {
            await _documents.AddAsync(doc, token);
            await _uow.SaveChangesAsync(token);
            // الكاتب الوحيد: مزامنة صف القيد بعد حصول المستند على معرّفه (داخل المعاملة).
            await _numberRegistry.SyncRegistrationAsync(doc, userId, actorName, request.WarningToken, token, isNewDocument: true);
            // أول سجل تعاقب: منشئ الملف (Lawyer هو اسم المنشئ عند الإنشاء).
            await _documents.AddAssignmentAsync(doc.Id, AssignmentKindCatalog.Create,
                doc.Lawyer ?? actor.Username, null, DateTime.UtcNow, token);
            await _audit.LogAsync(actorName, "create", doc.Id, doc.DocumentType,
                DocumentText.AuditWithActor($"أنشأ المستند (رقم {doc.Id})", doc), token);
            // ملف أُنشئ مشطوبًا من البداية: يُسجَّل وقعة شطب تلقائيًا ليتسق سجل الوقوعات
            // مع البيانات المُرحَّلة (بعد حفظ المستند فيُعرف رقمه داخل المعاملة نفسها).
            if (doc.ExecutedStatus == ExecutedStatusCatalog.StruckOff)
                await _statusService.AddStruckOffOccurrenceAsync(doc, userId, token);
            // الخط الزمني الابتدائي (ملحق أ): مسودة/دخول + الانتقالات القانونية المدفوعة بالحقول.
            await _statusHistory.RecordInitialTimelineAsync(doc, token);
            await _uow.SaveChangesAsync(token);
            await _actionService.SeedInitialActionsAsync(doc, request.InitialActions, userId, actorName, token);
            return DocumentResponse.FromEntity(doc, CurrentYear());
        }, ct), doc.FileNumber);
    }

    private int CurrentYear() => ServerClock.CurrentYear(_clock, _timeZone);
}
