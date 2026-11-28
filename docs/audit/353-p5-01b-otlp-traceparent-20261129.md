# `P5-01b` — OTLP/HTTP وترويسات الجامع و`traceparent` — 2026-11-29

> **لقطة مؤرخة** — **الأساس:** `2330fd33`. **الالتزام:** `04671ff0`.

## 1. التغيير

- **الخادم:** `Observability:OtlpProtocol`/`OTEL_EXPORTER_OTLP_PROTOCOL`
  (`grpc` افتراضيًا أو `http/protobuf`) و`Observability:OtlpHeaders`/
  `OTEL_EXPORTER_OTLP_HEADERS` (`key=value,key2=value2`). تحقق صارم يفشل سريعًا عند
  قيمة غير صالحة، ورسائل الخطأ **لا تطبع قيم الترويسات**. `OtlpExporterOptions`
  يضبط `Protocol` و`Headers`، و`appsettings.json` يحمل المفتاحين بقيم افتراضية.
- **الواجهة:** `frontend/src/api/traceContext.ts` يبني `traceparent` W3C
  (`00-<32hex>-<16hex>-01`) من Web Crypto، يضمن ألا يكون trace/span صفريًا، ويُحقن
  في اعتراض الطلب لكل نداء ما لم يمرر المستدعي قيمة صريحة.
- الخادم (ASP.NET Core instrumentation) يستخرج الترويسة تلقائيًا فيربط الطلب بالسلسلة.

## 2. الاختبارات والطفرات

- `ObservabilitySetupTests`: **16/16** (بروتوكول HTTP، ترويسات، بيئة، قيم غير صالحة،
  عدم تسريب القيمة).
- `client.test.ts` + `traceContext.test.ts`: **57/57** (الصيغة، التفرد، البايتات المحقونة،
  الصفر، الطول الخاطئ، عدم الطغيان على قيمة صريحة).
- `M1` (فرض `Grpc` دائمًا): **قُتلت** (اختبار HTTP فشل).
- `M2` (تعطيل حقن `traceparent`): **قُتلت** (اختبار الاعتراض فشل).

## 3. نقد ذاتي (المراجعة النقدية الأولى)

- `traceparent` يُولَّد لكل طلب (trace لكل نداء) لا trace واحد لكل جلسة/صفحة؛ هذا مقبول
  لربط طلب→معالج→SQL، لكنه لا يجمع عدة نداءات في trace واحد.
- لم يُختبر تصدير فعلي إلى جامع OTLP/HTTP ولا مصادقة حقيقية (بيئة خارجية).
- `OtlpHeaders` يدعم `key=value` مفصولة بفواصل فقط؛ لا يدعم `key="value,with,comma"`.

## 4. المراجعة المستقلة

… (تُملأ بعد تقرير المراجع المستقل).

## 4. المتبقي

- تصدير فعلي إلى جامع OTLP/HTTP ومصادقة حقيقية يحتاج بيئة staging (خارجي).
- `tracestate` وربط spans الواجهة بأب/أمتداد غير مطلوبين في W3C للمتصفح.
