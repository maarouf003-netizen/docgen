import type { components } from '../api/generated';
import type { Role } from './common';

export interface BranchDto {
  id: number;
  name: string;
  code: string;
  address?: string;
  phone?: string;
  /** المحافظة التابعة لها الفرع — تحدد نطاق رئيس القسم في سجل الجهات العامة. */
  governorate?: string | null;
  isActive?: boolean;
  userCount?: number;
  documentCount?: number;
  /** عدّاد التزامن المتفائل (P0-06) — يُعاد في التعديل لكشف السباق. */
  version?: number;
}

export interface CreateBranchRequest {
  name: string;
  code: string;
  address?: string | null;
  phone?: string | null;
  governorate?: string | null;
}

export interface UpdateBranchRequest {
  name: string;
  code: string;
  address?: string | null;
  phone?: string | null;
  isActive: boolean;
  governorate?: string | null;
  /** عدّاد التزامن المتفائل (P0-06) — غيابه = فحص القاعدة فقط. */
  version?: number | null;
}

/** شعبة داخل فرع — تطابق `SectionDto` الخلفي (§8). */
export interface SectionDto {
  id: number;
  branchId: number;
  branchName?: string | null;
  name: string;
  isActive: boolean;
  circuitCount: number;
  headName?: string | null;
  /** عدّاد التزامن المتفائل (P0-06) — يُرسَل في التسمية/التفعيل. */
  version?: number;
}

// ملاحظة (M-13): أُزيل `DashboardStatsDto` مع نقطة `/api/dashboard` من العقد العام
// (كانت تجمع مبالغ بعملات مختلفة في رقم واحد). الأنواع أدناه ما زالت مُحالة إلى
// عقد OpenAPI المولَّد (P6-06).
export interface ReminderDto {
  actionId: number;
  documentId: number;
  documentType?: string;
  borrowerName?: string;
  borrowerFather?: string;
  borrowerFamily?: string;
  actionText: string;
  actionDate?: string;
  reminderDuration?: string;
  reminderColor?: string;
  dueDate: string;
  /** وسم جودة: تاريخ/مدة قديمة لا تُحلَّل فسقط الحساب إلى احتياط — يُعرض موسومًا. */
  dueDateSuspect: boolean;
  /** اسم عرض الملف الموحّد (يشمل عائلة «منفذ عليها/عرض وايداع») — تفضّله الواجهة على الحقول القديمة. */
  documentLabel?: string | null;
}

export type MonthlyStatDto = components['schemas']['MonthlyStatDto'];

export type StatsPeriod = 'yearly' | 'quarterly' | 'monthly';

/** مقياس الرسم الزمني (`GET /api/stats/trend`). */
export type StatsTrendMetric = 'registered' | 'executed' | 'circulating';

/** خيارات قائمة «إحصائيات محامي الفرع» (`GET /api/stats/manager/lawyers`). */
export type ManagerLawyerMetric = 'all' | 'circulating' | 'draft' | 'deferred' | 'executed' | 'appeals';

/** نقطة شهرية في الرسم الزمني. */
export type MonthPointDto = components['schemas']['MonthPointDto'];

/** تفصيل المتداول حسب الصفة الخمس (طالبة/ترميم/متدخلة/منفذ عليها/إيداع). */
export type ManagerCirculatingSplitDto = components['schemas']['ManagerCirculatingSplitDto'];

/** طرف واحد في تفصيل الصفات: عدد + مبالغ بعملاتها. */
export type ManagerRegisteredSideDto = components['schemas']['ManagerRegisteredSideDto'];

/** تفصيل «الملفات المسجلة» حسب الصفة الخمس. */
export type ManagerRegisteredSplitDto = components['schemas']['ManagerRegisteredSplitDto'];

/** مبلغ مجمّع بعملة محددة (ليرة سورية / دولار أمريكي / يورو / «أخرى»)، بقيمة غير صفرية. */
export type CurrencyAmountDto = components['schemas']['CurrencyAmountDto'];

/**
 * توزيع حالة على نوعَي العقد (مصرفي/عادي) مع مبالغ كل نوع مجمّعة حسب العملة الفعلية.
 * `P6-06e` — عقد مولَّد بدل تعريف يدوي متوازٍ (كان متطابقًا حقلًا بحقل).
 */
export type ManagerContractSplitDto = components['schemas']['ManagerContractSplitDto'];

/**
 * `P6-06e` — عقد إحصاءات المدير من `OpenAPI` المولَّد (مصدر واحد مع الخلفية).
 * الحقلان `executedAgainstAmounts`/`depositExecutedAmounts` **مطلوبان** (`List` غير قابل
 * للفراغ في `ManagerStatsDto`)، فلا تُعامَل كنواقص اختيارية في العرض.
 */
export type ManagerStatsDto = components['schemas']['ManagerStatsDto'];

export interface ManagerPeriodPointDto {
  year: number;
  month: number;
  count: number;
  /** وسم المصدر: ملفات هذه النقطة المحسوبة بتاريخ إدخالها لغياب تاريخ قيدها أو تعذّر تحليله. */
  fromCreatedAtCount: number;
}

export interface ManagerLawyerStatDto {
  lawyerId: number;
  lawyerName: string;
  totalCount: number;
  points: ManagerPeriodPointDto[];
}

export type BranchSummaryDto = components['schemas']['BranchSummaryDto'];

export interface LawyerListItem {
  id: number;
  username: string;
  fullName: string;
  isActive: boolean;
  branchId: number | null;
  branchName?: string | null;
  /** عدّاد التزامن المتفائل (P0-06) — يُرسَل في التعديل. */
  version?: number;
}

export interface CreateLawyerRequest {
  username: string;
  fullName: string;
  password: string;
  branchId?: number | null;
}

export interface SetUserActiveRequest {
  isActive: boolean;
}

export interface UserListItem {
  id: number;
  username: string;
  fullName: string;
  role: Role;
  branchId: number | null;
  branchName?: string | null;
  isActive: boolean;
  sectionId?: number | null;
  sectionName?: string | null;
  /** عدّاد التزامن المتفائل (P0-06) — يُرسَل في التعديل. */
  version?: number;
}

export interface CreateUserRequest {
  username: string;
  fullName: string;
  role: Role;
  branchId: number | null;
  password: string;
  sectionId?: number | null;
}

export interface UpdateUserRequest {
  fullName: string;
  role: Role;
  branchId: number | null;
  isActive: boolean;
  password?: string | null;
  sectionId?: number | null;
  successorId?: number | null;
  /** عدّاد التزامن المتفائل (P0-06) — غيابه = فحص القاعدة فقط. */
  version?: number | null;
}

/** صف سجل تعاقب رئاسة — للمدير والمشرف فقط (قرار §2.17). */
export interface HeadSuccessionDto {
  id: number;
  branchId: number;
  branchName?: string | null;
  sectionId?: number | null;
  sectionName?: string | null;
  userId: number;
  userName?: string | null;
  role: string;
  event: string;
  at: string;
  actorName?: string | null;
  reason?: string | null;
}

/** نقل ملكية دائرة لمالك جديد داخل الفرع — `null` = قسم الفرع (§8.3). */
export interface TransferCircuitRequest {
  targetSectionId: number | null;
  version?: number | null;
}

export interface TransferDocumentRequest {
  targetLawyerId: number;
}

export interface TransferAllRequest {
  sourceLawyerId: number;
  targetLawyerId: number;
}

export type HeadAlertTargetType = 'document' | 'lawyer' | 'branch' | 'head';

/**
 * مستلم تنبيه مع حالة قراءته (`GET /api/alerts/{id}/recipients`) — مرآة
 * `HeadAlertRecipientDto` الخلفي. متاح للمنشئ أو المدير/المشرف فقط، وغير ذلك
 * `404` بلا تسريب وجود (الخطة §9.3/§12).
 */
export interface HeadAlertRecipientDto {
  id: number;
  userId: number;
  fullName: string;
  role: string;
  isRead: boolean;
  readAt: string | null;
}

/**
 * عقد **التفاصيل** على السلك (`GET /api/alerts/{id}` — مرآة `HeadAlertDto` الخلفي،
 * `docs/HEAD_ALERTS_RESTRUCTURE_PLAN.md` §9.2): العقد الوحيد الذي يحمل `message` كاملًا.
 * لا يحمل عدّادي `recipientCount`/`unreadCount` (أُزيلا في `PR-6a`) — العدّادان في
 * `HeadAlertSummaryDto` وحده، و`canViewRecipients` يحكم قائمة المستلمين وحدها.
 *
 * المفاتيح هنا ملزمة بالبيان المشترك `src/test/contracts/head-alert-contracts.json`
 * (كُتلة `headAlertDetail`) ويحرسها `contract_sync_alerts.test.ts`.
 */
export interface HeadAlertDto {
  id: number;
  kind: string;
  message: string;
  targetType: HeadAlertTargetType;
  documentId: number | null;
  documentTitle: string | null;
  targetLawyerId: number | null;
  targetLawyerName: string | null;
  /** الإنابة المرتبطة بالتنبيه (تنبيهات المرآة/المتابعة) — لشريطي نشاط بطاقتي الإنابة. */
  delegationId: number | null;
  /** الاستئناف المرتبط بالتنبيه — للانتقال المباشر إلى تفاصيله. */
  appealId: number | null;
  /** كتاب المطالعة المرتبط (تنبيه الرد) — للانتقال المباشر إلى صفحة الكتاب. */
  reviewLetterId: number | null;
  publicEntityId: number | null;
  executionCircuitId: number | null;
  createdAt: string;
  lastContentChangedAt: string;
  isArchived: boolean;
  archivedAt: string | null;
  createdByName: string | null;
  isRead: boolean | null;
  canViewRecipients: boolean;
}

/**
 * ملخّص تنبيه للقوائم (`GET /api/alerts`، `/sent`، `/by-delegation/{id}`) — لا يحمل
 * النص الكامل أبدًا: `messagePreview` معاينة عرض واعية بـUnicode، و`previewTruncated`
 * محسوب في الخادم (لا مقارنة أطوال في الواجهة)، والنص الكامل يُجلب عند الطلب
 * من `GET /api/alerts/{id}` (`D12`).
 *
 * المفاتيح ملزمة بكتلة `headAlertSummary` في البيان المشترك ويحرسها `contract_sync_alerts.test.ts`.
 */
export interface HeadAlertSummaryDto {
  id: number;
  kind: string;
  messagePreview: string;
  messageLength: number;
  previewTruncated: boolean;
  targetType: HeadAlertTargetType;
  documentId: number | null;
  documentTitle: string | null;
  targetLawyerId: number | null;
  targetLawyerName: string | null;
  isRead: boolean | null;
  recipientCount: number | null;
  unreadCount: number | null;
  createdAt: string;
  lastContentChangedAt: string;
  createdByName: string | null;
  appealId: number | null;
  reviewLetterId: number | null;
  delegationId: number | null;
  executionCircuitId: number | null;
  isArchived: boolean;
  archivedAt: string | null;
}

/** تذكير إجراء على استئناف يتابعه المحامي (بطاقة التذكيرات). */
export interface AppealReminderDto {
  actionId: number;
  appealId: number;
  documentId: number;
  appealTitle: string;
  actionText: string;
  actionDate?: string;
  reminderDuration?: string;
  reminderColor?: string;
  dueDate: string;
  /** وسم جودة: تاريخ/مدة قديمة لا تُحلَّل فسقط الحساب إلى احتياط — يُعرض موسومًا. */
  dueDateSuspect: boolean;
  /** اسم عرض الملف المستأنف (مثل «شركة بركات التجارية») — يسبق نوع الاستئناف في العرض. */
  documentLabel?: string | null;
}

export interface CreateHeadAlertRequest {
  targetType: HeadAlertTargetType;
  documentId?: number | null;
  targetLawyerId?: number | null;
  message: string;
}
