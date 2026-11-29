import { expect, test } from '@playwright/test';
import { apiLogin, E2E_USERS, expectNoHorizontalOverflow } from './support/app.ts';
import { analyzeBlocking } from './support/a11y.ts';
import { createDocument, deleteDocument } from './support/documents.ts';

/**
 * `P6-04a`/`P6-03e` — `axe` + تجاوز أفقي على جوال (375px) لشاشات الملف:
 * تفاصيل الملف (التبويبات الأربعة)، نموذج الإدخال، وتفاصيل ملف البوابة.
 */
test.describe('accessibility (mobile detail)', () => {
  test('document detail tabs at 375px have no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.lawyer);
    const { id, csrf } = await createDocument(page);

    try {
      await page.goto(`/documents/${id}`);

      for (const label of ['المعلومات', 'السند والأموال', 'الإنابات والوقوعات', 'الحالة']) {
        const tab = page.getByRole('tab', { name: label });
        await expect(tab).toBeVisible();
        if (label !== 'المعلومات') await tab.click();
        await expect(tab).toHaveAttribute('aria-selected', 'true');
        await expectNoHorizontalOverflow(page, `/documents/${id}#${label}`);
        await analyzeBlocking(page, `/documents/${id} (${label}, 375px)`);
      }
    } finally {
      await deleteDocument(page, id, csrf);
    }
  });

  test('document create form at 375px has no critical/serious violations', async ({ page }) => {
    await apiLogin(page, E2E_USERS.lawyer);
    await page.goto('/documents/new');
    await expect(page.getByRole('heading', { name: 'إدخال ملف جديد' })).toBeVisible();
    await expectNoHorizontalOverflow(page, '/documents/new');
    await analyzeBlocking(page, '/documents/new (375px)');
  });

  // P6-03f: شاشات إدارة على 375px — بلا تجاوز أفقي ولا انتهاكات حاجبة.
  for (const screen of [
    { path: '/users/manage', heading: 'إدارة المستخدمين' },
    { path: '/entities/review-management', heading: 'مراجعة سجل الجهات العامة' },
    { path: '/delegates', heading: 'مندوبو الجهات' },
  ]) {
    test(`${screen.path} at 375px has no critical/serious violations`, async ({ page }) => {
      await apiLogin(page, E2E_USERS.manager);
      await page.goto(screen.path);
      await expect(page.getByRole('heading', { name: screen.heading })).toBeVisible();
      await expectNoHorizontalOverflow(page, screen.path);
      await analyzeBlocking(page, `${screen.path} (375px)`);
    });
  }

  test('portal file detail at 375px has no critical/serious violations', async ({ page }) => {
    // جلسة المحامي في سياق الاختبار (إنشاء/حذف)؛ البوابة في سياق جوال منفصل
    // (تبديل الجلسات في سياق واحد يُرفض 403 من حارس أصل الطلب).
    await apiLogin(page, E2E_USERS.lawyer);
    const browser = page.context().browser();
    expect(browser, 'browser instance').not.toBeNull();
    const portalContext = await browser!.newContext({
      viewport: { width: 375, height: 812 },
      isMobile: true,
      hasTouch: true,
      deviceScaleFactor: 3,
    });
    let created: Awaited<ReturnType<typeof createDocument>> | null = null;

    try {
      // 1) المندوب يقرأ نطاقه (قيد جهة E2E المبذور) — لا يُخمَّن المعرّف.
      const portalPage = await portalContext.newPage();
      await apiLogin(portalPage, E2E_USERS.portalScope);
      const scopeResponse = await portalPage.request.get('/api/portal/my-scope');
      expect(scopeResponse.status(), await scopeResponse.text()).toBe(200);
      const scope = (await scopeResponse.json()) as { entries?: Array<{ id: number }> };
      const entryId = scope.entries?.[0]?.id;
      expect(entryId, 'portal scope entry from seed.sql').toBeTruthy();

      // 2) المحامي ينشئ ملفًا مرتبطًا بالقيد عبر `applicantPublicEntities.registryId`.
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

      // 3) المندوب يرى الملف داخل نطاقه.
      await portalPage.goto(`/portal/files/${created.id}`);
      await expect(
        portalPage.getByRole('link', { name: /رجوع إلى الملفات التنفيذية/ }),
      ).toBeVisible();

      for (const label of ['المعلومات', 'السند والأموال', 'الإنابات والوقوعات', 'الحالة']) {
        const tab = portalPage.getByRole('tab', { name: label });
        await expect(tab).toBeVisible();
        if (label !== 'المعلومات') await tab.click();
        await expect(tab).toHaveAttribute('aria-selected', 'true');
        await expectNoHorizontalOverflow(portalPage, `/portal/files/${created.id}#${label}`);
        await analyzeBlocking(portalPage, `/portal/files/${created.id} (${label}, 375px)`);
      }
    } finally {
      // 4) الحذف بجلسة المحامي التي بقيت في السياق الرئيسي (البوابة قراءة فقط).
      if (created) await deleteDocument(page, created.id, created.csrf);
      await portalContext.close();
    }
  });
});
