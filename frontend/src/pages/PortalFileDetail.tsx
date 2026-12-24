import { useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api, getApiErrorMessage } from '../api/client';
import { normalizeDocumentResponse } from '../utils/apiNormalization';
import { getDocumentBadge } from '../utils/documentStatus';
import { isExecutedLike } from '../utils/documentDisplay';
import { isPrecautionaryContract } from '../utils/contractType';
import RestorationBadge from '../components/RestorationBadge';
import { useIsMobile } from '../hooks/useMediaQuery';
import { rovingTabIndex, useTabListKeyboard } from '../hooks/useTabListKeyboard';
import { executedTitle } from '../components/view/viewTitle';
import { fullName, identityFileNumber } from '../components/view/viewFormat';
import { SectionCard } from '../components/view/SectionCard';
import { PartiesCard } from '../components/view/PartiesCard';
import { FileDataCard } from '../components/view/FileDataCard';
import { ExecutoryDocumentCard } from '../components/view/ExecutoryDocumentCard';
import { AssetsSection } from '../components/view/AssetsSection';
import { OccurrencesCard } from '../components/view/OccurrencesCard';
import { OccurrencesModal } from '../components/view/OccurrencesModal';
import { StatusCard } from '../components/view/StatusCard';
import { PartyDetailsModal } from '../components/view/PartyDetailsModal';
import { InterventionDetailsModal } from '../components/view/InterventionDetailsModal';
import { TransferHistoryModal } from '../components/view/TransferHistoryModal';
import type { PartyModal } from '../components/view/viewTypes';
import { DelegationsCard } from '../components/delegation/DelegationsCard';
import { SourceFileInfoCard } from '../components/delegation/SourceFileInfoCard';
import { DelegationStatusCard } from '../components/delegation/DelegationStatusCard';
import AppealInfoModal from '../components/appeal/AppealInfoModal';
import BaseNumbersModal from '../components/BaseNumbersModal';
import { PortalExecutionActionsCard } from '../components/portal/PortalExecutionActionsCard';
import type {
  AppealDto,
  DelegationDto,
  DocumentInterventionDto,
  DocumentResponse,
  PortalExecutionActionDto,
} from '../types';

/**
 * تفاصيل قرائية لملف داخل نطاق بوابة مندوب الجهة — مرآة قرائية لصفحة المحامي
 * (DocumentView) وفق خطة PORTAL_FILE_DETAIL_MIRROR_PLAN: البطاقات السبع + «الإجراءات
 * التنفيذية» (action فقط) والنوافذ، بلا أي زر فعل (ق1–ق10). كل نقاط الجلب ضمن
 * /api/portal* والمسموح بها لبند المسرّح، والنوافذ تُفتح من بيانات الاستجابة نفسها.
 */
/**
 * شريط أعطال موحّد لأقسام الملف الفرعية (الإنابات/وقوعات الاستئنافات/الإجراءات): يمنع
 * الفراغ الكاذب عند تعثر الشبكة (يُبنى عليه قرار)، ويُعيد المحاولة عبر «refetch».
 */
function PortalRetryBar({ message, onRetry }: { message: string; onRetry: () => void }) {
  return (
    <div
      role="alert"
      className="bg-warning-50 border border-warning-200 rounded-xl px-4 py-3 text-sm text-warning-800 flex items-center justify-between gap-3 flex-wrap"
    >
      <span>{message}</span>
      <button
        type="button"
        onClick={onRetry}
        className="min-h-11 px-4 rounded-lg border border-warning-300 hover:bg-warning-100 text-warning-900 font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-warning-500"
      >
        إعادة المحاولة
      </button>
    </div>
  );
}

type DocumentTabId = 'info' | 'security' | 'delegations' | 'status';

/** ترتيب تبويبات الجوال — مصدر واحد للعرض والتنقّل (بادئة معرّف مستقلة عن صفحة الملف). */
const DOCUMENT_TAB_IDS: readonly DocumentTabId[] = ['info', 'security', 'delegations', 'status'];

export default function PortalFileDetail() {
  const { id } = useParams();
  const isMobile = useIsMobile();
  const [activeTab, setActiveTab] = useState<'info' | 'security' | 'delegations' | 'status'>('info');

  // تنقّل التبويبات بلوحة المفاتيح (WAI-ARIA، RTL: السهم الأيسر «التالي») — قبل أي return
  // مبكر ليبقى ترتيب الخطافات ثابتًا.
  const onTabKeyDown = useTabListKeyboard({
    ids: DOCUMENT_TAB_IDS,
    activeId: activeTab,
    onSelect: setActiveTab,
    tabId: (tab) => `portal-document-tab-${tab}`,
  });
  const [partyModal, setPartyModal] = useState<PartyModal | null>(null);
  const [interventionModal, setInterventionModal] = useState<DocumentInterventionDto | null>(null);
  const [historyOpen, setHistoryOpen] = useState(false);
  const [assignmentsOpen, setAssignmentsOpen] = useState(false);
  const [occurrencesOpen, setOccurrencesOpen] = useState(false);
  const [infoAppeal, setInfoAppeal] = useState<AppealDto | null>(null);
  // القسم الذي أُعيدت محاولة تحميله يدويًا: يُبقي شريط إعادة المحاولة مثبتًا أثناء
  // إعادة الجلب (فلا يضيع التركيز)، وينقل التركيز إلى القسم عند نجاحها.
  const [retryingSection, setRetryingSection] = useState<'delegations' | 'appeals' | 'actions' | null>(null);
  const delegationsGroupRef = useRef<HTMLDivElement>(null);
  const appealsGroupRef = useRef<HTMLDivElement>(null);
  const actionsGroupRef = useRef<HTMLDivElement>(null);

  // `P6-01g/10` — استعلامات البوابة عبر `TanStack Query`. مفاتيح الهوية تحمل `id`
  // فلا تُعرض بيانات ملف سابق تحت عنوان جديد، ومفتاح الملف نفسه مشترك مع صفحة
  // المراسلات (`['portal','file', id]`) فالتنقل بينهما لا يكرر الجلب.
  const docQuery = useQuery({
    queryKey: ['portal', 'file', id],
    enabled: Boolean(id),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<DocumentResponse>(`/portal/files/${id}`, { signal });
      return normalizeDocumentResponse(data);
    },
  });
  const delegationsQuery = useQuery({
    queryKey: ['portal', 'file', id, 'delegations'],
    enabled: Boolean(id),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<DelegationDto[]>(`/portal/files/${id}/delegations`, { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  // تفاصيل استئنافات الملف كاملة (رأي المحامي مصفَّر خلفيًا — ق10) لنافذة الاستئناف.
  const appealsQuery = useQuery({
    queryKey: ['portal', 'file', id, 'appeals'],
    enabled: Boolean(id),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<AppealDto[]>(`/portal/files/${id}/appeals/details`, { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const actionsQuery = useQuery({
    queryKey: ['portal', 'file', id, 'execution-actions'],
    enabled: Boolean(id),
    queryFn: async ({ signal }) => {
      const { data } = await api.get<PortalExecutionActionDto[]>(
        `/portal/files/${id}/execution-actions`,
        { signal },
      );
      return Array.isArray(data) ? data : [];
    },
  });

  const doc = docQuery.data ?? null;
  const delegations = delegationsQuery.data ?? [];
  const appeals = appealsQuery.data ?? [];
  const executionActions = actionsQuery.data ?? [];
  const docError = docQuery.isError ? getApiErrorMessage(docQuery.error) : '';
  const delegationsError = delegationsQuery.isError
    ? getApiErrorMessage(delegationsQuery.error)
    : '';
  const appealsError = appealsQuery.isError ? getApiErrorMessage(appealsQuery.error) : '';
  const actionsError = actionsQuery.isError ? getApiErrorMessage(actionsQuery.error) : '';
  const delegationsLoading = delegationsQuery.isFetching && delegations.length === 0;

  // بعد نجاح إعادة محاولة يدوية: انقل التركيز إلى القسم المعاد تحميله ليُعلن محتواه
  // لقارئ الشاشة بدل ضياعه مع اختفاء الشريط — يعمل فقط عند قدوم النجاح بعد نقرة
  // (retryingSection مضبوط)، فلا يسرق التركيز عند التحميل الأولي أبدًا.
  const delegationsQuiet = !delegationsQuery.isError && !delegationsQuery.isFetching;
  const appealsQuiet = !appealsQuery.isError && !appealsQuery.isFetching;
  const actionsQuiet = !actionsQuery.isError && !actionsQuery.isFetching;
  useEffect(() => {
    if (!retryingSection) return;
    const ready =
      retryingSection === 'delegations'
        ? delegationsQuiet
        : retryingSection === 'appeals'
          ? appealsQuiet
          : actionsQuiet;
    if (!ready) return;
    setRetryingSection(null);
    const el =
      retryingSection === 'delegations'
        ? delegationsGroupRef.current
        : retryingSection === 'appeals'
          ? appealsGroupRef.current
          : actionsGroupRef.current;
    el?.focus();
  }, [retryingSection, delegationsQuiet, appealsQuiet, actionsQuiet]);

  // خطأ التحميل الأول (بلا بيانات) يمنع العرض كاملًا؛ أما فشل إعادة جلب خلفية بعد
  // نجاح سابق فلا يُسقط آخر بيانات ناجحة — يُنبَّه عنه بشريط غير حاجب.
  if (docError && !doc) {
    return (
      <div className="max-w-3xl mx-auto" role="alert">
        <p className="text-danger-600 mb-4">{docError}</p>
        <div className="flex gap-3 flex-wrap">
          <button
            type="button"
            onClick={() => { void docQuery.refetch(); }}
            className="min-h-11 px-4 rounded-lg border border-danger-300 hover:bg-danger-50 text-danger-800 font-medium focus:outline-none focus-visible:ring-2 focus-visible:ring-danger-500"
          >
            إعادة المحاولة
          </button>
          <Link
            to="/portal/files"
            className="text-gray-700 hover:bg-gray-50 rounded-lg px-3 py-2 min-h-11 inline-block"
          >
            رجوع إلى الملفات التنفيذية
          </Link>
        </div>
      </div>
    );
  }

  if (!doc) {
    return <div className="max-w-3xl mx-auto text-gray-500 text-sm">جارِ التحميل…</div>;
  }

  const isExecuted = isExecutedLike(doc.generalEntitySide);
  const isPrecautionary = isPrecautionaryContract(doc.contractTypeSelector);
  const statusBadge = getDocumentBadge(doc);
  const debtorFullName = fullName({
    name: doc.borrowerName,
    father: doc.borrowerFather,
    family: doc.borrowerFamily,
  });
  const title = isExecuted ? executedTitle(doc) : debtorFullName || doc.documentType || `مستند #${doc.id}`;
  const modalTitle = debtorFullName || doc.documentType || `مستند #${doc.id}`;

  // الإنابة: الملف المناب يعرض «معلومات الملف المنيب» (إنابته الخاصة)، والملف المنيب
  // يعرض «تشعبات الملف» (إناباته الصادرة) — من نقطة الإنابات نفسها (مرآة DocumentView).
  const delegationOfThisFile = delegations.find((d) => d.targetDocumentId === doc.id);
  // «تشعبات الملف» تظهر فقط عند وجود إنابات (للمندوب canCreate=false دائمًا — ف10).
  const showDelegationsCard = !isPrecautionary && delegations.length > 0;
  // ف9: OccurrencesCard تُرجع null عند الفراغ التام — نعرض بدلًا بطاقة فراغ صريحة.
  const hasOccurrencesPanel =
    (doc.occurrences?.length ?? 0) > 0 || Boolean(doc.struckOffDate) || appeals.length > 0;

  const infoPanel = (
    <>
      <PartiesCard doc={doc} onOpen={setPartyModal} onOpenIntervention={setInterventionModal} />
      <FileDataCard
        doc={doc}
        isLawyer={false}
        showBranch={false}
        showLawyer={true}
        canViewChanges={false}
        onOpenBaseNumbers={() => setHistoryOpen(true)}
        onOpenAssignments={() => setAssignmentsOpen(true)}
        onOpenChanges={() => {}}
      />
    </>
  );

  const securityPanel = (
    <>
      <ExecutoryDocumentCard doc={doc} isMirror={doc.sourceDelegationId != null} />
      {!isPrecautionary && delegationOfThisFile && (
        <DelegationStatusCard doc={doc} delegationId={delegationOfThisFile.id} />
      )}
      {!isExecuted && !delegationOfThisFile && (
        <AssetsSection doc={doc} delegations={delegations} />
      )}
    </>
  );

  const delegationsPanel = (
    <>
      {!isPrecautionary && (
        <div ref={delegationsGroupRef} tabIndex={-1} role="group" aria-label="قسم الإنابات">
          {delegationOfThisFile ? (
            <SourceFileInfoCard delegation={delegationOfThisFile} />
          ) : delegationsError || (retryingSection === 'delegations' && delegationsQuery.isFetching) ? (
            <PortalRetryBar
              message="تعذر تحميل الإنابات — تفقّد الاتصال وأعد المحاولة."
              onRetry={() => {
                setRetryingSection('delegations');
                void delegationsQuery.refetch();
              }}
            />
          ) : (
            showDelegationsCard && (
              <DelegationsCard
                delegations={delegations}
                canCreate={false}
                currentUserId={undefined}
                onCreate={() => {}}
                onEdit={() => {}}
                onDelete={() => {}}
                sourceAssets={doc.assets}
                delegationsLoading={delegationsLoading}
              />
            )
          )}
        </div>
      )}
      <div ref={appealsGroupRef} tabIndex={-1} role="group" aria-label="قسم الوقوعات والاستئنافات">
        {appealsError || (retryingSection === 'appeals' && appealsQuery.isFetching) ? (
          <PortalRetryBar
            message="تعذر تحميل الوقوعات والاستئنافات — تفقّد الاتصال وأعد المحاولة."
            onRetry={() => {
              setRetryingSection('appeals');
              void appealsQuery.refetch();
            }}
          />
        ) : hasOccurrencesPanel ? (
          <OccurrencesCard
            doc={doc}
            appeals={appeals}
            onOpen={() => setOccurrencesOpen(true)}
            onOpenAppeal={setInfoAppeal}
            onOpenIntervention={setInterventionModal}
          />
        ) : (
          <SectionCard title="وقوعات الملف">
            <p className="text-gray-400 text-sm">لا توجد وقوعات أو استئنافات على هذا الملف</p>
          </SectionCard>
        )}
      </div>
    </>
  );

  const statusPanel = (
    <>
      <StatusCard
        doc={doc}
        canChangeStatus={false}
        onOpenStatus={() => {}}
        canCompleteDelegation={false}
        onCompleteDelegation={() => {}}
        delegationSourceLabel={isPrecautionary ? null : delegationOfThisFile?.sourceDocumentLabel ?? null}
      />
      <div ref={actionsGroupRef} tabIndex={-1} role="group" aria-label="قسم الإجراءات التنفيذية">
        {actionsError || (retryingSection === 'actions' && actionsQuery.isFetching) ? (
          <PortalRetryBar
            message="تعذر تحميل الإجراءات التنفيذية — تفقّد الاتصال وأعد المحاولة."
            onRetry={() => {
              setRetryingSection('actions');
              void actionsQuery.refetch();
            }}
          />
        ) : (
          <PortalExecutionActionsCard actions={executionActions} loading={actionsQuery.isFetching} />
        )}
      </div>
    </>
  );

  const tabs = [
    { id: 'info', label: 'المعلومات', panel: infoPanel },
    { id: 'security', label: 'السند والأموال', panel: securityPanel },
    {
      id: 'delegations',
      label: isPrecautionary ? 'وقوعات الملف' : 'الإنابات والوقوعات',
      panel: delegationsPanel,
    },
    { id: 'status', label: 'الحالة', panel: statusPanel },
  ] as const;

  return (
    <div className="max-w-6xl mx-auto">
      <Link
        to="/portal/files"
        className="inline-block text-gray-700 hover:bg-gray-50 rounded-lg px-3 py-2 min-h-11 mb-4"
      >
        ← رجوع إلى الملفات التنفيذية
      </Link>

      {docError && (
        <div
          role="alert"
          className="mb-4 rounded-xl border border-warning-200 bg-warning-50 px-4 py-3 text-sm text-warning-900"
        >
          {docError} — تُعرض آخر نسخة ناجحة من الملف.
        </div>
      )}

      <div className="sticky top-0 z-30 bg-white/95 backdrop-blur border-b border-gray-200 rounded-b-xl shadow-sm px-4 py-3 mb-5">
        <div className="flex items-center justify-between gap-3 flex-wrap">
          <h2 className="text-xl md:text-2xl font-bold text-gray-800 flex items-center gap-3 min-w-0">
            <span className={`rounded-full px-3 py-1 text-sm ${statusBadge.cls}`}>
              {statusBadge.text}
            </span>
            <RestorationBadge side={doc.generalEntitySide} />
            <span className="min-w-0 truncate">{title}</span>
          </h2>
          <div className="flex gap-2 flex-wrap">
            {/* زر «مراسلات»: انتقال لصفحة مراسلات الملف المستقلة (لا تمرير — البطاقة حُذفت). */}
            <Link
              to={`/portal/files/${id}/correspondence`}
              className="bg-gray-800 hover:bg-gray-700 text-white rounded-lg px-4 py-2 text-sm inline-flex items-center min-h-11 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-700"
            >
              مراسلات
            </Link>
          </div>
        </div>

        {/* شريط الهوية: بطاقات الملف الأساسية (رقم/سنة مدمجان + نوع + دائرة) لقراءة فورية أثناء التمرير. */}
        <dl className="mt-3 flex flex-wrap gap-2 text-sm">
          <div className="inline-flex items-baseline gap-1.5 rounded-lg bg-brand-50 border border-brand-200 px-3 py-1.5">
            <dt className="text-xs text-brand-800 font-medium">رقم الملف والسنة</dt>
            <dd dir="ltr" className="text-gray-800 font-semibold tabular-nums isolate">
              {identityFileNumber(doc)}
            </dd>
          </div>
          <div className="inline-flex items-baseline gap-1.5 rounded-lg bg-gray-50 border border-gray-200 px-3 py-1.5">
            <dt className="text-xs text-gray-500 font-medium">نوع الملف</dt>
            <dd className="text-gray-800 font-semibold">{(doc.fileType ?? '').trim()}</dd>
          </div>
          <div className="inline-flex items-baseline gap-1.5 rounded-lg bg-gray-50 border border-gray-200 px-3 py-1.5">
            <dt className="text-xs text-gray-500 font-medium">الدائرة</dt>
            <dd className="text-gray-800 font-semibold">{doc.court || '—'}</dd>
          </div>
        </dl>
      </div>

      {isMobile ? (
        <div>
          <div
            role="tablist"
            aria-label="أقسام الملف"
            className="flex gap-2 overflow-x-auto pb-1 mb-4 -mx-1 px-1"
            onKeyDown={onTabKeyDown}
          >
            {tabs.map((t) => (
              <button
                key={t.id}
                type="button"
                role="tab"
                id={`portal-document-tab-${t.id}`}
                aria-selected={activeTab === t.id}
                // اللوحة غير النشطة غير مُصيَّرة (لوحة واحدة فقط)، فلا `aria-controls` إلى معرّف غائب.
                aria-controls={activeTab === t.id ? `portal-document-panel-${t.id}` : undefined}
                tabIndex={rovingTabIndex(activeTab === t.id)}
                onClick={() => setActiveTab(t.id)}
                className={`shrink-0 min-h-11 px-4 rounded-lg text-sm font-medium transition-colors ${
                  activeTab === t.id
                    ? 'bg-brand-900 text-white'
                    : 'bg-white border border-gray-300 text-gray-800 hover:bg-gray-50'
                }`}
              >
                {t.label}
              </button>
            ))}
          </div>
          <div
            role="tabpanel"
            id={`portal-document-panel-${activeTab}`}
            aria-labelledby={`portal-document-tab-${activeTab}`}
          >
            {tabs.find((t) => t.id === activeTab)?.panel}
          </div>
        </div>
      ) : (
        <>
          <div className="grid md:grid-cols-3 gap-5 items-stretch">
            <div className="flex flex-col gap-5 min-w-0">{infoPanel}</div>
            <div className="flex flex-col gap-5 min-w-0">{securityPanel}</div>
            <div className="flex flex-col gap-5 min-w-0">{delegationsPanel}</div>
          </div>
          <div className="mt-6 flex flex-col gap-5">{statusPanel}</div>
        </>
      )}

      {partyModal && <PartyDetailsModal modal={partyModal} onClose={() => setPartyModal(null)} />}

      {interventionModal && (
        <InterventionDetailsModal
          intervention={interventionModal}
          onClose={() => setInterventionModal(null)}
        />
      )}

      {historyOpen && id !== undefined && (
        <BaseNumbersModal
          documentId={Number(id)}
          documentTitle={modalTitle}
          fileType={doc.fileType}
          fetchUrl={`/portal/files/${id}/base-numbers`}
          onClose={() => setHistoryOpen(false)}
        />
      )}

      {assignmentsOpen && (
        <TransferHistoryModal
          assignments={doc.assignments ?? []}
          onClose={() => setAssignmentsOpen(false)}
        />
      )}

      {occurrencesOpen && (
        <OccurrencesModal
          documentTitle={modalTitle}
          occurrences={doc.occurrences ?? []}
          interventions={doc.interventions ?? []}
          onOpenIntervention={(intervention) => {
            setOccurrencesOpen(false);
            setInterventionModal(intervention);
          }}
          onClose={() => setOccurrencesOpen(false)}
        />
      )}

      <AppealInfoModal appeal={infoAppeal} hideOpinion onClose={() => setInfoAppeal(null)} />

      <p className="mt-4 text-xs text-gray-400">عرض قرائي عبر بوابة الجهة العامة.</p>
    </div>
  );
}