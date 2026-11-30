# تقرير إغلاق خارطة المثالية — الدفعات 16–18 — 2026-11-30

> **الفرع الحي:** `master` (بعد `#424` و`#425`، وهذا التقرير يدخل مع `#426`).
> **النطاق:** إكمال `P6-01g` (من `useCancellableRequest`/`useEffect` إلى `TanStack Query`)
> والأداء والحراسة.
> **لا هجرة جديدة:** المجموع يبقى **10**، ولا تغيير `API`/`DTO` ولا سلوك خلفي.

## 1. جدول الدفعات

| الدفعة | البند | PR | الدمج (squash) | البنود المغلقة | اختبارات قبل → بعد | طفرات قاتلة* | المراجعة النقدية | المراجعة المستقلة |
|---|---|---|---|---|---|---|---|---|
| 16 | `P6-01g/17` | **#424** | `af68720e` | `useAlertsFeed` (infinite/keyset) + `useUnreadAlertCount` + `useBadgeCount` | 2120 → **2127** | 17 | `412` (`BLOCK`) → أُغلق | `413` (`APPROVE WITH FOLLOW-UP`) → أُغلق |
| 17 | `P6-01g/18` | **#425** | `8725932e` | كل نوافذ الأفعال + `useBranchesManagement` + `useDocumentsList` + حذف الخطّاف | 2127 → **2129** | 16 | `416` (`APPROVE WITH FOLLOW-UP`) → `418` | `417` → `418` |
| 18 | `P6-01g/19` | **#426** | هذا الالتزام | ميزانية الأداء + حارسا الإبطال/الخطّاف + حارس آثار الدمج + إغلاق `P6-01g` | 2129 → **2135** | ≥14 | `420` (`BLOCK`) → `422` | `421` (`BLOCK`) → `421b` → `422` |

\* الأعداد كما سجّلتها الملاحق نفسها (لا تقديرات): 17 في `411`/`412`/`413`/`414`،
و16 في `416`/`417`/`418`، و14+ في `420`/`421` وملحق `422`. الطفرات الناجية
مبرَّرة وموثّقة (مثل بوابة امتلاء مكررة دفاعيًا، وادعاء تغطية صُحّح).

**الحزمة النهائية: 2135 اختبارًا في 199 ملفًا — كلها خضراء.**

## 2. ما تحقّق (الجوهر)

- **مفاتيح تحمل الهوية والفلاتر**: تغذية تنبيهات `['alerts','feed',scope,archived]`
  بمؤشر في `pageParam`، عدّاد `['alerts','unread-count','user']`، تفاصيل/مستلمو/
  إنابة `['alerts',...]`، محامو الفرع `['users','lawyers','branch']`، فروع
  `['branches']`، قوائم `['documents','list',listKey]` و`['correspondence','list',...]`،
  ودوائر `['execution-circuits','mine']`.
- **لا فقدان بيانات ولا صفر كاذب**: فشل إعادة الجلب يُبقي آخر بيانات ناجحة مع تنبيه
  غير حاجب، وفشل مفتاح جديد في قائمة الملفات يستعين بمرآة آخر صفحة ناجحة، والفراغ
  محجوب عند الخطأ.
- **أفعال**: `useMutation` + إبطال بادئة دقيق (`['documents','detail']`،
  `['appeals','detail']`) مع اختبارات إثبات الإبطال بالمعرّف النصي (`useParams`).
- **الأداء**: `LCP≈464ms · CLS=0 · INP≤16ms` مقابل 2500/0.1/200، وحزمة 1819.4kB،
  وبوابة `perf` تفشل عند فقد القياس (لا نجاح مفتوح).
- **a11y**: رُفض `content-visibility` بعد قياس شجرة الوصولية (200 صف: 400→42 عقدة)،
  فالقوائم تبقى كاملة في DOM/AX.
- **الحراسة**: `cancellable-guard` يمنع عودة الخطّاف المهجور، `merge-marker-guard`
  يمنع آثار تعارض الدمج، وكلاهما مع self-test في `CI/guards`.

## 3. البوابات

محليًا عند كل دفعة: `oxlint src scripts e2e` · `tsc -b` · `vitest` (كاملة) · `build` ·
`guard` · `budget` · `a11y-guard` · `module-size-guard` · `cancellable-guard` ·
`merge-marker-guard` · `perf` — خضراء.
وعلى GitHub: `backend` · `frontend` · `guards` · `audit` · `backend-postgres` ·
`migration-guard` · `e2e` · `CodeQL` · `dependency review` — خضراء لـ`#424`/`#425`،
ويعاد تشغيلها لـ`#426` قبل الدمج.

## 4. المتبقي القابل للتنفيذ

- **`P6-01g/20`**: نقل الجلب اليدوي المتبقي في صفحات/نوافذ (`CircuitPickerModal`،
  `BaseNumbersModal`، `AppealRotationModal`، `DelegationFormModal`،
  `PendingRegistrationsPage`…) إلى `TanStack Query` — خارج نطاق إغلاق `P6-01g`.
- `P6-06e` (`DocumentResponse` nullability).
- مراقبة أداء دورية (`npm run perf`) وربط ميزانية `LCP/INP/CLS` ببيئة `staging`.
- موجات `docs/REVIEW_DEBT.md` حسب الأولوية (بيانات/أموال/صلاحيات أولًا).

## 5. المتبقي المعطّل (لم يُلمس)

`P2-03` بقايا، `P3-01+`، `P5-01/02/04/05/06`، `P7-04` — تنتظر قرار المالك/`staging`.

## 6. الهجرات والنشر

- **عدد الهجرات ما زال 10**؛ لا هجرة في الدفعات 16–18 (الفرق كله `frontend/` + `docs/`
  + `.github`).
- عند النشر، المسار المعتمد **فقط**:
  `dotnet ef database update --context DocGeneratorPostgresDbContext`
- **لا** تُشغّل `--context DocGeneratorDbContext` (لا هجرات له)، و**لا** تُطبّق سكربت
  `--idempotent` لهجرة `W8b` (`CONCURRENTLY` خارج معاملة الهجرة).
