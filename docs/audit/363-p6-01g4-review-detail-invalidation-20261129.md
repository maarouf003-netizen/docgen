# `P6-01g/4` — إبطال قائمة المطالعات بعد تعليم الرد مقروءًا — 2026-11-29

> **الفرع:** `refactor/roadmap-batch-5` فوق `master@dbe9a2f0`. **لا تغيير `API`.**

## 1. المشكلة

`ReviewsList` صار يستخدم `useQuery(['review-letters','list',...])` (`P6-01f`)، بينما
`ReviewDetail` ما زال يجلب الكتاب يدويًا. بعد `mark-replies-seen` كان يُحدَّث الكتاب
والحدث العام (`REVIEWS_UNSEEN_EVENT`) لكن **لا يُبطَل مخزَّن القائمة**، فتعود القائمة
بشارة «رد جديد» لمدة `staleTime` (30s) رغم أن الخادم علّمه مقروءًا.

## 2. التغيير

- `ReviewDetail` يستخدم `useQueryClient` ويستدعي بعد نجاح التعليم:
  `invalidateQueries({ queryKey: ['review-letters','list'] })`.
- لا تغيير في تدفق التعليم نفسه (يبقى صامتًا عند الفشل: الشارة ليست حرجة).

## 3. الاختبار (`ReviewDetail.test.tsx` جديد)

- يرسم الكتاب بصفة مالكه المحامي و`hasUnseenReply=true`، ويتحقق:
  1. `POST /review-letters/7/mark-replies-seen` يُستدعى.
  2. `invalidateQueries({ queryKey: ['review-letters','list'] })` يُستدعى (بـ`spy`
     على عميل الاختبار).

## 4. الطفرة

| الطفرة | النتيجة |
|---|---|
| استبدال الإبطال بـ`void queryClient` | الاختبار **فشل** (0 استدعاء) ثم أُعيد |

## 5. الحكم

**APPROVE** — المتابعة المعلنة في `P6-01f` مغلقة باختبار.
