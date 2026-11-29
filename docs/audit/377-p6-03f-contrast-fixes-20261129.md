# ملحق `P6-03f` — إصلاح تباين كشفه `axe` في شاشات الإدارة — 2026-11-29

> **النطاق:** واجهة فقط. **لا تغيير `API`/هجرة.** يوثّق نتيجة أول تشغيل `e2e` للبوابة.

## 1. ما كشفه `CI`

| الشاشة | المخالفة | العنصر |
|---|---|---|
| `/delegates` (سطح مكتب) | `color-contrast` | `(e2e.portal)` و`(e2e.portal.scope)` بـ`text-gray-400` |
| `/users/manage` (375) | `color-contrast` | اسم الفرع/الشعبة وشارة «مشرف» بـ`text-gray-400` |
| `/entities/review-management` (375) | `color-contrast` | نص فراغ في `EditEntityTab` بـ`text-gray-400` |

## 2. الإصلاح

- `UsersListTable`: كل `text-gray-400` → `text-gray-600` (الفواصل/الشارات/الفراغ).
- `EntityDelegates`: اسم المستخدم والفراغ → `text-gray-600`.
- `EditEntityTab`: نص الفراغ → `text-gray-600`.
- لا تغيير نصوص/سلوك؛ لون فقط (WCAG AA).

## 3. التحقق

- `oxlint`/`tsc`/`a11y-guard` نظيفة (310 ملفًا).
- التنفيذ الفعلي لـ`axe`/375 يُعاد في `e2e` بـ`CI`.

## 4. الحكم

`APPROVE WITH FOLLOW-UP` — الإصلاح مباشر؛ الإغلاق النهائي مشروط بخضرة `e2e`.
