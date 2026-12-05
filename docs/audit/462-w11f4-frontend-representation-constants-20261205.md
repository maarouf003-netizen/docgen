# `462` — `W11-F4` (واجهة): مصدر واحد لصفات التمثيل — 2026-12-05

> **الفرع:** `refactor/w11f4-frontend-representation-constants` · **الأساس:** `origin/master` = `f4d9c9ba`.
> **الملفات:** `frontend/src/components/form/representationTypes.ts` (جديد)،
> `documentFormConstants.ts`، `ExecutedApplicantSection.tsx`، `ExecutedNaturalPersonSection.tsx`،
> `appeal/appealOptions.ts`، `view/PartiesCard.tsx`، `view/viewFormat.ts`، اختبار جديد،
> `docs/REVIEW_DEBT.md`، وهذا الملحق.
> **لا تغيير سلوك، لا `API`/`DTO`، لا هجرة.**

## 1. المشكلة

الواجهة كررت نصوص الصفات («أصالة»/«إضافة لتركة»/«أصالة وإضافة») في قوائم النموذج، وشرط
`appealOptions`، و`PartiesCard`، و`viewFormat`، وفي حارس `W11-F2`. التكرار يسمح بانحراف بين
الواجهة والخلفية (أصل عيب `W11-F2`).

## 2. الإصلاح

`representationTypes.ts`:

```ts
export const RepresentationType = { Original, EstateOnly, OriginalAndEstate } as const;
export const REPRESENTATION_TYPES = [...] as const;
export function isEstateRepresentation(value): boolean;
export function isOriginalRepresentation(value): boolean; // غير المعروف/الفارغ ⇒ أصالة
```

واستُبدلت المقارنات الحرفية في الملفات أعلاه؛ القوائم في `documentFormConstants` تُبنى من
الثوابت. لا تغيير في القيم أو السلوك.

## 3. الحارس

`representationTypes.test.ts`:

- يثبّت كائن الثوابت والمصفوفة حرفيًا (كشف أي تغيير صامت).
- `isEstateRepresentation` للصفتين فقط، و`false` لـ«أصالة»/فارغ/`null`/قيمة قديمة.
- `isOriginalRepresentation` يطبّع الفارغ/غير المعروف إلى «أصالة».

## 4. الأدلة (تشغيل فعلي)

| الفحص | النتيجة |
|---|---|
| اختبارات الوحدة (3 ملفات) | **40/40 ناجحة** |
| `npx tsc -b` · `npx oxlint src scripts` | نظيفان |
| `npx vitest run` (كامل) | **204 ملفًا / 2171 اختبارًا ناجحًا** |
| `npm run build` | ناجح (`✓ built in 1.34s`) |

## 5. الحدود

- لا يمسّ أنواع OpenAPI المولَّدة ولا قيم `REPRESENTATION_TYPES` المخزَّنة.
- أي نص عربي يُعرض للمستخدم (مثل «إضافة لتركة المتوفى …») يبقى كما هو؛ التغيير في المقارنات فقط.
- **لا هجرة ولا تغيير عقد.**
