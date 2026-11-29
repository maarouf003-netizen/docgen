# دفعة خارطة المثالية الرابعة — ملخص الإغلاق — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-4` (فوق `master@fc5d958f`، بعد `#411`).
> **الالتزامات:** commit مستقل لكل بند (`P1-03d`، `P6-06e`، `P6-01g/1`، `P6-03e`)
> + التزام وثائق. **لا هجرة جديدة** (تبقى **10**).

## 1. البنود المغلقة

| البند | اللقطة | الحكم | الدليل الأساسي |
|---|---|---|---|
| `P1-03d` — ترحيل 43/43 `new PublicEntity` + قياس الوحدات | `355` | `APPROVE WITH FOLLOW-UP` | بناء 0 تحذير، 8/8 باني، وحدات 713+890 < 5 دقائق |
| `P6-06e` — `ManagerStatsDto` مولَّد وإلزامية مبالغ التنفيذ | `356` | `APPROVE` | `tsc` + 66/66 + طفرة إلزامية قاتلة |
| `P6-01g/1` — `UsersManagement` إلى `TanStack Query` | `357` | `APPROVE` | 14/14 + 3 طفرات قاتلة |
| `P6-03e` — `axe`/375px للنموذج والتفاصيل والبوابة | `358` | `APPROVE WITH FOLLOW-UP` | `playwright --list` 41 اختبارًا، والبذر جاهز؛ التنفيذ في `CI` |

## 2. البوابات (محليًا)

| البوابة | النتيجة |
|---|---|
| `dotnet build -warnaserror` | ✅ 0 تحذير/0 خطأ |
| `dotnet format --verify-no-changes` | ✅ نظيف |
| Architecture | ✅ 41/41 |
| `Application` وحدات (`Category=Unit`) | ✅ 713/713 في 4s (10.6s جدارية) |
| `Api` وحدات (`Category=Unit`) | ✅ 890/890 في 8s (13.6s جدارية) |
| `oxlint src scripts e2e` | ✅ نظيف |
| `tsc -b` | ✅ نظيف |
| `vitest run` | ✅ **2001/2001** (191 ملفًا) |
| `npm run build` | ✅ |
| `generate:api` + `git diff --exit-code` | ✅ لا انحراف |
| `npm run guard` + `npm run budget` | ✅ (`JS=93` · إجمالي 1797.7kB · أكبر 388.2kB · دخول 286.0kB) |
| حراس `guards` (subhead/determinism/dead-code/module-size/a11y/migration-watchlist/migration-safety/secrets/observability/postgres-suite) | ✅ كلها نظيفة |
| `backend-postgres` / `migration-guard` / `e2e` | ⏳ لا قاعدة محلية — تُحسم في `CI` |

## 3. المتبقي المعلن (لا يُدَّعى إغلاقه)

- `P6-01g`: بقية الشرائح (`ForumPage`/`BranchLawyers`/`ReviewDetail` وغيرها).
- `P6-06e`: `DocumentResponse` (قرار nullability) وأنواع بلا مخططات.
- `P6-03e`: تنفيذ `axe`/375 الفعلي على البوابة في `CI` (البذر جديد).
- `P1-03d`: زمن `Application` الكامل على `PostgreSQL` (فقط الوحدات مُقاسة محليًا).
- **لم تبدأ** (بحسب تعليمات الدفعة): `P3-04e`، `P3-05b`، `P3-08b`، `P4-02/03`
  (بقايا)، وكل ما يحتاج `staging`/قرار مالك: `P2-03`–`P2-08` المتبقي، `P3-06/07/09`،
  `P4-04`، `P5-01/02/04/05/06`، `P6-04/05`، `P7-04`، و`W3b`.

## 4. تنبيه النشر

**لا هجرات جديدة.** القائمة التراكمية تبقى 10، وآخرها
`20261128201441_W8b_DocumentsCreatedAtIdIndex` (معلّقة على الإنتاج). التطبيق المعتمد:

```powershell
dotnet ef database update --context DocGeneratorPostgresDbContext
```

**فقط** — لا `--context DocGeneratorDbContext`، ولا سكربت `--idempotent` لهجرة
`CONCURRENTLY`.
