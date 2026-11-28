# `P1-03c` — `PublicEntityBuilder` الحتمي — 2026-11-29

> **لقطة مؤرخة** — **الأساس:** `3b38ea06`. **الالتزامان:** `02323b9b` + إصلاح `b9459bba`.

## 1. التغيير

- `backend/tests/DocGenerator.TestSupport/Builders/PublicEntityBuilder.cs`: builder حتمي
  (تاريخ إنشاء ثابت `2020-01-01 UTC`، `GroupId=1`، `Governorate=دمشق`،
  `BranchName=الجهة الأم`، `CitationFormula=AddToJob`، `Status=Final`، `CreatedById=1`،
  `IsActive=true`، `NeedsReview=false`) مع `With…` صريحة و`CreatedAt` يوحّد `Local/Unspecified`.
- `PublicEntityBuilderTests.cs`: 5 حالات (الافتراضيات، التعديلات، تحويل التاريخ، توحيد
  `ReviewedAtUtc`، ورفض `Version` السالب).
- ترحيل 4 بذور `new PublicEntity` في `PublicEntityServiceTests` إلى الباني؛ لم تتغير
  قيم `GroupId/Governorate/BranchName/Status/CreatedById`.

## 2. الاختبارات والطفرات

- `PublicEntityBuilderTests` + `PublicEntityServiceTests`: **233/233** على Postgres
  (بعد إضافة حالتَي `ReviewedAtUtc` و`WithVersion`).
- `M1` (`CreatedAt = DateTime.UtcNow`): **قُتلت** (`Defaults_AreDeterministic` فشل).
- `M2` (`WithGovernorate` يتجاهل الوسيط): **قُتلت** (`WithMethods_ApplyExplicitValues` فشل).
- `M3` (إلغاء تحويل `Local`): **قُتلت** (حالتا `CreatedAt`/`ReviewedAt` فشلتا).
- `M4` (عتبة `WithVersion`): **قُتلت**.
- `M5` (`Utc => AddTicks(1)`): **قُتلت** (مسار UTC).

## 3. نقد ذاتي (المراجعة النقدية الأولى)

- `GroupId=1`/`CreatedById=1` الافتراضيان قد يخفيان اختبارًا يحتاج مجموعة/مستخدمًا
  صريحين؛ الاختبارات المرحّلة كانت تنشئ المجموعة فعليًا، والباني لا يضبط navigation.
- الترحيل جزئي (4 من 47)؛ لا يُعلن `P1-03` مغلقًا.

## 4. المراجعة المستقلة

**`BLOCK` أولي:** تأكيد `CreatedAt(local) < local` يعتمد على إزاحة توقيت المضيف ويسقط
على عدّاء UTC. أُصلح إلى `Assert.Equal(local.ToUniversalTime(), …)`، وأُضيف مسار UTC،
وتوحيد `ReviewedAtUtc` عبر نفس `ToUtc`، ورفض `WithVersion` السالب مبكرًا. بعد الإصلاح:
`PublicEntityBuilderTests` **5/5**.
**متبقٍ معلن:** `GroupId/CreatedById` الافتراضيان (نمط `DocumentBuilder` المقبول) واختبار
«عدم الحجب» في سياق بلا مجموعة/مستخدم؛ و`name` غير المستخدم في `SeedConflictEntryAsync`
(سابق).

**الجولة الثانية:** `APPROVE WITH FOLLOW-UP` — الإصلاحات مؤكدة بطفرات مقتولة (تحويل
`Local`، `ReviewedAtUtc`، عتبة `Version`، ومسار UTC)، وبقي تعزيز تأكيد `Kind` في
مساري `Utc`/`ReviewedAt` (نُفّذ)؛ `GroupId/CreatedById` الافتراضيان واختبار «عدم الحجب»
يبقيان متابعة معلنة.

## 5. المتبقي

- 43 موضع `new PublicEntity` في أصناف أخرى؛ تُرحَّل على شرائح مع الحفاظ على أي
  `Group` navigation/حقول لا يغطيها الباني بعد.
- `P1-03` كاملًا (زمن `Application` < 5 دقائق) لم يُغلق بهذه الشريحة.
