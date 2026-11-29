# خمس مراحل من خارطة المثالية — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-5-phases` (فوق `master` بعد `W8b`).
> **الالتزامات:** `02323b9b`/`66e98041`/`980ada12`/`2330fd33`/`04671ff0` + إصلاحات
> المراجعات (`b9459bba`, `bf9a0399`, `942304f8`, `a127f99e`, `9f295043`,
> `452363a3`, `3bf4393c`, `cf27deb4`, `a75286ad`, `3e38a94b`, `0b06d84e`).

## 1. المراحل الخمس

| المرحلة | الالتزام | اللقطة | الحكم النهائي |
|---|---|---|---|
| `P1-03c` — `PublicEntityBuilder` حتمي + ترحيل 4 بذور | `02323b9b` + `b9459bba` | `349` | `APPROVE WITH FOLLOW-UP` (بعد إغلاق `BLOCK` توقيت المضيف) |
| `P6-01f` — `ReviewsList` إلى TanStack Query | `66e98041` + `bf9a0399` + `452363a3` + `a75286ad` | `350` | `APPROVE` |
| `P6-03d` — حارس صور `alt`/أبعاد في `a11y-guard` | `980ada12` + `942304f8` + `3e38a94b` | `351` | `APPROVE` (بعد إزالة تخطّي النص الصامت) |
| `P6-06d` — أنواع إحصاءات مولَّدة | `2330fd33` + `a127f99e` | `352` | `APPROVE WITH FOLLOW-UP` |
| `P5-01b` — OTLP/HTTP + ترويسات + `traceparent` | `04671ff0` + `cf27deb4` + `0b06d84e` | `353` | `APPROVE` (بعد إغلاق `BLOCK` مسارات HTTP) |

كل مرحلة مرّت بـ**مراجعتين نقديتين على الأقل**: نقد ذاتي + جلسة وكيل مستقلة (قراءة
فقط، وطفرات على نسخة أرشيفية)، وبعضها احتاج جولة ثالثة بعد إصلاحات. لا تعديل من
المراجع على شجرة العمل.

## 2. الحواجز التي أُغلقت

- `P1-03c`: تأكيد `CreatedAt(local) < local` كان يعتمد على توقيت المضيف ويسقط على UTC؛
  أُصلح إلى `local.ToUniversalTime()` + مسار UTC + توحيد `ReviewedAtUtc` + حارس `Version`.
- `P6-01f`: `error ? null` كان يُخفي آخر صفوف ناجحة عند فشل إعادة الجلب؛ `keepPreviousData`
  المطلق كان يعرض صفوف فرع سابق؛ أزرار الصفحات لم تُعطَّل أثناء الجلب. أُصلحت الثلاثة
  مع اختبارات تقتل طفراتها.
- `P6-03d`: محاولات تخطّي النص/القوالب أدخلت سلبيات كاذبة وتراجعًا تربيعيًا؛ أُزيلت
  وأُبقي الماسح البسيط (إيجابية كاذبة ظاهرة موثّقة بدل تعطيل صامت).
- `P5-01b`: `http/protobuf` كان يرسل الإشارتين إلى `POST /` بدل `/v1/traces` و`/v1/metrics`؛
  أُصلح بمسارات لكل إشارة + منع تكرار المسار + تفريغ مفتاح appsettings ليعمل متغيّر البيئة.

## 3. البوابات (محليًا)

| البوابة | النتيجة |
|---|---|
| backend | ✅ build 0 تحذير، `format --verify-no-changes`، Architecture 41/41 |
| Application | ✅ 2624/2625؛ الفشل الوحيد اهتزاز `OptimisticConcurrencyTests.DocumentIntervention` في `Dispose` (Npgsql timeout تحت حمل متزامن) و**ينجح 23/23 منفردًا**؛ أعيد كاملًا بعد ذلك فمرّ 2624 وبقي الاهتزاز نفسه مرة واحدة فقط |
| Api | ✅ 1624/1624 غير تسلسلي + 5/5 تسلسلي |
| frontend | ✅ `oxlint`/`tsc`، `vitest` **1996/1996** (190 ملفًا)، `build`، `generate:api` بلا انحراف، `guard`، `budget` |
| guards | ✅ subhead/determinism/migration-watchlist/migration-safety/secrets/postgres-suite/dead-code/module-size/a11y (46 حالة)/observability/backup |
| audit | ✅ dependency-audit 0 High/Critical، npm-audit 0 |
| migration-guard | ✅ `No changes…`، لا `datetime2`، history 10/10/0 |

**لا هجرات جديدة في هذا الـPR** (هجرة `W8b` دُمجت في `#410`).

## 4. المتبقي المعلن

- `P1-03c`: 43 موضع `new PublicEntity` آخر، `GroupId/CreatedById` الافتراضيان، وزمن
  `Application` < 5 دقائق.
- `P6-01f`: إبطال `['review-letters','list']` بعد `mark-replies-seen` في `ReviewDetail`.
- `P6-03d`: `<img` داخل نص (إيجابية كاذبة ظاهرة)، القوالب المتشعّبة (سلبية كاذبة قديمة)،
  `<IMG>` بالأحرف الكبيرة، ووسم غير مغلق.
- `P6-06d`: `BranchSummaryDto` بلا مستهلك، وإحالة `ManagerStatsDto` وإلزامية حقلي مبالغه.
- `P5-01b`: اختبار ربط يثبت وصول المسارين إلى المُصدِّرين (طفرة الربط ما زالت حيّة)،
  وتصدير فعلي إلى جامع OTLP/HTTP على staging.
- اهتزاز `OptimisticConcurrencyTests.DocumentIntervention` في `Dispose` تحت الحمل:
  دين اختبارات قائم، يُعاد منفردًا ولا يُنسب إلى هذه المراحل.
