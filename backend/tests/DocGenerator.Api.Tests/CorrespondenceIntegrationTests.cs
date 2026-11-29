using DocGenerator.TestSupport.Builders;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocGenerator.Api.Tests.TestHelpers;
using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DocGenerator.Api.Tests;

/// <summary>
/// تكامل المراسلات عبر التطبيق الحقيقي: تسطير برقم تلقائي، عزل المندوب عن المسار
/// الرئيسي (الحارس)، كتابته عبر البوابة، الرد/اللاحق للأطراف فقط، وتوثيق المشاهدة
/// صراحةً أو تلقائيًا بالرد مع انطفاء عدّاد غير المؤكَّد المشاهدة (بأي أهمية) —
/// ويثبت تركيب حقن الخدمة الجديدة في حاوية الإنتاج.
/// </summary>
[Collection(PostgresApiTestCollection.Name)]
public sealed class CorrespondenceIntegrationTests : IAsyncLifetime
{
    private readonly PostgresApiFactory _factory;

    public CorrespondenceIntegrationTests(PostgresApiFactory factory) => _factory = factory;

    private PostgresApiFactory Factory => _factory;

    public Task DisposeAsync() => Task.CompletedTask;

    private int _lawyerId;
    private int _lawyer2Id;
    private int _headId;
    private int _delegateId;
    private int _documentId;

    public async Task InitializeAsync()
    {
        await Factory.ResetAsync();
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        // الفرع مزروع مسبقًا من DbSeeder (DAM/دمشق) — يُعاد استعماله لا إنشاؤه.
        var branch = await db.Branches.FirstAsync(b => b.Code == "DAM");
        var creator = new User
        {
            Username = "creator",
            FullName = "منشئ",
            Role = UserRole.Admin,
            PasswordHash = hasher.Hash("123456"),
        };
        db.Users.Add(creator);
        await db.SaveChangesAsync();

        var group = new PublicEntityGroup
        {
            CanonicalName = "وزارة التعليم",
            EntityType = PublicEntityTypeCatalog.Ministry,
        };
        group.Entries.Add(PublicEntityBuilder.Create()
            .ForGroup(group)
            .WithGovernorate("دمشق")
            .WithBranchName("الفرع الرئيسي")
            .WithStatus(EntityStatusCatalog.Final)
            .WithCreatedBy(creator.Id)
            .Build());
        db.PublicEntityGroups.Add(group);
        await db.SaveChangesAsync();
        var entryId = group.Entries.First().Id;

        User mk(string username, string fullName, UserRole role, int? branchId) => new()
        {
            Username = ArabicNameNormalizer.Normalize(username),
            FullName = fullName,
            Role = role,
            BranchId = branchId,
            PasswordHash = hasher.Hash("123456"),
        };
        var lawyer = mk("corrlawyer", "المحامي", UserRole.Lawyer, branch.Id);
        var lawyer2 = mk("corrlawyer2", "المحامي الثاني", UserRole.Lawyer, branch.Id);
        var del = mk("corrdelegate", "المندوب", UserRole.EntityManager, null);
        db.Users.AddRange(lawyer, lawyer2, del);
        await db.SaveChangesAsync();
        // رئيس الفرع هو المزروع `head1` (وحدانية رئيس القسم المفعّل لكل فرع —
        // قرار §2.26: لا رئيس ثانٍ في الفرع نفسه).
        var head = await db.Users.SingleAsync(u => u.Username == "head1");

        del.PortalEntryId = entryId;
        await db.SaveChangesAsync();

        // القيد CK_Documents_FileNumberRequiresCircuit: وثيقة البذر تحمل رقمًا،
        // فتحتاج دائرة فعلية (كانت تُنشأ بلا دائرة على SQLite المتسامح).
        var circuit = new ExecutionCircuit
        {
            BranchId = branch.Id,
            Name = "دائرة تنفيذ دمشق",
            NameNorm = ArabicNameNormalizer.Normalize("دائرة تنفيذ دمشق"),
            IsActive = true,
            CreatedById = head.Id,
        };
        db.ExecutionCircuits.Add(circuit);
        await db.SaveChangesAsync();

        var document = new Document
        {
            BranchId = branch.Id,
            CreatedById = lawyer.Id,
            ExecutionCircuitId = circuit.Id,
            IsDraft = false,
            BorrowerName = "سعيد",
            BorrowerFather = "خالد",
            BorrowerFamily = "الزعيم",
            FileNumber = "12/2026",
            FileType = "تنفيذي",
            FileYear = "2026",
            Court = "دائرة تنفيذ دمشق",
            AmountNumeric = 0,
            ExecStatus = string.Empty,
        };
        document.ApplicantPublicEntities.Add(new ApplicantPublicEntity
        {
            Name = "وزارة التعليم",
            RegistryId = entryId,
        });
        db.Documents.Add(document);
        await db.SaveChangesAsync();

        _lawyerId = lawyer.Id;
        _lawyer2Id = lawyer2.Id;
        _headId = head.Id;
        _delegateId = del.Id;
        _documentId = document.Id;
    }

    private HttpClient Lawyer() => Factory.AuthorizedClient("corrlawyer");
    private HttpClient Head() => Factory.AuthorizedClient("head1");
    private HttpClient Delegate() => Factory.AuthorizedClient("corrdelegate");

    private static StringContent Json(object body) => new(
        JsonSerializer.Serialize(body),
        System.Text.Encoding.UTF8,
        "application/json");

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text).RootElement;
    }

    /// <summary>
    /// بيان العقد المشترك (`frontend/src/test/contracts/correspondence-contracts.json`):
    /// مصدر الحقيقة الوحيد لأسماء حقول السلك. يُقرأ من الشجرة لا من مجلد البناء،
    /// فيعمل تحت `dotnet test` من أي دليل عمل.
    /// </summary>
    private static JsonElement ReadSharedContract(string section)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(
                dir.FullName, "frontend", "src", "test", "contracts",
                "correspondence-contracts.json");
            if (File.Exists(candidate))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(candidate));
                return doc.RootElement.GetProperty(section).Clone();
            }
            dir = dir.Parent;
        }
        throw new FileNotFoundException("بيان العقد المشترك غير موجود في الشجرة");
    }

    private static List<string> SortedKeys(JsonElement obj)
        => obj.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToList();

    [PostgresFact]
    public async Task WireContract_DetailKeysMatchSharedManifest()
    {
        // أي حقل جديد/محذوف/مُعاد تسميته في `CorrespondenceDto` يُفشل هنا حتى
        // تُحدَّث الواجهة والبيان معًا — لا تباين C#↔TS بصمت.
        var create = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "normal",
            bodyHtml = "<p>عقد السلك</p>",
        }));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var body = await ReadJsonAsync(create);
        var expected = ReadSharedContract("detail")
            .EnumerateArray().Select(e => e.GetString()!).OrderBy(n => n).ToList();
        Assert.Equal(expected, SortedKeys(body));
    }

    [PostgresFact]
    public async Task WireContract_ListItemKeysMatchSharedManifest()
    {
        var create = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "normal",
            bodyHtml = "<p>عقد سلك القائمة</p>",
        }));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var list = await ReadJsonAsync(
            await Lawyer().GetAsync("/api/correspondence?page=1&perPage=20"));
        var row = list.GetProperty("items").EnumerateArray()
            .First(e => e.GetProperty("id").GetInt32() == id);
        var expected = ReadSharedContract("list")
            .EnumerateArray().Select(e => e.GetString()!).OrderBy(n => n).ToList();
        Assert.Equal(expected, SortedKeys(row));
    }

    [PostgresFact]
    public async Task Lawyer_CreatesUrgentGeneralCorrespondence_ReturnsCreatedWithNumber()
    {
        var response = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "urgent",
            bodyHtml = "<p>زودونا بالبيانات عاجلًا</p>",
        }));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadJsonAsync(response);
        var number = body.GetProperty("correspondenceNumber").GetString() ?? string.Empty;
        Assert.StartsWith("DAM-", number);
        Assert.Equal("urgent", body.GetProperty("importance").GetString());
        Assert.Equal("دمشق", body.GetProperty("governorate").GetString());
        Assert.Equal(_delegateId, body.GetProperty("targetUserId").GetInt32());
        Assert.False(body.GetProperty("canMarkSeen").GetBoolean());
        Assert.False(body.GetProperty("canReply").GetBoolean());
    }

    [PostgresFact]
    public async Task EntityManager_OnMainCorrespondencePaths_IsForbiddenByGuard()
    {
        var post = await Delegate().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _lawyerId,
            importance = "normal",
            bodyHtml = "<p>نص</p>",
        }));
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);

        var get = await Delegate().GetAsync("/api/correspondence");
        Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
    }

    [PostgresFact]
    public async Task EntityManager_CreatesRepliesAndMarksSeen_ViaPortal()
    {
        // الفرق لا القيمة المطلقة: قاعدة الاختبار مشتركة بين الفئات فقد تحمل
        // مراسلات غير مؤكَّدة سابقة للمحامي نفسه.
        var unseenBeforeCreate = await ReadCount(Lawyer(), "/api/correspondence/unseen-count");

        // تسطير من البوابة (يثبت تركيب الخدمة في مسار المندوب).
        var create = await Delegate().PostAsync("/api/portal/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _lawyerId,
            importance = "urgent",
            bodyHtml = "<p>رد الجهة</p>",
        }));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await ReadJsonAsync(create);
        var id = created.GetProperty("id").GetInt32();
        Assert.StartsWith("دمشق-", created.GetProperty("correspondenceNumber").GetString());

        // جرس غير المؤكَّد المشاهدة قبل الرد (يشمل العاجل وغيره).
        Assert.Equal(unseenBeforeCreate + 1, await ReadCount(Lawyer(), "/api/correspondence/unseen-count"));

        // المحامي المستلم يرد من المسار الرئيسي — والرد يُوثّق مشاهدته تلقائيًا.
        var reply = await Lawyer().PostAsync($"/api/correspondence/{id}/replies",
            Json(new { bodyHtml = "<p>استلمنا، شكرًا</p>" }));
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);

        Assert.Equal(unseenBeforeCreate, await ReadCount(Lawyer(), "/api/correspondence/unseen-count"));

        var details = await ReadJsonAsync(await Lawyer().GetAsync($"/api/correspondence/{id}"));
        Assert.Equal("seen", details.GetProperty("viewStatus").GetString());
        Assert.Single(details.GetProperty("receipts").EnumerateArray());

        // المندوب المنشئ لا يرد على مراسلته (الرد للمستلم فقط).
        var selfReply = await Delegate().PostAsync($"/api/portal/correspondence/{id}/replies",
            Json(new { bodyHtml = "<p>رد ذاتي</p>" }));
        Assert.Equal(HttpStatusCode.Forbidden, selfReply.StatusCode);

        // المنشئ يضيف لاحقًا؛ المستلم يُمنع من اللاحق.
        var addendum = await Delegate().PostAsync($"/api/portal/correspondence/{id}/addenda",
            Json(new { bodyHtml = "<p>إلحاق</p>" }));
        Assert.Equal(HttpStatusCode.OK, addendum.StatusCode);
        var foreignAddendum = await Lawyer().PostAsync($"/api/correspondence/{id}/addenda",
            Json(new { bodyHtml = "<p>لاحق دخيل</p>" }));
        Assert.Equal(HttpStatusCode.Forbidden, foreignAddendum.StatusCode);

        // «تمت المشاهدة» الصريح يبقى متاحًا بعد الرد (لا يكرر التوثيق).
        var seen = await Lawyer().PostAsync($"/api/correspondence/{id}/mark-seen", Json(new { }));
        Assert.Equal(HttpStatusCode.OK, seen.StatusCode);
        Assert.Equal(unseenBeforeCreate, await ReadCount(Lawyer(), "/api/correspondence/unseen-count"));
    }

    [PostgresFact]
    public async Task Delegate_UnseenCount_ViaPortal_CountsNormalImportance()
    {
        // الشارة تشمل كل الأهميات لا العاجل وحده — مراسلة عادية تُحتسب فورًا.
        // الفرق لا القيمة المطلقة (قاعدة مشتركة بين فئات API).
        var lawyerBefore = await ReadCount(Lawyer(), "/api/correspondence/unseen-count");
        var delegateBefore = await ReadCount(Delegate(), "/api/portal/correspondence/unseen-count");

        var create = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "normal",
            bodyHtml = "<p>عادي للمندوب</p>",
        }));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        Assert.Equal(delegateBefore + 1,
            await ReadCount(Delegate(), "/api/portal/correspondence/unseen-count"));
        // كاتب المراسلة لا تتغير شارته — العدّاد للمستلم وحده.
        Assert.Equal(lawyerBefore, await ReadCount(Lawyer(), "/api/correspondence/unseen-count"));

        // توثيق المشاهدة يُنزل العدّاد (تنظيف حالة للاختبارات التالية).
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();
        var markSeen = await Delegate().PostAsync($"/api/portal/correspondence/{id}/mark-seen", Json(new { }));
        Assert.Equal(HttpStatusCode.OK, markSeen.StatusCode);
        Assert.Equal(delegateBefore, await ReadCount(Delegate(), "/api/portal/correspondence/unseen-count"));
    }

    private static async Task<int> ReadCount(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        return document.RootElement.GetProperty("count").GetInt32();
    }

    [PostgresFact]
    public async Task NonPartyHead_CannotReply_ButHeadOfGovernorate_CanView()
    {
        var create = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "normal",
            bodyHtml = "<p>للعلم</p>",
        }));
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var reply = await Head().PostAsync($"/api/correspondence/{id}/replies",
            Json(new { bodyHtml = "<p>رد الرئيس</p>" }));
        Assert.Equal(HttpStatusCode.Forbidden, reply.StatusCode);

        var view = await Head().GetAsync($"/api/correspondence/{id}");
        Assert.Equal(HttpStatusCode.OK, view.StatusCode);
    }

    [PostgresFact]
    public async Task Addendum_OverLimit_ReturnsBadRequest_NotNotFound()
    {
        // رسالة التحقق (تجاوز الحد) تُردّ 400 لا 404 — الفصل المقصود في F1.
        var create = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "normal",
            bodyHtml = "<p>الأصل</p>",
        }));
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var oversized = $"<p>{new string('ن', 10_001)}</p>";
        var response = await Lawyer().PostAsync($"/api/correspondence/{id}/addenda",
            Json(new { bodyHtml = oversized }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("الحد", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Reply_OverLimit_ReturnsBadRequest_OnPortalPath()
    {
        var create = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "normal",
            bodyHtml = "<p>الأصل</p>",
        }));
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        var oversized = $"<p>{new string('ن', 10_001)}</p>";
        var response = await Delegate().PostAsync($"/api/portal/correspondence/{id}/replies",
            Json(new { bodyHtml = oversized }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("الحد", await response.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Get_MissingLetter_ReturnsNotFound()
    {
        // غير-الموجود يُردّ 404 (عبر `KeyNotFoundException`) لا 400.
        var response = await Lawyer().GetAsync($"/api/correspondence/{int.MaxValue}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task Anonymous_CannotAccessCorrespondence()
    {
        var response = await Factory.CreateClient().GetAsync("/api/correspondence");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [PostgresFact]
    public async Task Delegate_OnFileLinked_TargetsUninvolvedLawyer_ReturnsBadRequest()
    {
        var response = await Delegate().PostAsync("/api/portal/correspondence", Json(new
        {
            documentId = _documentId,
            targetUserId = _lawyer2Id,
            importance = "normal",
            bodyHtml = "<p>للمحامي الثاني</p>",
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Lawyer_OnFileLinked_TargetsHead_ReturnsBadRequest()
    {
        var response = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = _documentId,
            targetUserId = _headId,
            importance = "normal",
            bodyHtml = "<p>لرئيس القسم</p>",
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Delegate_OnFileLinked_TargetsOwnerLawyer_ReturnsCreated()
    {
        var response = await Delegate().PostAsync("/api/portal/correspondence", Json(new
        {
            documentId = _documentId,
            targetUserId = _lawyerId,
            importance = "normal",
            bodyHtml = "<p>استفسار عن الملف</p>",
        }));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadJsonAsync(response);
        Assert.Equal(_documentId, body.GetProperty("documentId").GetInt32());
        Assert.Equal(_lawyerId, body.GetProperty("targetUserId").GetInt32());
    }

    [PostgresFact]
    public async Task MarkSeen_ForCreatorOrHead_ReturnsForbidden_AndTargetSucceeds()
    {
        // عقد `mark-seen` على السلك: المستلم فقط 403 لغيره، مع بقاء الحالة
        // «بانتظار» — الحجب على مستوى نقطة النهاية لا على زرّ في الواجهة.
        var create = await Lawyer().PostAsync("/api/correspondence", Json(new
        {
            documentId = (int?)null,
            targetUserId = _delegateId,
            importance = "urgent",
            bodyHtml = "<p>عاجل</p>",
        }));
        var id = (await ReadJsonAsync(create)).GetProperty("id").GetInt32();

        // حق التوثيق والرد على السلك قرار خادم لا زرّ: المنشئ والرئيس بلا حق، والمستلم وحده بحق.
        var creatorDetail = await ReadJsonAsync(
            await Lawyer().GetAsync($"/api/correspondence/{id}"));
        Assert.False(creatorDetail.GetProperty("canMarkSeen").GetBoolean());
        Assert.False(creatorDetail.GetProperty("canReply").GetBoolean());
        var headDetail = await ReadJsonAsync(
            await Head().GetAsync($"/api/correspondence/{id}"));
        Assert.False(headDetail.GetProperty("canMarkSeen").GetBoolean());
        Assert.False(headDetail.GetProperty("canReply").GetBoolean());

        // المنشئ (المحامي) لا يوثّق نيابةً عن المستلم.
        var byCreator = await Lawyer().PostAsync($"/api/correspondence/{id}/mark-seen", Json(new { }));
        Assert.Equal(HttpStatusCode.Forbidden, byCreator.StatusCode);

        // رئيس قسم المحافظة (قارئ مصرَّح) كذلك — يقرأ ولا يؤشّر.
        var byHead = await Head().PostAsync($"/api/correspondence/{id}/mark-seen", Json(new { }));
        Assert.Equal(HttpStatusCode.Forbidden, byHead.StatusCode);

        // الحالة لم تتغيّر بِرفض غير المستلم.
        var detailBefore = await ReadJsonAsync(
            await Delegate().GetAsync($"/api/portal/correspondence/{id}"));
        Assert.Equal("pending", detailBefore.GetProperty("viewStatus").GetString());
        Assert.True(detailBefore.GetProperty("canMarkSeen").GetBoolean());
        Assert.True(detailBefore.GetProperty("canReply").GetBoolean());
        Assert.Equal(0, detailBefore.GetProperty("receipts").GetArrayLength());

        // المستلم يوثّق بنجاح.
        var byTarget = await Delegate().PostAsync($"/api/portal/correspondence/{id}/mark-seen", Json(new { }));
        Assert.Equal(HttpStatusCode.OK, byTarget.StatusCode);

        var detailAfter = await ReadJsonAsync(
            await Delegate().GetAsync($"/api/portal/correspondence/{id}"));
        Assert.Equal("seen", detailAfter.GetProperty("viewStatus").GetString());
        Assert.True(detailAfter.GetProperty("canMarkSeen").GetBoolean());
        Assert.Equal(1, detailAfter.GetProperty("receipts").GetArrayLength());
    }

    [PostgresFact]
    public async Task TargetsEndpoint_WithDocumentId_ReturnsScopeDelegatesOnly()
    {
        var response = await Lawyer().GetAsync(
            $"/api/correspondence/targets?q=مندوب&documentId={_documentId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadJsonAsync(response);
        var fullNames = body.EnumerateArray()
            .Select(t => t.GetProperty("fullName").GetString())
            .ToList();
        Assert.Single(fullNames);
        Assert.Equal("المندوب", fullNames[0]);
    }
}
