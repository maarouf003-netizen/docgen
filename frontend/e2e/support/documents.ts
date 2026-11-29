import { expect, type Page } from '@playwright/test';

/**
 * `P6-03e` — مساعدات إنشاء/حذف ملف عبر الـAPI لاختبارات `axe`/`375px`.
 * تُنشأ الملفات في قاعدة E2E المؤقتة فقط، وتُحذف منطقيًا في `finally` كي لا تعتمد
 * اختبارات «القائمة الفارغة» على ترتيب التنفيذ.
 */
export interface CreatedDocument {
  id: number;
  csrf: string;
}

/** يقرأ كوكي CSRF بعد `apiLogin` (يفشل برسالة واضحة إن غاب). */
export async function readCsrf(page: Page): Promise<string> {
  const cookies = await page.context().cookies();
  const csrf = cookies.find((cookie) => cookie.name === 'docgen_csrf')?.value;
  expect(csrf, 'CSRF cookie after API login').toBeTruthy();
  return csrf!;
}

export async function createDocument(
  page: Page,
  extra: Record<string, unknown> = {},
): Promise<CreatedDocument> {
  const csrf = await readCsrf(page);
  const response = await page.request.post('/api/documents', {
    headers: { 'X-CSRF-Token': csrf },
    data: {
      documentType: 'بيان دعوى',
      borrowerName: 'منفذ عليه اختبار الوصول',
      applicant: 'طالب تنفيذ اختبار الوصول',
      court: 'دمشق',
      contractType: 'تعهد',
      amountNumeric: 100,
      branchName: 'فرع دمشق — اختبار E2E',
      ...extra,
    },
  });
  expect(response.status(), await response.text()).toBe(201);
  return { id: (await response.json()).id as number, csrf };
}

export async function deleteDocument(page: Page, id: number, csrf: string): Promise<void> {
  const deleted = await page.request.delete(`/api/documents/${id}`, {
    headers: { 'X-CSRF-Token': csrf },
  });
  expect(deleted.status(), 'cleanup soft-delete').toBe(204);
}
