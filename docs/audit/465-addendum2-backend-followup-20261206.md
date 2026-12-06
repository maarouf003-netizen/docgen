# 465 — ملحق 2: إغلاق متابعة المراجعة المستقلة (الخلفية) + تصحيحات صياغة (2026-12-06)

> **المرجع:** `docs/audit/465-public-entity-restoration-20261206.md` (مجمّدة) و
> `docs/audit/465-addendum1-independent-reviews-20261206.md`.
> **الحالة:** المراجعة المستقلة للخلفية أعادت `APPROVE WITH FOLLOW-UP` على `30911912`؛ أُغلق بند
> المتابعة أدناه بالكود لا بالوعد، والمراجعة المستقلة للواجهة في جولتها الثانية عند كتابة هذا الملحق.
> لا أسرار.

## 1) بند المتابعة (كان شرطًا يمنع الدمج إن لم يُوثَّق)

**«لا اختبار لفلتر البوابة (`PortalRepository`) ولا لتماثل التصدير»** — أُغلق بإضافة:
- `RestorationFilterPostgresTests.Portal_Scoped_List_Count_And_Export_Filter_By_Restoration`:
  زرع جهة عامة نهائية نشطة + ملفَّين (ترميم/طالبة) مرتبطين بها عبر `ApplicantPublicEntities`،
  ثم:
  - `SearchScopedAsync(..., generalEntitySide: "restoration")` → الترميم فقط (العدّ = 1)؛
  - `CountScopedAsync(..., "restoration")` → 1؛
  - `ExportScopedAsync(..., "restoration")` → صف واحد هو ملف الترميم (تماثل التصدير)؛
  - القيمة غير الصالحة → `ArgumentException` (400 عبر المعالج العام).

**ملاحظة إضافية (منخفضة):** لا اختبار يمسك استبدال **موضع الاستدعاء** في `DocumentStatusCommands`
بمجموعة التدخل. أُغلق بـ`DocumentsRestorationIntegrationTests.Status_Transition_To_Deferred_Is_Allowed_For_Restoration`:
انتقال «تريث» عبر `POST /documents/{id}/status` لملف ترميم يعيد 200 (كان 400 لو استُخدمت مجموعة
التدخل المقيدة).

## 2) تحسينات دقة

- اختبارا التعديل في `DocumentsRestorationIntegrationTests` صارا يتحققان من **نص الرسالة** أيضًا
  («صفة الملف صراحةً» و«لا يمكن تغيير صفة الملف»)، لا من الحالة 400 وحدها.
- **تصحيح صياغة الملحق 1:** عبارة «اللقطة §3 صحّحت مسار الأمر» غير دقيقة — اللقطة **لم تُحرَّر**
  (مجمّدة)، والتصحيح في الملحق 1 نفسه: الأمر يُشغَّل من `backend/` بـ`tests/...`، والمسار الكامل
  `backend/tests/...`.
- **تدقيق إحصاء التخطّي:** اختبارات Postgres المضافة في هذه الموجة: 9 (5 `[PostgresFact]` +
  2 `[Fact]` بـ`RequireOrSkip` في الملف الأول، ثم +1 `[Fact]` بوابة و+1 `[PostgresFact]` حالة).
  محليًا: `[Fact]` بـ`RequireOrSkip` تُعدّ «نجحت» (خروج مبكر)، و`[PostgresFact]` تُعدّ «تخطّي»؛
  التثبيت الحقيقي في `backend-postgres` (صفر متخطّى).
- **شارة «المحذوفة»:** اللقطة §2.2 وصفتها «توسعة غير ضارة تُوثَّق ولا تُقيَّد» — **سُوّي هذا بقيد
  `restorationBadge`** (C8 في الملحق 1): لا شارة في المحذوفة، وفق نطاق الخطة §8.

## 3) التحقق بعد الإغلاق

| الأمر | النتيجة |
|---|---|
| `dotnet build backend/DocGenerator.sln -warnaserror` | 0 تحذير/0 خطأ |
| `dotnet test tests/DocGenerator.Api.Tests` | **947 نجح · 0 فشل** (649 تخطّي Postgres — منها 6 `[PostgresFact]` جديدة) |
| `dotnet test tests/DocGenerator.Application.Tests` | 903 نجح · 0 فشل |
| `dotnet format --verify-no-changes` | exit 0 |

## 4) الحكم

بند المتابعة الوحيد **أُغلق بكود واختبار**. يبقى فقط التثبيت في CI (PostgreSQL الحقيقي ولقطة
OpenAPI) والفحص البصري 375px — كلاهما خارج قدرة البيئة المحلية وموثّق.
