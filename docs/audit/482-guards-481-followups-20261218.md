# 482 — إغلاق متابعتي `481-F1` و`481-F2`: حراسة `DEPLOYMENT_HANDOFF` و`engines.node`

> **التاريخ:** 2026-12-18
> **الفرع:** `fix/481-guard-followups` (الأساس `d7fdb401`؛ التنفيذ `5189da46` ثم إغلاق فجوات التغطية `4ecf32ff`).
> **النطاق:** `.github/workflows/ci.yml`، `scripts/migration-watchlist-guard.mjs`،
> `scripts/node-engines-guard.mjs` — بلا تغيير سلوكي في التطبيق، ولا عقود `API`/`DTO`، ولا هجرات جديدة.
> **المراجعة المستقلة:** جلسة منفصلة بلا تعديل ملفات؛ الجولة الأولى **`APPROVE WITH FOLLOW-UP`**
> (فجوات تغطية ذاتية)، ثم بعد الإصلاح في `4ecf32ff`: **`APPROVE`**.

## 1) الخلفية والهدف

في `481` (المتابعتان الموثّقتان في `docs/audit/481-deps-engines-docs-consistency-20261218.md §6`):

- **`481-F1`:** أثبتت الطفرة `M2` أن `scripts/migration-watchlist-guard.mjs` لا يقرأ
  `docs/DEPLOYMENT_HANDOFF.md`؛ إرجاعه إلى `14 / AddRestorationSourceFields` بقي أخضر.
- **`481-F2`:** أثبتت الطفرة `M1` عدم وجود أي فحص محلي يطابق `frontend/package.json`
  `engines.node` مع متطلب `jsdom 31.3.0` الفعلي.

هذا التغيير يغلق البندين ويضيف اختبارات ذاتية وربط `CI` يمنعان عودتهما.

## 2) التغيير المنفَّذ

1. **`scripts/migration-watchlist-guard.mjs` (`481-F1`):**
   - يتحقق الآن، بالإضافة إلى تسجيل كل هجرة في `RUN_GUIDE.md §9` و`AGENTS.md`، من أن
     `docs/DEPLOYMENT_HANDOFF.md` يعلن العدد الفعلي للهجرات وآخر هجرة في:
     - سطر «المتوقع: **N هجرة** ... (آخرها `Name`)».
     - بند القبول «`[ ] __EFMigrationsHistory = **N**`».
   - أُضيف `--self-test` بـ **`13` حالة**: `5` لملف التسليم، `5` لمنطق بنود القائمتين
     (نقص بند، نص حر لا يُحتسب، قسم مفقود)، و`3` فحوص `CLI` عبر `--root <temp>` تختبر الربط
     الفعلي في `runGuard` (ملفات صحيحة تمرّ، انحراف التسليم يفشل، نقص هجرة من `RUN_GUIDE` يفشل).
   - أُضيف خيار `--root <path>` لتشغيل الحارس على جذر بديل (يُستخدم في الاختبار الذاتي فقط).
2. **`scripts/node-engines-guard.mjs` (`481-F2` — جديد):**
   - يطابق `frontend/package.json` `engines.node` مع:
     - جذر `frontend/package-lock.json` (`packages[""].engines.node`).
     - مدخل `node_modules/jsdom` في القفل (`engines.node`).
     - `frontend/node_modules/jsdom/package.json` المثبّت عند توفّره (يُثبَّت في `CI` قبل الحارس).
   - `--self-test` بـ **`19` حالة**: `15` للتحقق (بما فيها الحقول المفقودة/الفراغية في
     `package.json` وجذر القفل ومدخل `jsdom` والمثبّت، وحالة غياب `node_modules` السليمة) و`4` فحوص
     `CLI` عبر `--root <temp>` تغطي ربط `runGuard` (ملفات صحيحة، انحراف `package.json`، انحراف جذر
     القفل، انحراف المثبّت).
   - يستخدم `jsdomLock?.engines?.node` فلا ينهار بـ`TypeError` عند غياب المدخل أو حقوله.
3. **`.github/workflows/ci.yml` (وظيفة `guards` فقط):**
   - بعد `npm ci --prefix frontend --legacy-peer-deps`: خطوتا `Self-test Node engines guard`
     و`Node engines guard`.
   - قبل `Migration watchlist guard`: خطوة `Self-test migration watchlist guard`.
   - `node-version: 24` وبقية وظائف `CI` دون تغيير.

## 3) القياسات والتحقق المحلي

| البند | الأمر/المصدر | النتيجة |
|---|---|---|
| اختبار حارس قائمة الهجرات الذاتي | `node scripts/migration-watchlist-guard.mjs --self-test` | خرج `0` — `13` حالة ناجحة |
| حارس قائمة الهجرات الفعلي | `node scripts/migration-watchlist-guard.mjs` | خرج `0` — `15 هجرة` مسجّلة، و`docs/DEPLOYMENT_HANDOFF.md` مطابق (`15`، آخرها `AddDocumentStatusHistory`) |
| اختبار حارس `engines.node` الذاتي | `node scripts/node-engines-guard.mjs --self-test` | خرج `0` — `19` حالة ناجحة |
| حارس `engines.node` الفعلي | `node scripts/node-engines-guard.mjs` | خرج `0` — `engines.node="^22.22.2 \|\| ^24.15.0 \|\| >=26.0.0"` يطابق `jsdom 31.3.0` والقفل والمثبّت |
| حراس المشروع (subhead, determinism, migration-safety, secrets, postgres-suite, dead-code, module-size, a11y, cancellable, merge-marker, use-effect-fetch, migration-concurrency, observability-config, backup-scripts, e2e-safety) | الأوامر المكافئة لـ`CI` + اختباراتها الذاتية | كلها خضراء |
| تدقيق الاعتماديات | `dependency-audit.mjs --self-test` والفعلي + `npm-audit-guard.mjs --self-test` والفعلي | نظيف — لا `High`/`Critical` في `10` مشاريع؛ `0` ثغرة npm |
| `oxlint` | `npx oxlint src scripts` (الواجهة) | خرج `0` (تحذيرات قائمة فقط) |
| `tsc` | `npx tsc -b` | خرج `0` |
| `vitest` كامل | `npx vitest run` | `221` ملفًا / `2402` اختبارًا ناجحة (`437.52s`) |
| البناء | `npm run build` | ناجح (`vite v8.4.4`, 541 module) |
| الميزانية | `npm run budget` | `JS=98 · إجمالي=1896.5kB · أكبر=RichTextEditor 402.7kB · دخول=59.1kB` — ضمن الميزانية |
| اختبار الميزانية الذاتي | `npm run budget:self-test` | `11` حالة ناجحة |
| توليد أنواع `API` | `npm run generate:api` ثم `git diff --exit-code -- src/api/generated.ts` | خرج `0` |
| حارس `CSP` | `npm run guard` | `نظيف — 101 ملفًا` |
| سلامة الفرق | `git diff --check` | خرج `0` |

**بوابات الخلفية:** لم تُشغَّل اختبارات .NET محليًا لأن التغيير لا يمس أي ملف خلفي/هجرة/عقد؛
تغيير `CI` محصور في وظيفة `guards`.

## 4) الطفرات والمراجعة المستقلة

المراجع المستقل (جلسة منفصلة، قراءة فقط، نسخ `git archive` مؤقتة خارج المستودع) أجرى الطفرات:

| الطفرة (في نسخة معزولة) | النتيجة الفعلية | الوسم |
|---|---|---|
| `M1` إرجاع `docs/DEPLOYMENT_HANDOFF.md` إلى `14` و`AddRestorationSourceFields` في الموضعين | `migration-watchlist-guard`: `exit 1` بثلاث رسائل (العدد `14` ≠ `15`، آخر هجرة، بند القبول) | **مثبت** |
| `M2` إرجاع `engines.node` إلى `>=22` في `package.json` فقط / في `package.json` وجذر القفل / إفساد القفل أو المثبّت | `node-engines-guard`: `exit 1` في كل الحالات مع بيان مصدر الانحراف | **مثبت** |
| `M3` حذف بند القبول من التسليم، تغيير آخر هجرة فقط، حذف بند هجرة من `RUN_GUIDE` أو `AGENTS` | `migration-watchlist-guard`: `exit 1` برسائل تسمّي الملف/الهجرة الناقصة | **مثبت** |

**الجولة الأولى:** الحكم `APPROVE WITH FOLLOW-UP` — فجوات تغطية ذاتية (الحقول المفقودة/الفراغية
وربط `runGuard`). عولجت في `4ecf32ff` بإضافة الحالات وفحوص `CLI` عبر `--root`.

**الجولة الثانية (`4ecf32ff`):** أُعيدت الطفرات على الفجوات السابقة (تعطيل فحص البنود، إزالة
استدعاء `validateDeploymentHandoff` من `runGuard`، تجاهل `problems`، فرض `installed = null`،
السماح بغياب/فراغ الحقول) فصارت كلها تُفشل `--self-test` بـ`exit 1`. الحكم النهائي: **`APPROVE`**
بلا ملاحظات حاجزة.

## 5) الهجرات

**لا هجرة جديدة.** لا تغيير على الخلفية أو قاعدة البيانات؛ عدد الهجرات المطبّقة على البيئة الحية
يبقى `15` وآخرها `AddDocumentStatusHistory`. لا يلزم تنفيذ `dotnet ef database update` لهذا التغيير.
