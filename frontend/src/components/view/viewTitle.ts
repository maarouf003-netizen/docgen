import type { DocumentResponse } from '../../types';
import { fullName } from './viewFormat';

/**
 * عنوان ملف عائلة وضع «منفذ عليه»: الجهة العامة المنفَّذ عليها أولًا (الطرف الأساسي)،
 * ثم الشخص الطبيعي، ثم طالب التنفيذ/العرض، ثم الصفة.
 * `preferApplicant` (صفحة التفاصيل الداخلية) يقدّم طالب التنفيذ لتعريف الملف بالطرف
 * المقابل، مع بقاء الجهة/الشخص بديلًا عند غيابه.
 */
export function executedTitle(doc: DocumentResponse, preferApplicant = false): string {
  const entities = doc.executedPublicEntities ?? [];
  const entity = (entities.find((e) => e.nature === 'public') ?? entities[0])?.entityName ?? '';
  const person = doc.executedNaturalPersons?.[0];
  const personName = person ? fullName(person) : '';
  const applicantName = doc.executionApplicants?.[0] ? fullName(doc.executionApplicants[0]) : '';
  const applicant = applicantName || (doc.applicant ?? '');
  if (preferApplicant)
    return applicant || entity || personName || doc.generalEntitySideLabel || `مستند #${doc.id}`;
  return entity || personName || applicant || doc.generalEntitySideLabel || `مستند #${doc.id}`;
}
