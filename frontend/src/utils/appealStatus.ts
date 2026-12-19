import type { AppealDirection, AppealOutcome, AppealStatus } from '../types';

/** المصدر الوحيد لتسميات وشارات حالات الاستئناف ونتائجه واتجاهاته في الواجهة. */

export const APPEAL_STATUS_PENDING: AppealStatus = 'pending';
export const APPEAL_STATUS_DECIDED: AppealStatus = 'decided';
export const APPEAL_STATUS_STRUCK_OFF: AppealStatus = 'struck-off';

export const APPEAL_OUTCOME_IN_FAVOR: AppealOutcome = 'in-favor';
export const APPEAL_OUTCOME_AGAINST: AppealOutcome = 'against';

export const APPEAL_DIRECTION_APPELLANTS: AppealDirection = 'appellants';
export const APPEAL_DIRECTION_AGAINST_US: AppealDirection = 'against-us';

/** التسمية العربية لحالة الاستئناف — المجهول يُعرض خامه، والغائب شرطة (لا «منظور» مخترعة). */
export function appealStatusLabel(status?: string): string {
  switch (status) {
    case APPEAL_STATUS_PENDING:
      return 'منظور';
    case APPEAL_STATUS_DECIDED:
      return 'محسوم';
    case APPEAL_STATUS_STRUCK_OFF:
      return 'مشطوب';
    default:
      return status || '—';
  }
}

export interface AppealBadge {
  text: string;
  cls: string;
}

/**
 * شارة حالة الاستئناف:
 * منظور تحذيرية (قيد النظر)، محسوم محايدة (النجاح بلا لون)، مشطوب رمادية —
 * والمجهولة رمادية محايدة بخامها.
 */
export function appealStatusBadge(status?: string): AppealBadge {
  switch (status) {
    case APPEAL_STATUS_DECIDED:
      return { text: 'محسوم', cls: 'bg-gray-100 text-gray-700' };
    case APPEAL_STATUS_STRUCK_OFF:
      return { text: 'مشطوب', cls: 'bg-gray-200 text-gray-700' };
    case APPEAL_STATUS_PENDING:
      return { text: 'منظور', cls: 'bg-warning-100 text-warning-800' };
    default:
      return { text: status || '—', cls: 'bg-gray-100 text-gray-700' };
  }
}

/** التسمية العربية لاتجاه الاستئناف — المجهول يُعرض خامه، والغائب شرطة. */
export function appealDirectionLabel(direction?: string): string {
  switch (direction) {
    case APPEAL_DIRECTION_AGAINST_US:
      return 'مستأنف علينا';
    case APPEAL_DIRECTION_APPELLANTS:
      return 'مستأنِفين';
    default:
      return direction || '—';
  }
}

/** التسمية العربية لنتيجة الاستئناف المحسوم. */
export function appealOutcomeLabel(outcome?: string): string {
  switch (outcome) {
    case APPEAL_OUTCOME_IN_FAVOR:
      return 'للصالح';
    case APPEAL_OUTCOME_AGAINST:
      return 'للضد';
    default:
      return '—';
  }
}

/** صنف لون نتيجة الاستئناف: للصالح محايد (لا لون للنجاح) وللضد أحمر. */
export function appealOutcomeCls(outcome?: string): string {
  switch (outcome) {
    case APPEAL_OUTCOME_IN_FAVOR:
      return 'text-gray-700 font-semibold';
    case APPEAL_OUTCOME_AGAINST:
      return 'text-danger-700 font-semibold';
    default:
      return '';
  }
}
