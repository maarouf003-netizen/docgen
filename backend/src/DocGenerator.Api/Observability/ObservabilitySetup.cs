using System.Reflection;
using DocGenerator.Application.Common.Observability;
using DocGenerator.Infrastructure.Caching;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace DocGenerator.Api.Observability;

/// <summary>
/// `P5-01` — رصد اختياري (`OpenTelemetry`): تتبع + مقاييس مع مُصدِّر `OTLP`،
/// **ولا شيء إطلاقًا** عند غياب نقطة نهاية. التسجيل هنا لا يبني مزوّدًا ولا يفتح
/// اتصالًا؛ مزوّد التتبع/المقاييس يُنشأ فقط عند تفعيل الرصد.
/// </summary>
public static class ObservabilitySetup
{
    /// <summary>مفتاح الإعداد المفضّل لنقطة نهاية `OTLP`.</summary>
    public const string EndpointConfigurationKey = "Observability:OtlpEndpoint";

    /// <summary>
    /// عدّادات `Npgsql` (مجمّع الاتصالات/الأوامر) — يغذّي `SLO-5` ولوحة pool (P5-02b).
    /// </summary>
    public const string NpgsqlMetricMeter = "Npgsql";

    private static readonly string[] MetricMeters = [NpgsqlMetricMeter, ReferenceDataDiagnostics.MeterName];

    /// <summary>متغيّر البيئة القياسي — يُقرأ كبديل عند غياب المفتاح أعلاه.</summary>
    public const string OtlpEndpointEnvironmentVariable = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public const string ServiceNameConfigurationKey = "Observability:ServiceName";

    /// <summary>مفتاح بروتوكول التصدير (`grpc` أو `http/protobuf`).</summary>
    public const string ProtocolConfigurationKey = "Observability:OtlpProtocol";

    /// <summary>مفتاح ترويسات مصادقة الجامع (`key=value,key2=value2`).</summary>
    public const string HeadersConfigurationKey = "Observability:OtlpHeaders";

    /// <summary>متغيّرا البيئة القياسيان البديلان لبروتوكول/ترويسات `OTLP`.</summary>
    public const string OtlpProtocolEnvironmentVariable = "OTEL_EXPORTER_OTLP_PROTOCOL";

    public const string OtlpHeadersEnvironmentVariable = "OTEL_EXPORTER_OTLP_HEADERS";

    public const string DefaultOtlpProtocol = "grpc";

    public const string HttpProtobufOtlpProtocol = "http/protobuf";

    public const string DefaultServiceName = "docgen-api";

    /// <summary>سمة المورد القياسية (اسمها كما في متطلبات `P5-01`).</summary>
    public const string DeploymentEnvironmentAttributeName = "deployment.environment";

    /// <summary>
    /// يقرأ الإعدادات الفعّالة: نقطة النهاية (إعداد التطبيق ثم متغيّر البيئة)،
    /// واسم الخدمة (افتراضي <c>docgen-api</c>)، ونسخة التطبيق وبيئة النشر.
    /// </summary>
    public static ObservabilitySettings ReadSettings(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var endpoint = ReadNonEmpty(configuration[EndpointConfigurationKey])
            ?? ReadNonEmpty(configuration[OtlpEndpointEnvironmentVariable]);
        var serviceName = ReadNonEmpty(configuration[ServiceNameConfigurationKey]) ?? DefaultServiceName;
        var deploymentEnvironment = ReadNonEmpty(environment.EnvironmentName) ?? "Unknown";
        var protocol = ParseProtocol(
            ReadNonEmpty(configuration[ProtocolConfigurationKey])
            ?? ReadNonEmpty(configuration[OtlpProtocolEnvironmentVariable]));
        var headers = ParseHeaders(
            ReadNonEmpty(configuration[HeadersConfigurationKey])
            ?? ReadNonEmpty(configuration[OtlpHeadersEnvironmentVariable]));

        return new ObservabilitySettings(
            endpoint,
            serviceName,
            ReadServiceVersion(),
            deploymentEnvironment,
            protocol,
            headers);
    }

    /// <summary>
    /// يسجّل التتبع والمقاييس ومُصدِّر `OTLP` **فقط** إذا وُجدت نقطة نهاية غير فارغة.
    /// عند الغياب يعيد المجموعة كما هي بلا أي تسجيل (ولا حتى مُصدِّر معطَّل).
    /// </summary>
    public static IServiceCollection AddDocGeneratorObservability(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);

        var settings = ReadSettings(configuration, environment);
        if (!settings.IsEnabled)
            return services;

        var endpoint = ParseEndpoint(settings.OtlpEndpoint!);
        var (traceEndpoint, metricsEndpoint) = ResolveSignalEndpoints(settings);
        var protocol = settings.OtlpProtocol == HttpProtobufOtlpProtocol
            ? OtlpExportProtocol.HttpProtobuf
            : OtlpExportProtocol.Grpc;
        var headers = settings.OtlpHeaders is { Count: > 0 }
            ? string.Join(",", settings.OtlpHeaders.Select(pair => $"{pair.Key}={pair.Value}"))
            : null;

        void Apply(OtlpExporterOptions options, Uri signalEndpoint)
        {
            options.Endpoint = signalEndpoint;
            options.Protocol = protocol;
            // OTLP spec: ترويسات المصادقة نص `key=value` مفصولة بفواصل؛ لا أسرار في السجلات.
            if (headers is not null)
                options.Headers = headers;
        }

        // يبقى الإعداد العام للتوافق/الاختبارات؛ المُصدِّرات نفسها تُضبط لكل إشارة أدناه.
        services.Configure<OtlpExporterOptions>(options => Apply(options, endpoint));

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(settings.ServiceName, serviceVersion: settings.ServiceVersion)
                .AddAttributes(new KeyValuePair<string, object>[]
                {
                    new(DeploymentEnvironmentAttributeName, settings.DeploymentEnvironment),
                }))
            .WithTracing(tracing => tracing
                // المصدر المشترك لمعالجات `Application` (أوامر/استعلامات).
                .AddSource(ApplicationDiagnostics.ActivitySourceName)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                // PII: لا نُثري الوسوم بأي محتوى طلب؛ حزمة EF 1.21 تُصدر نص SQL
                // المُعقَّم (placeholders) ولا تُصدر قيم المعاملات افتراضيًا (الخاصية
                // الداخلية في 1.21 غير قابلة للضبط من الخارج، وقيمتها الافتراضية false).
                .AddEntityFrameworkCoreInstrumentation()
                .AddOtlpExporter(options => Apply(options, traceEndpoint)))
            .WithMetrics(metrics => metrics
                .AddMeter(MetricMeters)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter(options => Apply(options, metricsEndpoint)));

        return services;
    }

    /// <summary>
    /// نقاط نهاية OTLP لكل إشارة: `grpc` يستخدم العنوان كما هو، و`http/protobuf`
    /// يلحق `/v1/traces` و`/v1/metrics` بالعنوان الأساسي (وإلا أُرسلت الإشارتان
    /// إلى `POST /` أو إلى مسار التتبّع نفسه).
    /// </summary>
    public static (Uri Trace, Uri Metrics) ResolveSignalEndpoints(ObservabilitySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var baseUri = ParseEndpoint(settings.OtlpEndpoint!);
        if (settings.OtlpProtocol != HttpProtobufOtlpProtocol)
            return (baseUri, baseUri);

        return (AppendPath(baseUri, "v1/traces"), AppendPath(baseUri, "v1/metrics"));
    }

    private static Uri AppendPath(Uri baseUri, string path)
    {
        // لا نُكرِّر مسار الإشارة إن مرّره المالك كاملًا (‎…/v1/traces أو ‎…/v1/metrics).
        var basePath = baseUri.AbsolutePath.TrimEnd('/');
        var signalSuffix = basePath.EndsWith("/v1/traces", StringComparison.OrdinalIgnoreCase)
            ? "/v1/traces"
            : basePath.EndsWith("/v1/metrics", StringComparison.OrdinalIgnoreCase)
                ? "/v1/metrics"
                : null;
        if (signalSuffix is not null)
            basePath = basePath[..^signalSuffix.Length];
        if (basePath.Length == 0 || basePath == "/")
            basePath = string.Empty;
        var baseText = $"{baseUri.GetLeftPart(UriPartial.Authority)}{basePath}/";
        return new Uri(new Uri(baseText), path);
    }

    private static string ParseProtocol(string? protocol)
    {
        if (protocol is null)
            return DefaultOtlpProtocol;

        var normalized = protocol.Trim().ToLowerInvariant();
        if (normalized is DefaultOtlpProtocol or HttpProtobufOtlpProtocol)
            return normalized;

        throw new InvalidOperationException(
            $"{ProtocolConfigurationKey} (or {OtlpProtocolEnvironmentVariable}) must be "
            + $"'{DefaultOtlpProtocol}' or '{HttpProtobufOtlpProtocol}'. Actual value: '{protocol}'.");
    }

    private static IReadOnlyDictionary<string, string>? ParseHeaders(string? headers)
    {
        if (headers is null)
            return null;

        var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in headers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0 || separator == pair.Length - 1)
            {
                throw new InvalidOperationException(
                    $"{HeadersConfigurationKey} (or {OtlpHeadersEnvironmentVariable}) must be a "
                    + "comma-separated list of key=value pairs. Value is redacted from this message.");
            }

            var key = pair[..separator].Trim();
            var value = pair[(separator + 1)..].Trim();
            if (key.Length == 0 || value.Length == 0)
            {
                throw new InvalidOperationException(
                    $"{HeadersConfigurationKey} (or {OtlpHeadersEnvironmentVariable}) contains an empty "
                    + "key or value. Values are redacted from this message.");
            }

            parsed[key] = value;
        }

        return parsed.Count == 0 ? null : parsed;
    }

    private static Uri ParseEndpoint(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException(
                $"{EndpointConfigurationKey} (or {OtlpEndpointEnvironmentVariable}) must be an absolute "
                + $"http/https URI, for example http://collector:4317. Actual value: '{endpoint}'.");
        }

        return uri;
    }

    private static string? ReadNonEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string ReadServiceVersion()
    {
        var assembly = typeof(Program).Assembly;
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational.Trim();

        return assembly.GetName().Version?.ToString() ?? "unknown";
    }
}
