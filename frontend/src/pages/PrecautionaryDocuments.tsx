import ArchivedDocumentsList, { type ArchivedDocumentsListConfig } from '../components/ArchivedDocumentsList';
import {
  CONTRACT_TYPE_PRECAUTIONARY,
  contractTypeDisplayLabel,
  normalizePrecautionaryType,
} from '../utils/contractType';
import {
  EXEC_STATUS_PRECAUTIONARY_EXECUTED,
  getDocumentBadge,
} from '../utils/documentStatus';
import { fullName } from '../utils/documentDisplay';
import { formatDate } from '../utils/dates';

/** صفحة «الحجوز الاحتياطية»: صفحة أرشيفية مستقلة لقرارات الحجز الاحتياطي بكل حالاتها. */
export default function PrecautionaryDocuments() {
  const config: ArchivedDocumentsListConfig = {
    title: 'الحجوز الاحتياطية',
    searchPlaceholder: 'بحث في الحجوز الاحتياطية…',
    emptyText: 'لا توجد حجوز احتياطية',
    showBackLink: true,
    fetchEndpoint: '/documents/list',
    extraQueryParams: { contractTypeSelector: CONTRACT_TYPE_PRECAUTIONARY },
    dateColumnHeader: 'تاريخ التسجيل',
    dateCell: (d) => formatDate(d.registrationDate, '—'),
    cardTopRight: (d) => {
      const badge = getDocumentBadge(d);
      return <span className={`text-xs px-2 py-1 rounded-full shrink-0 ${badge.cls}`}>{badge.text}</span>;
    },
    cardBottomExtra: (d) => (
      <div className="text-xs text-gray-500 mt-1 space-y-0.5">
        <p>
          نوع السند: {contractTypeDisplayLabel(d.contractTypeSelector)} — نوع الحجز:{' '}
          {normalizePrecautionaryType(d.precautionaryType) || '—'}
        </p>
        {d.execStatus === EXEC_STATUS_PRECAUTIONARY_EXECUTED && (
          <p>تاريخ التنفيذ: {formatDate(d.precautionaryExecutionDate, '—')}</p>
        )}
      </div>
    ),
    rowMeta: (d) => (
      <span className="text-[11px] px-2 py-0.5 rounded-full bg-gray-100 text-gray-700">
        {normalizePrecautionaryType(d.precautionaryType) || '—'}
      </span>
    ),
    tableRowMeta: (d) => {
      const badge = getDocumentBadge(d);
      return (
        <span className="inline-flex flex-wrap items-center gap-1.5">
          <span className={`text-[11px] px-2 py-0.5 rounded-full ${badge.cls}`}>{badge.text}</span>
          {d.execStatus === EXEC_STATUS_PRECAUTIONARY_EXECUTED && (
            <span className="text-[11px] text-gray-600 tabular-nums">
              تاريخ التنفيذ: {formatDate(d.precautionaryExecutionDate, '—')}
            </span>
          )}
        </span>
      );
    },
    displayName: fullName,
    linkToDocument: true,
    canRestore: false,
    restorationFilter: false,
    restorationBadge: false,
  };

  return <ArchivedDocumentsList config={config} />;
}
