import { expect, test } from '@playwright/test';
import { apiLogin, E2E_USERS, expectNoHorizontalOverflow } from './support/app.ts';
import { analyzeBlocking } from './support/a11y.ts';
import { createDocument, deleteDocument, readCsrf } from './support/documents.ts';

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

  test('portal file detail at 375px has no critical/serious violations', async ({ page }) => {
    // 1) المندوب يقرأ نطاقه (قيد جهة E2E المبذور) — لا يُخمَّن المعرّف.
    await apiLogin(page, E2E_USERS.portalScope);
    const scopeResponse = await page.request.get('/api/portal/my-scope');
    expect(scopeResponse.status(), await scopeResponse.text()).toBe(200);
    const scope = (await scopeResponse.json()) as { entries?: Array<{ id: number }> };
    const entryId = scope.entries?.[0]?.id;
    expect(entryId, 'portal scope entry from seed.sql').toBeTruthy();

    // 2) المحامي ينشئ ملفًا مرتبطًا بالقيد عبر `applicantPublicEntities.registryId`.
    await apiLogin(page, E2E_USERS.lawyer);
    const { id } = await createDocument(page, {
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
    const lawyerCookies = await page.context().cookies();

    try {
      // 3) المندوب يرى الملف داخل نطاقه.
      await apiLogin(page, E2E_USERS.portalScope);
      await page.goto(`/portal/files/${id}`);
      await expect(page.getByRole('link', { name: /رجوع إلى الملفات التنفيذية/ })).toBeVisible();

      for (const label of ['المعلومات', 'السند والأموال', 'الإنابات والوقوعات', 'الحالة']) {
        const tab = page.getByRole('tab', { name: label });
        await expect(tab).toBeVisible();
        if (label !== 'المعلومات') await tab.click();
        await expect(tab).toHaveAttribute('aria-selected', 'true');
        await expectNoHorizontalOverflow(page, `/portal/files/${id}#${label}`);
        await analyzeBlocking(page, `/portal/files/${id} (${label}, 375px)`);
      }
    } finally {
      // 4) الحذف يتطلب جلسة المحامي (البوابة قراءة فقط) — نستعيد كوكيزه المحفوظة.
      await page.context().clearCookies();
      await page.context().addCookies(lawyerCookies);
      const freshCsrf = await readCsrf(page);
      await deleteDocument(page, id, freshCsrf);
    }
  });
});
