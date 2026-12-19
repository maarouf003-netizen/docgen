import { Fragment, useState } from 'react';
import { Link } from 'react-router-dom';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { useAuth } from '../auth/useAuth';
import { hasFullAccessRole, isHeadOrSubHeadRole } from '../auth/roles';
import { useIsMobile } from '../hooks/useMediaQuery';
import { formatDate } from '../utils/dates';
import { appealBaseNumberOf } from '../utils/appealBaseNumber';
import {
  APPEAL_STATUS_DECIDED,
  APPEAL_STATUS_PENDING,
  APPEAL_STATUS_STRUCK_OFF,
  appealOutcomeCls,
  appealOutcomeLabel,
  appealStatusBadge,
} from '../utils/appealStatus';
import type { AppealDto } from '../types';
import AppealRegistrationModal from '../components/appeal/AppealRegistrationModal';
import DecideAppealModal from '../components/appeal/DecideAppealModal';
import StrikeAppealModal from '../components/appeal/StrikeAppealModal';
import AppealRotationModal from '../components/appeal/AppealRotationModal';
import AssignAppealModal from '../components/appeal/AssignAppealModal';
import TransferAllAppealsModal from '../components/appeal/TransferAllAppealsModal';

const STATUS_FILTERS: Array<{ value: string; label: string }> = [
  { value: '', label: 'كل الحالات' },
  { value: APPEAL_STATUS_PENDING, label: 'منظور' },
  { value: APPEAL_STATUS_DECIDED, label: 'محسوم' },
  { value: APPEAL_STATUS_STRUCK_OFF, label: 'مشطوب' },
];

/**
 * رؤوس الجدول المكتبي بعد الدمج (C2/C17): مصدر واحد للحقيقة —
 * يُبنى منه الـ thead ويُشتق منه colSpan صف الإجراءات (لا قيمة جامدة).
 * عمود «المحامي المختص» مشروط خارج المصفوفة ويُحتسب في colCount.
 */
interface AppealListPage {
  items: AppealDto[];
  totalCount: number;
  totalPages: number;
}

const HEAD_CELLS = [
  'الأساس والنوع',
  'المحكمة الناظرة',
  'المستأنف',
  'المستأنف عليهم',
  'رقم الملف التنفيذي',
  'ملخص قرار رئيس التنفيذ',
  'الحسم',
  'ملخص منطوق القرار',
  'نتيجة الاستئناف',
] as const;

function truncate(text: string | undefined | null, max = 70): string {
  const t = (text ?? '').trim();
  if (!t) return '—';
  return t.length > max ? `${t.slice(0, max)}…` : t;
}

function appellantsText(a: AppealDto): string {
  return (a.appellants ?? []).map((p) => p.name).join('، ') || '—';
}

function firstAppellee(a: AppealDto): string {
  return a.appellees?.[0]?.name ?? '—';
}

/** صفحة «الاستئنافات»: جدول مكتبي بالأعمدة المعتمدة وبطاقات جوال، بنطاق رؤية الدور. */
export default function AppealsList() {
  const { user } = useAuth();
  const isMobile = useIsMobile();
  const role = user?.role;
  const hasFullAccess = hasFullAccessRole(role);
  const isHeadOrSubHead = isHeadOrSubHeadRole(role);
  const canSeeAssigned = hasFullAccess || isHeadOrSubHead;
  /** عدد أعمدة الجدول المعروضة فعلًا — يُشتق من HEAD_CELLS (+ المشروط) لصف الإجراءات (C17). */
  const colCount = HEAD_CELLS.length + (canSeeAssigned ? 1 : 0);

  const [query, setQuery] = useState('');
  const [status, setStatus] = useState<string>(APPEAL_STATUS_PENDING); // الافتراضي: المنظورة فقط (R6)
  const [page, setPage] = useState(1);
  const queryClient = useQueryClient();

  // `P6-01g/12` — القائمة عبر `TanStack Query`: المفتاح يحمل كل الفلاتر والصفحة معًا،
  // و`keepPreviousData` يُبقي الصفوف السابقة أثناء الفلترة/الترقيم (بلا وميض أو قفزة).
  const listQuery = useQuery({
    queryKey: ['appeals', 'list', query, status, page],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<AppealListPage>('/appeals', {
        signal,
        params: { q: query, status, page, perPage: 20 },
      });
      return data;
    },
    placeholderData: keepPreviousData,
  });

  const items = listQuery.data?.items ?? [];
  const total = listQuery.data?.totalCount ?? 0;
  const totalPages = listQuery.data?.totalPages ?? 1;
  const listError = listQuery.isError ? getApiErrorMessage(listQuery.error) : '';
  // فشل التحميل الأول (بلا بيانات) يحجب القائمة؛ وفشل إعادة جلب خلفية بعد نجاح
  // سابق لا يُسقط آخر صفوف صحيحة — يُنبَّه عنه فقط.
  const blockingError = Boolean(listError) && !listQuery.data;
  const backgroundError = Boolean(listError) && Boolean(listQuery.data);

  // نافذة الإجراءات المفتوحة على استئناف محدد (نموذج واحد في كل مرة).
  const [registrationTarget, setRegistrationTarget] = useState<AppealDto | null>(null);
  const [decideTarget, setDecideTarget] = useState<AppealDto | null>(null);
  const [strikeTarget, setStrikeTarget] = useState<AppealDto | null>(null);
  const [rotationTarget, setRotationTarget] = useState<AppealDto | null>(null);
  const [assignTarget, setAssignTarget] = useState<{ appeal: AppealDto; mode: 'assign' | 'transfer' } | null>(null);
  const [transferAllOpen, setTransferAllOpen] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);

  const refresh = () => {
    // نطاق القائمة وحده: إبطال ['appeals'] الأوسع كان يعلّم صفحات التفاصيل
    // والملف الأساسي فتُجلب بلا داعٍ بعد كل حفظ نافذة.
    void queryClient.invalidateQueries({ queryKey: ['appeals', 'list'] });
  };

  const isFollower = (a: AppealDto) => role === 'lawyer' && a.assignedLawyerId === user?.id;
  // سجل الأرقام (قراءة + تصحيح موضعي) متاح للمسند له في أي حالة — كـ«تعديل القيد»،
  // وزر «تدوير» يظهر فقط عند غياب هوية السنة الحالية (والخادم يحصره بالمنظور).
  const canOpenBaseHistory = (a: AppealDto) => isFollower(a);
  const canRotateAppeal = (a: AppealDto) => canOpenBaseHistory(a) && a.needsRotation;
  const canAssign = (a: AppealDto) => isHeadOrSubHead && a.status === APPEAL_STATUS_PENDING;

  const openAssign = (a: AppealDto) =>
    setAssignTarget({ appeal: a, mode: a.assignedLawyerId ? 'transfer' : 'assign' });

  /** خلايا الأفعال المشتركة بين الجدول والبطاقات. */
  function Actions({ a }: { a: AppealDto }) {
    return (
      <div className="flex flex-wrap gap-1.5">
        <Link
          to={`/appeals/${a.id}`}
          className="border border-gray-300 hover:bg-gray-50 rounded-lg px-3 py-2 min-h-11 inline-flex items-center text-xs text-gray-700"
        >
          التفاصيل
        </Link>
        {isFollower(a) && (
          <>
            <button
              type="button"
              onClick={() => setRegistrationTarget(a)}
              className="bg-gray-800 hover:bg-gray-700 text-white rounded-lg px-3 py-2 min-h-11 inline-flex items-center text-xs"
            >
              تعديل القيد
            </button>
            {a.status === APPEAL_STATUS_PENDING && (
              <>
                <button
                  type="button"
                  onClick={() => setDecideTarget(a)}
                  className="bg-brand-800 hover:bg-brand-700 text-white rounded-lg px-3 py-2 min-h-11 inline-flex items-center text-xs"
                >
                  حسم
                </button>
                <button
                  type="button"
                  onClick={() => setStrikeTarget(a)}
                  className="text-danger-700 hover:bg-danger-50 border border-danger-200 rounded-lg px-3 py-2 min-h-11 inline-flex items-center text-xs"
                >
                  مشطوب
                </button>
              </>
            )}
          </>
        )}
        {canRotateAppeal(a) && (
          <button
            type="button"
            onClick={() => setRotationTarget(a)}
            className="text-danger-700 border-danger-300 hover:bg-danger-50 rounded-lg px-3 py-2 min-h-11 inline-flex items-center text-xs border"
            aria-label={`تدوير رقم الأساس الاستئنافي للاستئناف رقم ${a.id}`}
          >
            تدوير
          </button>
        )}
        {/* الإسناد/النقل لرئيس القسم حصرًا على المنظور — يُخفى (لا يُعطَّل) لغيره. */}
        {canAssign(a) && (
          <button
            type="button"
            onClick={() => openAssign(a)}
            className="bg-gray-800 hover:bg-gray-700 text-white rounded-lg px-3 py-2 min-h-11 inline-flex items-center text-xs"
          >
            {a.assignedLawyerId ? 'نقل المحامي' : 'إسناد لمحامٍ'}
          </button>
        )}
      </div>
    );
  }

  /** رقم الأساس التفاعلي: يفتح سجل الأرقام للمسند له، ويبقى نصًا لغيره. */
  function BaseNumberAction({ a, className = '' }: { a: AppealDto; className?: string }) {
    const number = appealBaseNumberOf(a);
    if (!number) return <span className={`text-gray-500 ${className}`}>—</span>;

    const tone = a.needsRotation ? 'text-danger-600 font-bold' : 'text-gray-800';
    if (!canOpenBaseHistory(a)) {
      return <span className={`tabular-nums ${tone} ${className}`}>{number}</span>;
    }

    return (
      <button
        type="button"
        onClick={() => setRotationTarget(a)}
        aria-label={`رقم الأساس الاستئنافي ${number} — فتح سجل الأرقام للاستئناف رقم ${a.id}`}
        className={`tabular-nums font-medium underline-offset-2 hover:underline min-h-11 inline-flex items-center ${tone} ${className}`}
      >
        {number}
      </button>
    );
  }

  /** خلية «الأساس والنوع» المدمجة: الرقم (رابط سجل الأرقام للمسند له) وتحته النوع ثم الشارة. */
  function BaseNumberCell({ a }: { a: AppealDto }) {
    const badge = appealStatusBadge(a.status);
    return (
      <div className="flex flex-col gap-1 items-start">
        <BaseNumberAction a={a} />
        <span className="text-xs text-gray-500">{a.appealTypeLabel || '—'}</span>
        <span className={`rounded-full px-2 py-0.5 text-[11px] ${badge.cls}`}>{badge.text}</span>
      </div>
    );
  }

  return (
    <div className="max-w-7xl mx-auto">
      <div className="flex items-center justify-between gap-3 flex-wrap mb-4">
        <h2 className="text-xl md:text-2xl font-bold text-danger-800">الاستئنافات</h2>
        {isHeadOrSubHead && (
          <button
            type="button"
            onClick={() => setTransferAllOpen(true)}
            className="border border-gray-300 hover:bg-gray-50 rounded-lg px-4 py-2 text-sm text-gray-700 min-h-11"
          >
            نقل استئنافات محامٍ
          </button>
        )}
      </div>

      {/* البحث وفلتر الحالة */}
      <div className="flex flex-col sm:flex-row gap-2 sm:items-center mb-4">
        <label htmlFor="appeals-search" className="sr-only">بحث في الاستئنافات</label>
        <input
          id="appeals-search"
          type="search"
          value={query}
          onChange={(e) => { setQuery(e.target.value); setPage(1); }}
          placeholder="بحث باسم المستأنف أو المستأنف عليهم أو رقم الأساس…"
          autoComplete="off"
          className="w-full border border-gray-300 rounded-lg px-4 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-brand-500 min-h-11 bg-white"
        />
        <label htmlFor="appeals-status" className="sr-only">فلتر الحالة</label>
        <select
          id="appeals-status"
          value={status}
          onChange={(e) => { setStatus(e.target.value); setPage(1); }}
          className="border border-gray-300 rounded-lg px-3 py-2 text-sm bg-white text-gray-800 min-h-11 focus:outline-none focus:ring-2 focus:ring-brand-500"
        >
          {STATUS_FILTERS.map((s) => (
            <option key={s.value} value={s.value}>{s.label}</option>
          ))}
        </select>
      </div>

      {blockingError && (
        <div role="alert" className="bg-danger-50 border border-danger-200 rounded-xl px-4 py-3 text-sm text-danger-700 mb-4 flex items-center justify-between gap-3 flex-wrap">
          <span>{listError} — تعذر تحميل الاستئنافات.</span>
          <button
            type="button"
            onClick={() => { void listQuery.refetch(); }}
            className="min-h-11 px-4 rounded-lg border border-danger-300 hover:bg-danger-100 text-danger-900 font-medium"
          >
            إعادة المحاولة
          </button>
        </div>
      )}
      {backgroundError && (
        <div role="alert" className="bg-warning-50 border border-warning-200 rounded-xl px-4 py-3 text-sm text-warning-900 mb-4 flex items-center justify-between gap-3 flex-wrap">
          <span>{listError} — تُعرض آخر نتائج ناجحة.</span>
          <button
            type="button"
            onClick={() => { void listQuery.refetch(); }}
            className="min-h-11 px-4 rounded-lg border border-warning-300 hover:bg-warning-100 text-warning-900 font-medium"
          >
            إعادة المحاولة
          </button>
        </div>
      )}{notice && (
        <div role="status" className="bg-gray-50 border border-gray-200 rounded-xl px-4 py-3 text-sm text-gray-800 mb-4">
          {notice}
        </div>
      )}

      {!listQuery.isPending && !listQuery.isError && items.length === 0 && (
        <div className="bg-white rounded-xl shadow-sm border border-gray-100 px-6 py-10 text-center text-gray-500">
          لا توجد استئنافات مطابقة.
        </div>
      )}

      {/* الجدول المكتبي — يبقى معروضًا أثناء الفلترة وفشل إعادة الجلب الخلفية. */}
      {!isMobile && items.length > 0 && (
        <div className="bg-white rounded-xl shadow-sm border border-gray-100 overflow-x-auto">
          <table className="w-full text-right text-sm">
            <caption className="sr-only">قائمة الاستئنافات</caption>
            <thead>
              {/* (C2) لا عمود «إجراءات» — الأزرار في صف colSpan كامل العرض تحت كل عنصر. */}
              <tr className="border-b border-gray-200 text-gray-600">
                {HEAD_CELLS.map((h) => (
                  <th key={h} scope="col" className="px-2 py-3 font-medium">{h}</th>
                ))}
                {canSeeAssigned && <th scope="col" className="px-2 py-3 font-medium">المحامي المختص</th>}
              </tr>
            </thead>
            <tbody>
              {items.map((a) => (
                <Fragment key={a.id}>
                  <tr className="align-top hover:bg-gray-50/60">
                    <td className="px-2 py-3"><BaseNumberCell a={a} /></td>
                    <td className="px-2 py-3 text-gray-800 max-w-[150px] break-words">{a.appellateCourt || '—'}</td>
                    <td className="px-2 py-3 text-gray-800 max-w-[180px] break-words">
                      {a.partiesDegraded ? (
                        <span className="block w-fit text-[11px] px-2 py-0.5 rounded-full bg-warning-50 text-warning-700 border border-warning-200 mb-1">
                          بيانات أطراف تالفة
                        </span>
                      ) : null}
                      {appellantsText(a)}
                    </td>
                    <td className="px-2 py-3 text-gray-800 max-w-[160px] break-words">{firstAppellee(a)}</td>
                    <td className="px-2 py-3 text-gray-800 whitespace-nowrap tabular-nums">
                      {[a.documentEffectiveNumber ?? a.fileNumber, a.fileType, a.documentEffectiveYear ?? a.fileYear].filter(Boolean).join(' / ') || '—'}
                      {a.court && <span className="block text-xs text-gray-500 mt-0.5">{a.court}</span>}
                    </td>
                    <td className="px-2 py-3 text-gray-600 max-w-[200px] break-words">{truncate(a.appealedDecisionSummary || a.appealedDecisionText)}</td>
                    <td className="px-2 py-3">
                      <div className="flex flex-col gap-0.5 items-start">
                        <span className="tabular-nums text-gray-800">{a.decisionNumber || '—'}</span>
                        <span className="text-xs text-gray-500 whitespace-nowrap tabular-nums">{formatDate(a.decisionDate, '—')}</span>
                      </div>
                    </td>
                    <td className="px-2 py-3 text-gray-600 max-w-[200px] break-words" dir="auto">{truncate(a.decisionRuling)}</td>
                    <td className="px-2 py-3 whitespace-nowrap">
                      <span className={appealOutcomeCls(a.outcome)}>{appealOutcomeLabel(a.outcome)}</span>
                    </td>
                    {canSeeAssigned && (
                      <td className="px-2 py-3 text-gray-800 max-w-[140px] break-words">{a.assignedLawyerName || <span className="text-gray-500">—</span>}</td>
                    )}
                  </tr>
                  {/* صف الإجراءات الأفقي: فاصل علوي خفيف وفاصل سفلي قوي يفصل الكتل (R2). */}
                  <tr className="border-b-2 border-gray-200 bg-gray-50/50">
                    <td colSpan={colCount} className="px-2 py-2">
                      <Actions a={a} />
                    </td>
                  </tr>
                </Fragment>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {/* بطاقات الجوال */}
      {isMobile && items.length > 0 && (
        <ul className="space-y-3">
          {items.map((a) => {
            const badge = appealStatusBadge(a.status);
            return (
              <li key={a.id} className="bg-white rounded-xl shadow border border-gray-100 p-4 space-y-2">
                <div className="flex items-start justify-between gap-2">
                  <div className="flex flex-wrap items-center gap-1.5">
                    <span className={`rounded-full px-2 py-0.5 text-[11px] ${badge.cls}`}>{badge.text}</span>
                    <span className={`text-xs font-semibold ${appealOutcomeCls(a.outcome)}`}>
                      {appealOutcomeLabel(a.outcome) !== '—' ? appealOutcomeLabel(a.outcome) : ''}
                    </span>
                  </div>
                  <div className="flex flex-col items-end gap-0.5 min-w-0">
                    <BaseNumberAction a={a} className="text-sm" />
                    <span className="text-[11px] text-gray-500">{a.appealTypeLabel || '—'}</span>
                  </div>
                </div>
                <p className="text-gray-900 font-medium break-words">
                  {a.partiesDegraded ? (
                    <span className="text-[11px] font-normal px-2 py-0.5 rounded-full bg-warning-50 text-warning-700 border border-warning-200 ml-1">
                      بيانات أطراف تالفة
                    </span>
                  ) : null}
                  {appellantsText(a)}
                </p>
                <p className="text-xs text-gray-600">ضد: {firstAppellee(a)}</p>
                <p className="text-xs text-gray-600">
                  {[a.documentEffectiveNumber ?? a.fileNumber, a.fileType, a.documentEffectiveYear ?? a.fileYear].filter(Boolean).join(' / ') || '—'}
                  {a.court ? ` · ${a.court}` : ''}
                </p>
                {a.appellateCourt && <p className="text-xs text-gray-600">المحكمة الناظرة: {a.appellateCourt}</p>}
                {canSeeAssigned && (
                  <p className="text-xs text-gray-600">المحامي المختص: {a.assignedLawyerName || '—'}</p>
                )}
                {(a.decisionNumber || a.decisionRuling) && (
                  <p className="text-xs text-gray-600 break-words">
                    الحسم: {a.decisionNumber || '—'}
                    {a.decisionDate ? ` · ${formatDate(a.decisionDate)}` : ''}
                    {a.decisionRuling ? ` — ${truncate(a.decisionRuling, 60)}` : ''}
                  </p>
                )}
                <div className="pt-1 border-t border-gray-100"><Actions a={a} /></div>
              </li>
            );
          })}
        </ul>
      )}

      {/* الترقيم */}
      {totalPages > 1 && (
        <nav aria-label="ترقيم الاستئنافات" aria-busy={listQuery.isFetching} className="flex items-center justify-center gap-3 mt-5">
          <button
            type="button"
            onClick={() => setPage((p) => Math.max(1, p - 1))}
            disabled={page <= 1 || listQuery.isFetching}
            className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11 disabled:opacity-40"
          >
            السابق
          </button>
          <span className="text-sm text-gray-600 tabular-nums">
            صفحة {page} من {totalPages} ({total} استئناف)
          </span>
          <button
            type="button"
            onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
            disabled={page >= totalPages || listQuery.isFetching}
            className="border border-gray-300 rounded-lg px-4 py-2 text-sm text-gray-700 hover:bg-gray-50 min-h-11 disabled:opacity-40"
          >
            التالي
          </button>
        </nav>
      )}

      {/* نوافذ الإجراءات */}
      {registrationTarget && (
        <AppealRegistrationModal
          appeal={registrationTarget}
          onClose={() => setRegistrationTarget(null)}
          onSaved={() => { setRegistrationTarget(null); setNotice('تم تحديث قيد الاستئناف.'); refresh(); }}
        />
      )}
      {decideTarget && (
        <DecideAppealModal
          appeal={decideTarget}
          onClose={() => setDecideTarget(null)}
          onSaved={() => { setDecideTarget(null); setNotice('تم حسم الاستئناف وإشعار محامي الملف الأساس.'); refresh(); }}
        />
      )}
      {strikeTarget && (
        <StrikeAppealModal
          appeal={strikeTarget}
          onClose={() => setStrikeTarget(null)}
          onSaved={() => { setStrikeTarget(null); setNotice('تم شطب الاستئناف.'); refresh(); }}
        />
      )}
      {rotationTarget && (
        <AppealRotationModal
          appeal={rotationTarget}
          onClose={() => setRotationTarget(null)}
          onSaved={() => { setRotationTarget(null); setNotice('تم تحديث سجل أرقام الأساس الاستئنافي.'); refresh(); }}
          onCorrected={() => { setNotice('تم تصحيح رقم الأساس الاستئنافي.'); refresh(); }}
        />
      )}
      {assignTarget && (
        <AssignAppealModal
          appeal={assignTarget.appeal}
          mode={assignTarget.mode}
          onClose={() => setAssignTarget(null)}
          onDone={(name) => {
            setAssignTarget(null);
            setNotice(`تمت العملية وسيصل تنبيه إلى ${name}.`);
            refresh();
          }}
        />
      )}
      {transferAllOpen && (
        <TransferAllAppealsModal
          onClose={() => setTransferAllOpen(false)}
          onTransferred={(count) => {
            setTransferAllOpen(false);
            setNotice(`تم نقل ${count} استئنافًا.`);
            refresh();
          }}
        />
      )}
    </div>
  );
}
