import { expect, test } from '@playwright/test';
import { apiLogin, E2E_USERS } from './support/app.ts';
import { analyzeBlocking } from './support/a11y.ts';
import { createDocument, deleteDocument } from './support/documents.ts';

/**
 * `P6-04` — تدقيق `axe` آلي على الشاشات الحرجة.
 * العتبة/التبييض في `e2e/support/a11y.ts` (مشتركة مع تدقيق الجوال).
 */
test.describe('accessibility (axe)', () => {
  test('login page has no critical/serious violations', async ({ page }) => {
    await page.goto('/login');
    await expect(page.getByRole('heading', { name: 'مسار' })).toBeVisible();
    await analyzeBlocking(page, '/login');
  });

  test('documents list has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/documents');
    await expect(page.getByRole('heading', { name: 'الملفات التنفيذية' })).toBeVisible();
    await expect(page.getByText('لا توجد نتائج', { exact: true })).toBeVisible();
    await analyzeBlocking(page, '/documents');
  });

  test('alerts page has no critical/serious violations', async ({ page }) => {
    // رئيس قسم (له فرع) يرى تبويبَي «مستلمة/مرسلة» — تغطية أوسع من عرض المدير
    // (الذي لا يرى تبويبات)، فتدقيق axe يلامس عقد `role=tab`/`aria-controls` أيضًا.
    await apiLogin(page, E2E_USERS.head);
    await page.goto('/alerts');
    await expect(page.getByRole('heading', { name: 'التنبيهات' })).toBeVisible();
    await expect(page.getByRole('tab', { name: /مستلمة/ })).toBeVisible();
    await expect(page.getByText(/لا توجد تنبيهات/)).toBeVisible();
    await analyzeBlocking(page, '/alerts');
  });

  test('alerts oversight view (manager) has no critical/serious violations', async ({ page }) => {
    // عرض المدير مسار تركيب مختلف: بلا تبويبات ولا `tabpanel` — يُدقَّق مستقلًا
    // كي لا يمر مرجع ARIA إلى عنصر غير مُصيَّر.
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/alerts');
    await expect(page.getByRole('heading', { name: 'التنبيهات' })).toBeVisible();
    await expect(page.getByText(/لا توجد تنبيهات/)).toBeVisible();
    await analyzeBlocking(page, '/alerts (oversight)');
  });

  // P6-03b: توسيع التغطية إلى شاشات القوائم/الإدارة/التقويم عالية الحركة.
  test('forum page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/forum');
    await expect(page.getByRole('heading', { name: 'منتدى المحامين' })).toBeVisible();
    await analyzeBlocking(page, '/forum');
  });

  test('statistics page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/stats');
    await expect(page.getByRole('heading', { name: 'الإحصائيات' })).toBeVisible();
    await analyzeBlocking(page, '/stats');
  });

  test('branches management has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/branches/manage');
    await expect(page.getByRole('heading', { name: 'إدارة الفروع' })).toBeVisible();
    await analyzeBlocking(page, '/branches/manage');
  });

  test('calendar page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.lawyer);
    await page.goto('/calendar');
    await expect(page.getByRole('heading', { name: 'التقويم' })).toBeVisible();
    await analyzeBlocking(page, '/calendar');
  });

  test('suggestions page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/suggestions');
    await expect(page.getByRole('heading', { name: 'اقتراحات التطوير' })).toBeVisible();
    await analyzeBlocking(page, '/suggestions');
  });

  // P6-01b: الشاشة الأولى المرحَّلة إلى TanStack Query تُدقَّق أيضًا.
  test('circuit statistics page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/circuit-stats');
    await expect(page.getByRole('heading', { name: 'إحصائيات الدوائر' })).toBeVisible();
    await analyzeBlocking(page, '/circuit-stats');
  });

  // P6-01b/2: الشريحة الثانية (سجل التدقيق) تُدقَّق كذلك.
  test('audit logs page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/audit-logs');
    await expect(page.getByRole('heading', { name: 'سجل التدقيق' })).toBeVisible();
    await expect(page.getByText(/إجمالي السجلات/)).toBeVisible();
    await analyzeBlocking(page, '/audit-logs');
  });

  // P6-01b/3: شريحة طلبات الإنابة (استعلام + أفعال كتابة).
  test('delegation requests page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.head);
    await page.goto('/delegations/requests');
    await expect(page.getByRole('heading', { name: 'طلبات الإنابة' })).toBeVisible();
    await expect(page.getByText(/لا توجد طلبات إنابة معلّقة/)).toBeVisible();
    await analyzeBlocking(page, '/delegations/requests');
  });

  // P6-03c: توسيع التغطية إلى الاستئنافات وتدوير أرقام الأساس.
  test('appeals list has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.lawyer);
    await page.goto('/appeals');
    await expect(page.getByRole('heading', { name: 'الاستئنافات' })).toBeVisible();
    await expect(page.getByText(/لا توجد استئنافات مطابقة/)).toBeVisible();
    await analyzeBlocking(page, '/appeals');
  });

  test('rotation page has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.lawyer);
    await page.goto('/documents/rotate');
    await expect(page.getByRole('heading', { name: 'تدوير أرقام الأساس' })).toBeVisible();
    // الشارة تثبت الفرع المصرَّح به (لا حالة «لا تملك صلاحية»/تحميل).
    await expect(page.getByText(/سنة التدوير:/)).toBeVisible();
    await analyzeBlocking(page, '/documents/rotate');
  });

  // P6-03e: نموذج الإدخال وتفاصيل الملف (سطح المكتب) — أكبر شاشتين لم تُدقّقا بعد.
  test('document create form has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.lawyer);
    await page.goto('/documents/new');
    await expect(page.getByRole('heading', { name: 'إدخال ملف جديد' })).toBeVisible();
    await analyzeBlocking(page, '/documents/new');
  });

  test('document detail has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.lawyer);
    const { id, csrf } = await createDocument(page);

    try {
      await page.goto(`/documents/${id}`);
      // سطح المكتب يعرض أعمدة بلا تبويبات (التبويبات للجوال فقط)؛ عنوان الرأس h2
      // هو عنصر الجاهزية الموحّد في `DocumentViewHeader`.
      await expect(page.getByRole('heading', { level: 2 })).toBeVisible();
      await analyzeBlocking(page, `/documents/${id}`);
    } finally {
      await deleteDocument(page, id, csrf);
    }
  });

  // P6-03f: شاشات الإدارة الخمس (مستخدمون/محامو الفرع/سجل الجهات/المندوبون/سجل التغييرات).
  test('users management has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/users/manage');
    await expect(page.getByRole('heading', { name: 'إدارة المستخدمين' })).toBeVisible();
    await analyzeBlocking(page, '/users/manage');
  });

  test('branch lawyers has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.head);
    await page.goto('/branch-lawyers');
    await expect(page.getByRole('heading', { name: 'محامو الفرع' })).toBeVisible();
    await analyzeBlocking(page, '/branch-lawyers');
  });

  test('entity registry review management has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/entities/review-management');
    await expect(page.getByRole('heading', { name: 'مراجعة سجل الجهات العامة' })).toBeVisible();
    await analyzeBlocking(page, '/entities/review-management');
  });

  test('entity delegates has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/delegates');
    await expect(page.getByRole('heading', { name: 'مندوبو الجهات' })).toBeVisible();
    await analyzeBlocking(page, '/delegates');
  });

  test('entity change log tab has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.manager);
    await page.goto('/entities/review-management?tab=log');
    await expect(page.getByRole('heading', { name: 'سجل تغييرات الجهات' })).toBeVisible();
    await analyzeBlocking(page, '/entities/review-management?tab=log');
  });

  test('portal file detail has no critical/serious violations', async ({ page }) => {
    // جلسة المحامي تبقى في سياق الاختبار للإنشاء/الحذف؛ البوابة في سياق منفصل
    // (تبديل الجلسات في سياق واحد يُرفض 403 من حارس أصل الطلب).
    await apiLogin(page, E2E_USERS.lawyer);
    const browser = page.context().browser();
    expect(browser, 'browser instance').not.toBeNull();
    const portalContext = await browser!.newContext();
    let created: Awaited<ReturnType<typeof createDocument>> | null = null;

    try {
      const portalPage = await portalContext.newPage();
      await apiLogin(portalPage, E2E_USERS.portalScope);
      const scopeResponse = await portalPage.request.get('/api/portal/my-scope');
      expect(scopeResponse.status(), await scopeResponse.text()).toBe(200);
      const scope = (await scopeResponse.json()) as { entries?: Array<{ id: number }> };
      const entryId = scope.entries?.[0]?.id;
      expect(entryId, 'portal scope entry from seed.sql').toBeTruthy();

      created = await createDocument(page, {
        applicantPublicEntities: [
          {
            id: null,
            name: 'جهة بوابة E2E',
            branch: 'الفرع الرئيسي',
            governorate: 'دمشق',
            registryId: entryId,
          },
        ],
      });

      await portalPage.goto(`/portal/files/${created.id}`);
      await expect(
        portalPage.getByRole('link', { name: /رجوع إلى الملفات التنفيذية/ }),
      ).toBeVisible();
      await analyzeBlocking(portalPage, `/portal/files/${created.id}`);
    } finally {
      if (created) await deleteDocument(page, created.id, created.csrf);
      await portalContext.close();
    }
  });
});
