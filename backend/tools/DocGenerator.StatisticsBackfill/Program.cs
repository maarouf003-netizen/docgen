using System.Text.Json;
using DocGenerator.Application.Common;
using DocGenerator.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

Console.OutputEncoding = System.Text.Encoding.UTF8;

if (args.Any(static a => a is "--help" or "-h"))
{
    PrintHelp();
    return 0;
}

var apply = args.Any(static a => a == "--apply");
var verifyOnly = args.Any(static a => a == "--verify-only");
var batchSize = 500;
var activationRaw = GetOption(args, "--activation-date");
var connectionArg = GetOption(args, "--connection");

if (apply && verifyOnly)
{
    Console.Error.WriteLine("لا يمكن الجمع بين --apply و--verify-only");
    return 2;
}

if (GetOption(args, "--batch-size") is { } batchRaw)
{
    if (!int.TryParse(batchRaw, out batchSize) || batchSize <= 0)
    {
        Console.Error.WriteLine("قيمة --batch-size غير صالحة");
        return 2;
    }
}

var rawConnection = (string.IsNullOrWhiteSpace(connectionArg) ? null : connectionArg)
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
if (string.IsNullOrWhiteSpace(rawConnection))
{
    Console.Error.WriteLine(
        "سلسلة اتصال PostgreSQL مطلوبة: DATABASE_URL أو ConnectionStrings__DefaultConnection أو --connection=...");
    return 2;
}

string connection;
try
{
    connection = PostgresConnectionString.Normalize(rawConnection);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"سلسلة اتصال PostgreSQL غير صالحة: {ex.Message}");
    return 2;
}

var timeZoneId = Environment.GetEnvironmentVariable("TimeZone__Id");
var timeZone = ServerClock.ResolveTimeZone(timeZoneId);
var clock = TimeProvider.System;
var nowLocal = DateOnly.FromDateTime(
    DocumentTemporal.ToLocalDate(clock.GetUtcNow().UtcDateTime, timeZone));

DateOnly activationDate;
if (activationRaw is null)
{
    activationDate = nowLocal;
}
else
{
    if (string.IsNullOrWhiteSpace(activationRaw))
    {
        Console.Error.WriteLine("قيمة --activation-date مطلوبة — استخدم --activation-date=1/8/2026");
        return 2;
    }

    DateTime? parsed;
    try
    {
        parsed = FreeDateParser.Parse(activationRaw, "تاريخ التفعيل");
    }
    catch (ArgumentException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 2;
    }

    if (parsed is null)
    {
        Console.Error.WriteLine("تاريخ التفعيل فارغ — استخدم --activation-date=1/8/2026");
        return 2;
    }
    activationDate = DateOnly.FromDateTime(parsed.Value);
}

var dbOptions = new DbContextOptionsBuilder<DocGeneratorPostgresDbContext>()
    .UseNpgsql(connection)
    .Options;

try
{
    await using var db = new DocGeneratorPostgresDbContext(dbOptions);
    var service = new DocumentStatusHistoryBackfillService(db, clock, timeZone);

    BackfillSummary? backfill = null;
    if (!verifyOnly)
        backfill = await service.BackfillAsync(batchSize, dryRun: !apply, CancellationToken.None);

    var verification = await service.VerifyAsync(activationDate, CancellationToken.None);

    var mode = verifyOnly ? "verify-only" : apply ? "apply" : "dry-run";
    bool? dryRun = verifyOnly ? null : !apply;
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        mode,
        dryRun,
        activationDate = activationDate.ToString("yyyy-MM-dd"),
        backfill,
        verification,
    }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));

    return verification.FailedDocuments == 0 ? 0 : 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"فشل تنفيذ أداة التعبئة/التحقق: {ex.Message}");
    return 1;
}

static string? GetOption(string[] arguments, string name)
{
    foreach (var argument in arguments)
    {
        if (argument.StartsWith(name + "=", StringComparison.Ordinal))
            return argument[(name.Length + 1)..];
        if (argument == name)
            return string.Empty;
    }
    return null;
}

static void PrintHelp()
{
    Console.WriteLine(
        """
        أداة التعبئة الرجعية والتحقق لسجل حالات الملف (إحصاءات نهاية الفترة — المرحلة 2)
        الاستخدام:
          dotnet run --project backend/tools/DocGenerator.StatisticsBackfill -- [خيارات]
        الخيارات:
          --apply                   تنفيذ الكتابة فعليًا (بدونه: محاكاة dry-run فقط)
          --verify-only             تشغيل التحقق فقط دون تعبئة
          --activation-date=1/8/2026 تاريخ التفعيل (الافتراضي: اليوم المحلي)
          --batch-size=500          حجم دفعة المعاملة
          --connection=...          سلسلة اتصال PostgreSQL (وإلا DATABASE_URL/ConnectionStrings__DefaultConnection)
        ملاحظة: اطبع نسخة احتياطية مُتحقَّقة قبل --apply. لا تُشغّل الأداة على نسخة قديمة لا تكتب السجل.
        """);
}
