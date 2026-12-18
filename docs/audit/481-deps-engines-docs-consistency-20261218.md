# 481 — اتساق `engines.node` وتوثيق الهجرات وفرز طلبات Dependabot

> **التاريخ:** 2026-12-18
> **الفرع:** `chore/deps-engines-and-docs-consistency` (الأساس `979b41c6`، تنفيذ `cf088cd4`).
> **النطاق:** `.github/workflows/ci.yml`، `docs/DEPLOYMENT_HANDOFF.md`، `frontend/package.json`،
> `frontend/package-lock.json` — بلا تغيير سلوكي في التطبيق، ولا عقود `API`/`DTO`، ولا هجرات جديدة.
> **المراجعة المستقلة:** جلسة منفصلة بلا تعديل ملفات؛ الحكم **`APPROVE WITH FOLLOW-UP`** وبنود
> المتابعة موثّقة في §6.

## 1) الخلفية والسبب الجذري

- بعد ترقية `jsdom` إلى `31.3.0` (`#504`) صار متطلبها الفعلي في `frontend/node_modules/jsdom/package.json`:
  `engines.node = "^22.22.2 || ^24.15.0 || >=26.0.0"`، بينما بقي `frontend/package.json` على
  `>=22` الأوسع (يسمح خطأً بـ`22.0–22.22.1` و`24.0–24.14.9` و`23.x` و`25.x`) وبقي تعليق `CI`
  يذكر `jsdom 30 + undici 8` و`Node ≥ 22`.
- `docs/DEPLOYMENT_HANDOFF.md` بقي على «14 هجرة» وآخرها `AddRestorationSourceFields` بعد أن أُضيفت
  `20261214092444_AddDocumentStatusHistory` وطُبّقت على البيئة الحية (15 هجرة، الدليل `478`).
- خمسة طلبات Dependabot كانت مفتوحة بلا فرز فني موثّق (`#208`، `#209`، `#211`، `#485`، `#486`).

## 2) التغيير المنفَّذ

1. **`frontend/package.json`:** `engines.node` = `"^22.22.2 || ^24.15.0 || >=26.0.0"` مطابقًا
   حرفيًا لـ`jsdom 31.3.0`.
2. **`frontend/package-lock.json`:** تحديث سطر `packages[""].engines.node` فقط (سطر واحد) ليبقى جذر
   القفل متسقًا مع `package.json`؛ **لا تغيير في أي إصدار اعتمادية** (`jsdom` في القفل `31.3.0`).
3. **`.github/workflows/ci.yml`:** تحديث تعليق مهمة `frontend` ليعكس `jsdom 31 + undici` والنطاق
   الدقيق `^22.22.2 || ^24.15.0 || >=26.0.0`؛ إبقاء `node-version: 24` كما هو.
4. **`docs/DEPLOYMENT_HANDOFF.md`:** السطر 52 ⇒ **15 هجرة** وآخرها `AddDocumentStatusHistory`،
   والسطر 122 ⇒ `__EFMigrationsHistory` = **15**. لم تُمس أي لقطة `docs/audit` مجمّدة ولا
   `docs/runbooks/release-window-pending-migrations.md`.
5. **فرز Dependabot:** إغلاق `#209` و`#211` بتعليق فني، وإبقاء `#208` و`#485` و`#486` مفتوحة
   بتعليقات توضّح أسباب الفشل/التأجيل (انظر §4).

## 3) القياسات والتحقق

| البند | الأمر/المصدر | النتيجة |
|---|---|---|
| متطلب `jsdom` الفعلي | قراءة `frontend/node_modules/jsdom/package.json` | `31.3.0` · `engines.node = ^22.22.2 \|\| ^24.15.0 \|\| >=26.0.0` |
| بيئة Node المحلية | `node -v` | `v24.18.1` |
| عقد القفل | `npm ci --dry-run --legacy-peer-deps` في `frontend` | خرج `0` |
| ترقية عرضية | `git diff 979b41c6..cf088cd4 -- frontend/package-lock.json` | سطر `engines.node` فقط |
| `oxlint` | `npx oxlint src scripts` | خرج `0` (تحذيرات قائمة فقط) |
| `tsc` | `npx tsc -b` | خرج `0` |
| `vitest` كامل | `npx vitest run` | `221` ملفًا / `2402` اختبارًا ناجحة (`237.26s`) |
| البناء | `npm run build` | ناجح (`vite v8.4.4`، 541 module) |
| الميزانية | `npm run budget` | `JS=98 · إجمالي=1896.5kB · أكبر=RichTextEditor 402.7kB · دخول=59.1kB` — ضمن الميزانية |
| اختبار الميزانية الذاتي | `npm run budget:self-test` | `11` حالة ناجحة |
| توليد أنواع `API` | `npm run generate:api` ثم `git diff --exit-code -- src/api/generated.ts` | خرج `0` |
| حارس `CSP` | `npm run guard` | `نظيف — 101 ملفًا` |
| الحراس (subhead, determinism, migration-watchlist, migration-safety, secrets, postgres-suite, dead-code, module-size, a11y, cancellable, merge-marker, use-effect-fetch, migration-concurrency, observability-config, backup-scripts, e2e-safety) | أوامر `CI` المكافئة | كلها خضراء؛ `migration-watchlist` = `15 هجرة`، `migration-safety` = `15 هجرة` |
| تدقيق الاعتماديات | `node scripts/dependency-audit.mjs --self-test` ثم الفعلي | `5` عيّنات ناجحة؛ `نظيف — لا High/Critical في 10 مشاريع` |
| تدقيق `npm` | `node scripts/npm-audit-guard.mjs --self-test` ثم الفعلي | `self-test` ناجح؛ `0 ثغرة معروفة` |
| عدد الهجرات الفعلي | عدّ ملفات `MigrationsPostgres` (بلا `Designer`/`ModelSnapshot`) | `15`، آخرها `20261214092444_AddDocumentStatusHistory.cs` |

**بوابات الخلفية:** لم تُشغَّل اختبارات .NET لأن التغيير لا يمس أي ملف خلفي/هجرة/عقد
(الملفات المتغيرة أربعة فقط: `ci.yml` + وثيقة + `package*.json`). حراس الخلفية/الهجرات ذات الصلة
شُغّلت وخضراء كما في الجدول.

## 4) فرز طلبات Dependabot

| الطلب | الإجراء | الحالة النهائية | الأساس الفني |
|---|---|---|---|
| `#209` `@types/node` 24.13.3 → 26.6.12 | إغلاق بتعليق | `CLOSED` | `CI` على `node-version: 24` و`engines.node` يطلب `^24.15.0`؛ `@types/node` يبقى 24.x (المثبّت `24.19.5`) حتى قرار ترقية runtime إلى Node 26 |
| `#211` مجموعة NuGet (17 حزمة، منها AngleSharp 1.11.0) | إغلاق كـ`superseded` | `CLOSED` | فشل `MSB3277` لتعارض `Microsoft.EntityFrameworkCore` 10.0.10/10.0.15؛ `#497` وما بعده غطّى الحزم على `master` (`AngleSharp 1.11.1`، EF Core 10.0.16، `Microsoft.AspNetCore.*` 10.0.16، `Microsoft.Extensions.*` 10.0.16 عدا `TimeProvider.Testing 9.10.0`، `Microsoft.NET.Test.Sdk 17.14.2`، OpenXml 3.5.1، HtmlSanitizer 9.2.1039، Swashbuckle 6.9.0، xunit 2.9.3) |
| `#208` TypeScript `~6.0.2` (المثبّت `6.0.3`) → `~7.0.2` | تعليق فقط | `OPEN` | فشل `frontend` في `openapi-typescript` (`createKeywordTypeNode` undefined) وفشل `guards` في `use-effect-fetch-guard.mjs:226` (`ts.ScriptTarget.Latest` undefined)؛ مؤجل حتى ترحيل السكربتات لواجهة TypeScript 7 |
| `#485` Microsoft.Extensions.Configuration.Abstractions 10.0.16 → 11.0.1 | تعليق فقط | `OPEN` | `CI` أخضر لكنها حزمة من خط `.NET 11` بينما المشروع على `.NET 10`؛ بانتظار قرار المالك بشأن `.NET 11` |
| `#486` Serilog.AspNetCore 10.0.0 → 11.0.1 | تعليق فقط | `OPEN` | يسحب `System.Text.Json 11.0.0` الحامل لـ`GHSA-jhxf-6qff-p2jg` و`GHSA-mr7c-36pq-2g89`، فيفشل `restore --locked-mode` بـ`NU1903` في مهام متعددة؛ بانتظار قرار `.NET 11` |

## 5) المراجعة المستقلة والطفرات

المراجع المستقل (جلسة منفصلة، قراءة فقط، نسخة الالتزام مستخرجة عبر `git archive` إلى مجلد مؤقت
خارج المستودع) تحقق من `979b41c6..cf088cd4`:

- **مثبت:** الملفات المتغيرة أربعة فقط، `git diff --check` نظيف، ولا هجرات/كود/لقطات مجمّدة،
  و`generated.ts` غير مُدرج و`logo.jpg` غير متتبَّع.
- **مثبت:** قيمة `engines.node` في `package.json` تطابق `jsdom@31.3.0` حرفيًا، والقفل متسق دون
  تغيير إصدارات الاعتماديات.
- **مثبت:** `DEPLOYMENT_HANDOFF.md` يطابق 15 هجرة وآخر ملف هو `AddDocumentStatusHistory`،
  و`migration-watchlist-guard` نظيف.
- **مثبت:** تعليق `ci.yml` لا يترك أثرًا لـ`jsdom 30` أو `Node ≥ 22`، و`node-version: 24` باقٍ.
- **مثبت:** حالات الطلبات الخمسة وتعليقاتها وأسباب فشل `CI` مطابقة لسجلات `gh`.

| الطفرة (في نسخة معزولة) | ما فُحص | قبل | بعد | الاستنتاج |
|---|---|---|---|---|
| `M1` إعادة `engines.node` إلى `>=22` في `package.json` | `npm ci --dry-run` + البحث عن حارس يقرأ `engines` | أخضر | `npm ci` خرج `0` ولا حارس يقرأ `engines` | **فجوة تغطية:** لا فحص محلي يكشف انحراف `engines` |
| `M1b` فحص معزول (خارج المستودع) يطابق `engines.node` مع `jsdom` | سكربت تحقق مؤقت | خرج `0` | خرج `1` (`FAIL`) | الفحص المطابق يكشف الطفرة، لكنه غير موجود في المستودع بعد |
| `M2` إعادة `DEPLOYMENT_HANDOFF.md` إلى `14` و`AddRestorationSourceFields` | `node scripts/migration-watchlist-guard.mjs` | خرج `0` | خرج `0` | **فجوة تغطية:** الحارس لا يقرأ ملف التسليم |

**الحكم النهائي للمراجع:** `APPROVE WITH FOLLOW-UP` (لا `BLOCK`) — التغيير نفسه صحيح ومحدود،
وفجوتا التغطية أعلاه غير حاجزتين لهذا التغيير.

## 6) بنود المتابعة الموثّقة (غير حاجزة)

1. **`481-F1` — تغطية `DEPLOYMENT_HANDOFF.md`:** توسيع `scripts/migration-watchlist-guard.mjs` أو
   إضافة فحص يتحقق آليًا من أن عدّ الهجرات وآخرها في `docs/DEPLOYMENT_HANDOFF.md` يطابقان ملفات
   `MigrationsPostgres` (الطفرة `M2` أثبتت أن الحارس الحالي لا يكشف الانحراف).
2. **`481-F2` — تغطية `engines.node`:** إضافة حارس/فحص خفيف يطابق `frontend/package.json`
   `engines.node` مع `engines.node` لـ`jsdom` المثبّت (والقفل)، لأن الطفرة `M1` أثبتت عدم وجود
   كاشف محلي حالي.

## 7) الهجرات

**لا هجرة جديدة.** لا تغيير على الخلفية أو قاعدة البيانات؛ سجل الهجرات يبقى `15` مطبّقة على
البيئة الحية ولا توجد هجرات معلّقة. لا يلزم تنفيذ أمر هجرة لنشر هذا التغيير.
