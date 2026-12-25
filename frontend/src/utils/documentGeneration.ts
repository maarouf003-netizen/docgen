/**
 * مفتاح تعطيل/تفعيل توليد مستندات Word.
 * القيمة الحالية مفعَّلة بقرار المالك (2026-12-25) لاختبار القوالب من الواجهة على بيئة Render
 * التجريبية، وهي مطابقة لمفتاح الخلفية `DocumentGeneration:Enabled=true` في `appsettings.json`.
 * عند التعطيل المؤقت تُعاد هنا وفي `appsettings.json` معًا.
 */
export const DOCUMENT_GENERATION_ENABLED: boolean = true;

export const DOCUMENT_GENERATION_DISABLED_MESSAGE =
  'الميزة معطلة حاليًا لحين توحيد النماذج المولدة';
