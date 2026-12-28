using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace DocGenerator.Api.Tests;

[Collection(ApiTestCollection.Name)]
public class WordGenerationIntegrationTests
{
    private const string WordContentType =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private readonly ApiFactory _factory;

    public WordGenerationIntegrationTests(ApiFactory factory) => _factory = factory;

    private async Task<string> LoginLawyerAsync() =>
        (await _factory.LoginAsync("lawyer1", "123456"))!.Token!;

    private static int s_numberSeq;

    private static async Task<(int Id, string Number)> CreateFullDocumentAsync(ApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.SetAuthCookie(token);
        // رقم فريد لكل استدعاء (RF-009): القاعدة المشتركة تمنع تكرار المفتاح (الدائرة + الرقم + النوع + السنة).
        var number = $"520{System.Threading.Interlocked.Increment(ref s_numberSeq):D4}";
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "أحمد",
            borrowerFather = "خالد",
            borrowerFamily = "الخطيب",
            borrowerAddress = "المزة",
            borrowerAddressType = "موطن مختار",
            court = "دمشق",
            contractType = "تعهد",
            contractTypeSelector = "مصرفي",
            contractNumber = "12/2024",
            amountNumeric = 500,
            applicant = "المدير العام",
            lawyer = "المحامي",
            fileNumber = number,
            fileType = "أساس",
            fileYear = "2024",
            fileRegistrationDate = "01/01/2024",
            seizureDate = "15/03/2025",
            guarantors = new[]
            {
                new
                {
                    guarantorNumber = 1,
                    name = "سمير",
                    father = "حسن",
                    family = "علي",
                    address = "حلب",
                    addressType = "موطن مختار",
                },
            },
            assets = new[]
            {
                new
                {
                    assetKind = "عقار",
                    owners = new[] { "أحمد خالد الخطيب" },
                    property = "منزل",
                    propertyNumber = "12",
                    propertyDistrict = "المزة",
                    landRegistry = "سجل 3",
                    shareType = "كامل",
                },
            },
        });
        response.EnsureSuccessStatusCode();
        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        return (doc.RootElement.GetProperty("id").GetInt32(), number);
    }

    private static async Task<int> GetFirstEstateIdAsync(HttpClient client, int docId)
    {
        var response = await client.GetAsync($"/api/documents/{docId}");
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("assets")[0].GetProperty("id").GetInt32();
    }

    private static async Task<(int DocId, int HeirId, int EstateId)> CreateDocumentWithHeirsAndEstateAsync(
        ApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "أحمد",
            borrowerFather = "خالد",
            borrowerFamily = "الخطيب",
            court = "دمشق",
            contractType = "تعهد",
            contractTypeSelector = "مصرفي",
            amountNumeric = 500,
            borrowerHeirs = new[]
            {
                new { name = "محمود الحلبي", addressType = "عنوان", address = "المزة" },
            },
            assets = new[]
            {
                new
                {
                    assetKind = "عقار",
                    owners = new[] { "أحمد خالد الخطيب" },
                    property = "منزل",
                    propertyNumber = "12",
                    propertyDistrict = "المزة",
                    landRegistry = "سجل 3",
                    shareType = "كامل",
                },
            },
        });
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var docId = doc.RootElement.GetProperty("id").GetInt32();
        var heirId = doc.RootElement.GetProperty("borrowerHeirs")[0].GetProperty("id").GetInt32();
        var estateId = doc.RootElement.GetProperty("assets")[0].GetProperty("id").GetInt32();
        return (docId, heirId, estateId);
    }

    private static async Task<string> ReadDocumentXmlAsync(HttpResponseMessage response)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync();
        using var ms = new MemoryStream(bytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml");
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry!.Open(), Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    /// <summary>
    /// النص المرئي من `word/document.xml`: دمج كل مقاطع `<w:t>` داخل الفقرة الواحدة؛ الكلمات قد
    /// تتوزع على عدة runs (واجهة Word تقسمها)، فلا يصح البحث عن عبارة في XML الخام.
    /// </summary>
    private static string ExtractDocumentText(string xml)
    {
        var document = XDocument.Parse(xml);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        return string.Join(
            "\n",
            document.Descendants(w + "p").Select(p => string.Concat(p.Descendants(w + "t").Select(t => t.Value))));
    }

    [PostgresFact]
    public async Task Generate_SeizureTemplate_ReturnsValidDocxWithFilledPlaceholders()
    {
        var token = await LoginLawyerAsync();
        var (id, number) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=004", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".docx", response.Content.Headers.ContentDisposition!.FileName!);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1000);

        using var ms = new MemoryStream(bytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        var contentTypes = zip.GetEntry("[Content_Types].xml");
        var document = zip.GetEntry("word/document.xml");
        Assert.NotNull(contentTypes);
        Assert.NotNull(document);

        using var reader = new StreamReader(document!.Open(), Encoding.UTF8);
        var xml = await reader.ReadToEndAsync();
        var text = ExtractDocumentText(xml);
        Assert.DoesNotContain("{{", text);
        Assert.DoesNotContain("}}", text);
        Assert.DoesNotContain("{%", text);
        Assert.DoesNotContain("%}", text);
        Assert.Contains("إلى منظومة الحجز الاحتياطي لدى وزارة العدل", text);
        Assert.Contains("ع/ط السيد المحامي العام في دمشق", text);
        Assert.Contains(
            $"بالملف التنفيذي رقم {number} ونوعه أساس لعام {ApiTestClock.CurrentYear}", text);
        Assert.DoesNotContain("لعام 2024", text);
        Assert.Contains(
            "والمتكون بين الجهة طالبة التنفيذ: المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة",
            text);
        Assert.Contains(
            "في مواجهة الجهة المنفذ ضدها: أحمد خالد الخطيب، سمير حسن علي",
            text);
        Assert.Contains("قررت رئاسة التنفيذ المدني في 15/03/2025", text);
        Assert.Contains("رئيس التنفيذ المدني في دمشق", text);
        Assert.Contains("رئيس النيابة العامة في دمشق", text);

        var header = zip.GetEntry("word/header1.xml");
        Assert.NotNull(header);
        using var headerReader = new StreamReader(header!.Open(), Encoding.UTF8);
        var headerXml = await headerReader.ReadToEndAsync();
        Assert.DoesNotContain("{{", headerXml);
        Assert.Contains("دمشق", headerXml);
        Assert.NotNull(zip.GetEntry("word/media/image1.png"));
    }

    [PostgresFact]
    public async Task Generate_MissingTemplateParam_ReturnsBadRequest()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Generate_UnknownTemplateCode_ReturnsBadRequest()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=999", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Generate_NotFoundDocument_ReturnsNotFound()
    {
        var token = await LoginLawyerAsync();

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/999999/generate?template=004", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task Generate_ByLawyerFromAnotherBranch_ReturnsForbidden()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var other = await _factory.CreateUserAsync("other_lawyer", UserRole.Lawyer, branchId: 2);
        Assert.NotNull(other);

        var client = _factory.AuthorizedClient("other_lawyer");
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=004", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task Generate_GuarantorNotice_WithRecipient_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=003&recipient=1", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("سمير حسن علي", xml);
    }

    [PostgresFact]
    public async Task Generate_PropertySale_WithoutEstate_ReturnsBadRequest()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=005", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task Generate_PropertySale_WithEstate_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var estateId = await GetFirstEstateIdAsync(client, id);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=005&estateIds={estateId}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("تمام عقارك رقم 12 من المنطقة العقارية المزة", xml);
    }

    [PostgresFact]
    public async Task Generate_PropertySalePaper_WithEstate_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var estateId = await GetFirstEstateIdAsync(client, id);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=006&estateIds={estateId}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("تمام عقارك رقم 12 من المنطقة العقارية المزة", xml);
    }

    [PostgresFact]
    public async Task Generate_NoticePaper_WithRecipient_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=007&recipient=0", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("أحمد", xml);
    }

    [PostgresFact]
    public async Task Generate_HeirNotice_WithHeirId_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, heirId, _) = await CreateDocumentWithHeirsAndEstateAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=003&heirId={heirId}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("محمود الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)", xml);
        Assert.Contains("عنوانه المزة", xml);
    }

    [PostgresFact]
    public async Task Generate_PropertySaleHeir_WithHeirId_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, heirId, estateId) = await CreateDocumentWithHeirsAndEstateAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=005&estateIds={estateId}&heirId={heirId}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("محمود الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)", xml);
    }

    [PostgresFact]
    public async Task Generate_HeirPaperNotice_WithHeirId_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, heirId, _) = await CreateDocumentWithHeirsAndEstateAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=007&heirId={heirId}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("محمود الحلبي إضافة لتركة المتوفى (أحمد خالد الخطيب)", xml);
        Assert.DoesNotContain("عنوانه المزة", xml);
    }

    [PostgresFact]
    public async Task Generate_PropertySeizure_WithEstate_ReturnsValidDocx()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var estateId = await GetFirstEstateIdAsync(client, id);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=PS&estateIds={estateId}", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.Contains("سجل 3", xml);
        Assert.Contains("12", xml);
    }

    /// <summary>
    /// قرار المالك 2026-12-08: توليد المستندات لصفة «الجهة العامة متدخلة» ممنوع (كان مسموحًا).
    /// اختبار انحدار حرج — لو أُعيد الحارس القديم (executed/deposit/restoration فقط) لمرّ أخضر.
    /// </summary>
    [PostgresFact]
    public async Task Generate_IntervenerSide_ReturnsGenerationNotAllowed()
    {
        var token = await LoginLawyerAsync();
        var id = await SeedSideDocumentAsync(GeneralEntitySideCatalog.Intervener);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=004", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("generation_not_allowed", problem.RootElement.GetProperty("code").GetString());
        Assert.Contains("متدخلة", problem.RootElement.GetProperty("message").GetString());
    }

    /// <summary>
    /// رسائل رفض التوليد المحفوظة لبقية الصفات غير القابلة للتوليد لم تتغيّر بعد توحيد الحارس
    /// عبر الخريطة — ضمان أن التوحيد لم يسحق التخصيص النصي.
    /// </summary>
    [PostgresFact]
    public async Task Generate_ExecutedAndRestorationSides_PreserveTheirDenialMessages()
    {
        var token = await LoginLawyerAsync();
        var executedId = await SeedSideDocumentAsync(GeneralEntitySideCatalog.Executed);
        var restorationId = await SeedSideDocumentAsync(GeneralEntitySideCatalog.Restoration);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);

        var executed = await client.PostAsync($"/api/documents/{executedId}/generate?template=004", null);
        Assert.Equal(HttpStatusCode.BadRequest, executed.StatusCode);
        using (var problem = JsonDocument.Parse(await executed.Content.ReadAsStringAsync()))
        {
            Assert.Equal("generation_not_allowed", problem.RootElement.GetProperty("code").GetString());
            Assert.Contains("منفذ عليها", problem.RootElement.GetProperty("message").GetString());
            Assert.Contains("عرض وايداع", problem.RootElement.GetProperty("message").GetString());
        }

        var restoration = await client.PostAsync($"/api/documents/{restorationId}/generate?template=004", null);
        Assert.Equal(HttpStatusCode.BadRequest, restoration.StatusCode);
        using (var problem = JsonDocument.Parse(await restoration.Content.ReadAsStringAsync()))
        {
            Assert.Equal("generation_not_allowed", problem.RootElement.GetProperty("code").GetString());
            Assert.Contains("طالبة ترميم", problem.RootElement.GetProperty("message").GetString());
            Assert.Contains("قيد الإعداد", problem.RootElement.GetProperty("message").GetString());
        }
    }

    [PostgresFact]
    public async Task Generate_Summon_Banking_UsesStructuredKeysAndRegularBranch()
    {
        var token = await LoginLawyerAsync();
        var (id, _) = await CreateFullDocumentAsync(_factory, token);

        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var response = await client.PostAsync($"/api/documents/{id}/generate?template=001", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.DoesNotContain("{%", xml);
        var text = ExtractDocumentText(xml);
        Assert.DoesNotContain("مثال المدير العام", text);

        Assert.Contains("المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة", text);
        Assert.Contains("تعهد رقم 12/2024", text);
        Assert.Contains("المادة 275", text);
        Assert.Contains("بإلقاء الحجز التنفيذي", text);
        Assert.DoesNotContain("للمادة 320", text);
        Assert.DoesNotContain("بإلقاء الحجز الاحتياطي", text);
    }

    [PostgresFact]
    public async Task Generate_Summon_Precautionary_RendersArticle320Branch()
    {
        var token = await LoginLawyerAsync();
        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var number = $"530{System.Threading.Interlocked.Increment(ref s_numberSeq):D4}";
        var create = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "زيد",
            borrowerFather = "عمر",
            borrowerFamily = "الحموي",
            borrowerAddress = "المزة",
            borrowerAddressType = "عنوان",
            court = "دمشق",
            documentType = "قرار حجز احتياطي",
            contractTypeSelector = "احتياطي",
            precautionaryType = "عادي",
            contractType = "محكمة البداية المدنية المصرفية",
            contractNumber = "55",
            contractDate = "2/2/2026",
            inclusionText = "تثبيت ملكية عقار",
            applicant = "المدير العام",
            lawyer = "المحامي",
            fileNumber = number,
            fileType = "أساس",
            fileYear = "2026",
            fileRegistrationDate = "01/01/2026",
        });
        create.EnsureSuccessStatusCode();
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var id = created.RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsync($"/api/documents/{id}/generate?template=001", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("{%", xml);
        var text = ExtractDocumentText(xml);
        Assert.Contains("320 أصول محاكمات", text);
        Assert.Contains("بإلقاء الحجز الاحتياطي", text);
        Assert.DoesNotContain("المادة 275", text);
        Assert.DoesNotContain("بإلقاء الحجز التنفيذي", text);
        Assert.Contains("قرار محكمة البداية المدنية المصرفية رقم 55 تاريخ 2/2/2026", text);
        Assert.Contains("تثبيت ملكية عقار", text);
    }

    [PostgresFact]
    public async Task Generate_Record_Banking_RendersStructuredKeysAndKeepsLayout()
    {
        var token = await LoginLawyerAsync();
        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var number = $"550{System.Threading.Interlocked.Increment(ref s_numberSeq):D4}";
        var create = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "أحمد",
            borrowerFather = "خالد",
            borrowerFamily = "الخطيب",
            borrowerAddress = "المزة",
            borrowerAddressType = "موطن مختار",
            court = "دمشق",
            contractType = "تعهد",
            contractTypeSelector = "مصرفي",
            contractNumber = "12/2024",
            contractDate = "1/8/2026",
            amountNumeric = 500,
            applicant = "نص قديم لا يظهر",
            applicantPublicEntities = new[]
            {
                new { name = "المدير العام", branch = "فرع المزة", governorate = "دمشق" },
            },
            lawyer = "المحامي",
            fileNumber = number,
            fileType = "أساس",
            fileYear = "2026",
            fileRegistrationDate = "01/01/2026",
            guarantors = new[]
            {
                new
                {
                    guarantorNumber = 1,
                    name = "سمير",
                    father = "حسن",
                    family = "علي",
                    address = "حلب",
                    addressType = "موطن مختار",
                },
            },
        });
        create.EnsureSuccessStatusCode();
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var id = created.RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsync($"/api/documents/{id}/generate?template=002", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WordContentType, response.Content.Headers.ContentType!.MediaType);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("}}", xml);
        Assert.DoesNotContain("{%", xml);
        var text = ExtractDocumentText(xml);
        Assert.Contains("محضر تنفيذي", text);
        Assert.Contains("المدير العام إضافة لوظيفته، تمثله إدارة قضايا الدولة", text);
        Assert.DoesNotContain("نص قديم لا يظهر", text);
        Assert.DoesNotContain("فرع المزة", text);
        Assert.Contains("أحمد خالد الخطيب متخذا موطنا مختاراً المزة", text);
        Assert.Contains("تعهد رقم 12/2024 تاريخ 1/8/2026", text);
        Assert.Contains("التزام الجهة المنفذ عليها بدفع مبلغ", text);
        Assert.Contains("بيان مقدار الرسوم المدفوعة تباعا منذ ابتداء المعاملة", text);
    }

    [PostgresFact]
    public async Task Generate_Record_Precautionary_OmitsDebtorAddressAndUsesDecisionSanad()
    {
        var token = await LoginLawyerAsync();
        var client = _factory.CreateClient();
        client.SetAuthCookie(token);
        var number = $"540{System.Threading.Interlocked.Increment(ref s_numberSeq):D4}";
        var create = await client.PostAsJsonAsync("/api/documents", new
        {
            borrowerName = "زيد",
            borrowerFather = "عمر",
            borrowerFamily = "الحموي",
            borrowerAddress = "المزة",
            borrowerAddressType = "عنوان",
            court = "دمشق",
            documentType = "قرار حجز احتياطي",
            contractTypeSelector = "احتياطي",
            precautionaryType = "عادي",
            contractType = "محكمة البداية المدنية المصرفية",
            contractNumber = "55",
            contractDate = "2/2/2026",
            inclusionText = "تثبيت ملكية عقار",
            applicant = "المدير العام",
            lawyer = "المحامي",
            fileNumber = number,
            fileType = "أساس",
            fileYear = "2026",
            fileRegistrationDate = "01/01/2026",
        });
        create.EnsureSuccessStatusCode();
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var id = created.RootElement.GetProperty("id").GetInt32();

        var response = await client.PostAsync($"/api/documents/{id}/generate?template=002", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var xml = await ReadDocumentXmlAsync(response);
        Assert.DoesNotContain("{{", xml);
        Assert.DoesNotContain("{%", xml);
        var text = ExtractDocumentText(xml);
        Assert.Contains("محضر تنفيذي", text);
        Assert.Contains("قرار محكمة البداية المدنية المصرفية رقم 55 تاريخ 2/2/2026", text);
        Assert.Contains("تثبيت ملكية عقار", text);
        Assert.Contains("زيد عمر الحموي", text);
        Assert.DoesNotContain("المزة", text);
        Assert.DoesNotContain("متخذا موطنا مختاراً", text);
    }

    /// <summary>
    /// يبذر ملفًا بصفة محددة لمالك الملف (`lawyer1`) مباشرة في القاعدة — لاختبار حارس التوليد
    /// بلا المرور بتحقق الإنشاء الكامل للأطراف. بلا رقم/دائرة (لا يمسّه قيد الملف المرقّم).
    /// </summary>
    private async Task<int> SeedSideDocumentAsync(string side)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DocGeneratorDbContext>();
        var lawyer = db.Users.Single(u => u.Username == "lawyer1");
        var document = new Document
        {
            BranchId = lawyer.BranchId,
            CreatedById = lawyer.Id,
            BorrowerName = "مقترض توليد " + side,
            GeneralEntitySide = side,
            IsDraft = false,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        return document.Id;
    }
}
