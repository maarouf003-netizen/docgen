# مراجعة مستقلة — إصلاح عرض طرف «الجهة العامة منفذ عليها» — 2026-11-30

> **الفرع:** `fix/executed-side-title` · **الرأس:** `8f65e5fd` (مؤكَّد بـ `git rev-parse HEAD`) ·
> **الأساس:** `4136ad24` · **المراجع:** جلسة فرعية مستقلة (لم تعدّل الكود، ولم تنفّذ `commit`/`push`).
> **النطاق المراجَع:** `git diff 4136ad24..HEAD` (7 ملفات: 6 في `frontend/` + `docs/audit/441-…`).

## الحكم: **APPROVE WITH FOLLOW-UP**

الإصلاح صحيح ومتسق مع الصفة، والطفرتان مقترنتان، والبوابات الخضراء أُعيد إنتاجها. المتبقي
بندان تنسيقيان/تسمية اختبار منخطران لا يبرران `BLOCK`.

## 1. ادعاءات موسومة

| # | الادعاء | الوسم | الدليل |
|---|---|---|---|
| C1 | `executedFullName` يرتّب: جهة `nature=public` ← أي جهة ← شخص طبيعي ← طالب | **مثبت** | `documentDisplay.ts:20-25` (قراءة) + `documentDisplay.test.ts:60-78` (تشغيل) |
| C2 | عند غياب جهة عامة صريحة يُستخدم `entities[0]` (قد تكون `legal`) قبل الشخص | **مثبت** | `?? entities[0]` في الموضعين، واختبار «حتى لو تأخر ترتيبها» يمر |
| C3 | غلاف `fullName(d)` يمرّر الصفات التنفيذية إلى `executedFullName` وإلا اسم المقترض | **تحليل ثابت** | `documentDisplay.ts:37-40` |
| C4 | تغيير ترتيب `executedFullName` ينتقل إلى القوائم الأرشيفية (`ExecutedDocuments`/`DeletedDocuments`/`StruckOffDocuments`/`ReferredToStartDocuments` عبر `displayName: fullName`) ولا يكسرها | **مثبت** | قراءة `displayName: fullName` + تشغيل 5 ملفات اختبار = **56/56** |
| C5 | `executedTitle(doc)` الافتراضي = جهة ← شخص ← طالب ← الصفة، و`preferApplicant=true` = طالب ← جهة ← شخص ← الصفة | **مثبت** | `viewFormat.ts:299-309` + `executedTitle.test.ts` (4/4) |
| C6 | `DocumentViewHeader` يمرّر `true`، و`PortalFileDetail:209` يستخدم الافتراضي | **مثبت** | `DocumentViewHeader.tsx:132` و`PortalFileDetail.tsx:209` (قراءة) |
| C7 | انتقال عنوان البوابة من «شخص» إلى «جهة» مقصود ومتسق: `PortalFileDetail` يعرّف `isExecuted = isExecutedLike(...)`، و`executedPublicEntities` هي طرف المنفَّذ عليه، فتسمية الملف بالجهة تطابق الصفة | **تحليل ثابت** | `PortalFileDetail.tsx:202-209`، `documentDisplay.ts:29-31` |
| C8 | لا تغيير خلفي/`DTO`/هجرة | **مثبت** | `git diff --name-only 4136ad24..HEAD` = 7 ملفات، كلها `frontend/` + وثيقة 441 |
| C9 | لا أسرار في الفرق | **مثبت** | `git diff` مُصفّى بـ `password|secret|token|api_key|PRIVATE` = لا نتائج |
| C10 | لا تعديل متبقٍ من المراجعة | **مثبت** | `git status --short` فارغ بعد الاسترجاع |

## 2. نتائج التشغيل (من `frontend/`)

| الأمر | النتيجة |
|---|---|
| `npx tsc -b` | **نظيف** (لا مخرجات، قبل الطفرات وبعد الاسترجاع) |
| `npx oxlint src scripts e2e` | **نظيف** |
| `npx vitest run src/utils/documentDisplay.test.ts src/components/view/executedTitle.test.ts src/pages/DocumentsList.test.tsx src/pages/PortalFileDetail.test.tsx` | **149/149** = 34 (`documentDisplay` 30 + `executedTitle` 4) + 115 (`DocumentsList` + `PortalFileDetail`) — مطابق للمستهدف |
| `npx vitest run src/pages/DocumentView.test.tsx` (تحقّق إضافي لمسار العنوان) | **79/79** |
| `npx vitest run` لملفات الأرشيف الخمسة | **56/56** |

## 3. الطفرات (أُعيد إنتاجها فعليًا ثم استُرجعت)

- **`M-1`** — في `documentDisplay.ts` استُبدل `return entity || personName || …` بـ
  `return personName || entity || …` ⇒ تشغيل `documentDisplay.test.ts` + `DocumentsList.test.tsx`:
  **1 فشل / 123**، الفاشل هو «يفضل الجهة العامة على الشخص الطبيعي…» عند السطر 66
  (`expected 'سامر حسن علي' to be 'المصرف العقاري'`). **قُتلت**. ثم
  `git checkout -- frontend/src/utils/documentDisplay.ts` و`tsc -b` نظيف.
- **`M-2`** — في `viewFormat.ts` حُذف فرع `if (preferApplicant) return applicant || …` ⇒ تشغيل
  `executedTitle.test.ts` + `viewFormat.test.ts`: **1 فشل / 34**، الفاشل هو
  «يعرض طالب التنفيذ أولًا في عنوان التفاصيل الداخلية» عند السطر 30
  (`expected 'المصرف العقاري' to be 'أحمد خالد الخطيب'`). **قُتلت**. ثم استُعيد الملف، وأُعيد
  تشغيل الحزمة المستهدفة = **149/149**، و`tsc -b` نظيف، و`git status` فارغ.

## 4. المتبقي (FOLLOW-UP — غير حاجب)

- **F-1 (تنسيقي):** `viewFormat.test.ts:26` دُمج `describe(...)` و`it(...)` في سطر واحد بلا
  علاقة بالإصلاح (انحراف تنسيقي عرضي). لا بوابة تنسيق في `CI` تلتقطه، لكن يُستحسن استرجاعه
  لإبقاء الفرق مركّزًا على السلوك.
- **F-2 (تسمية):** اسم اختبار `documentDisplay.test.ts:51` ما زال «يفضل الشخص الطبيعي ثم الجهة
  ثم طالب التنفيذ» بينما السلوك صار جهة-أولًا؛ يُحدَّث الاسم ليطابق العقد الجديد.
- **F-3 (تغطية معلوماتية):** لا اختبار تكامل لـ`PortalFileDetail` بحالة `generalEntitySide`
  تنفيذية؛ مسار الافتراضي مغطى وحدةً في `executedTitle.test.ts`، والاستدعاء بلا `true` مثبت
  قراءةً فقط. إضافة اختبار بوابة تنفيذي اختياري لا يحجب الدمج.
- **F-4 (حدّي):** صف جهة `public` بـ`entityName` فارغ سيحجب جهة مسماة لاحقة (لأن `.find(public)`
  يعيده ثم `entity=''` فيُهبط إلى الشخص). التحقق النموذجي يمنع الصف الفارغ عمليًا؛ لم يُلاحَظ
  في البيانات/الاختبارات، ويُترك للمراقبة.

## 5. الخلاصة

- العقود الثلاثة (عمود «المنفذ عليه»، عنوان التفاصيل الداخلية، عنوان البوابة) تطابق ما وثّقه
  `441` وتطابق دلالة الصفة؛ لا كسر لاستخدامات `fullName` الأخرى (اختبارات الأرشيف و`DocumentView`
  خضراء).
- لا تغيير خلفي/هجرة/أسرار، ولا أثر من الطفرات في شجرة العمل.
