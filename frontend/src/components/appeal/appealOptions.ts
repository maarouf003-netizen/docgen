import { isExecutedLike, isIntervener } from '../../utils/documentDisplay';
import { APPEAL_DIRECTION_APPELLANTS } from '../../utils/appealStatus';
import type {
  AppealDirection,
  DocumentResponse,
  ExecutedNaturalPersonDto,
  ExecutionApplicantDto,
  HeirDto,
} from '../../types';

/** خيار المستأنف المحسوب من أطراف الملف الأساس. */
export interface AppellantOption {
  kind: string;
  partyId: number;
  name: string;
}

function triple(...parts: Array<string | null | undefined>): string {
  return parts
    .map((p) => p?.trim())
    .filter((p): p is string => Boolean(p))
    .join(' ');
}

/** ورثة المقترض والكفلاء (الاسم ثلاثي بصيغة `name`/`father`/`family`). */
function plainHeirOptions(owners: Array<{ heirs?: HeirDto[] | null }>): AppellantOption[] {
  return owners.flatMap((owner) =>
    (owner.heirs ?? []).map((h) => ({
      kind: 'heir',
      partyId: h.id ?? 0,
      name: triple(h.name, h.father, h.family),
    })),
  );
}

/** طالب التنفيذ كطرف (اسم ثلاثي أو ممثله القانوني). */
function executionApplicantOption(applicant: ExecutionApplicantDto): AppellantOption {
  return {
    kind: 'execution-applicant',
    partyId: applicant.id ?? 0,
    name: triple(applicant.name, applicant.father, applicant.family) || applicant.legalRepresentative || '—',
  };
}

/** المنفذ عليه الطبيعي كطرف. */
function executedNaturalOption(person: ExecutedNaturalPersonDto): AppellantOption {
  return { kind: 'executed-natural', partyId: person.id ?? 0, name: triple(person.name, person.father, person.family) };
}

/** الجهات العامة المنفذ عليها. */
function executedPublicOptions(doc: DocumentResponse): AppellantOption[] {
  return (doc.executedPublicEntities ?? []).map((e) => ({
    kind: 'executed-public',
    partyId: e.id ?? 0,
    name: e.entityName ?? '—',
  }));
}

/** الجهات العامة طالبة التنفيذ. */
function applicantEntityOptions(doc: DocumentResponse): AppellantOption[] {
  return (doc.applicantPublicEntities ?? []).map((e) => ({
    kind: 'applicant-entity',
    partyId: e.id ?? 0,
    name: e.name ?? '—',
  }));
}

/**
 * أطراف «الجهة العامة طالبة تنفيذ»: المقترض (إن لم يُستبدل بورثته) والكفلاء الأحياء
 * وورثة الجميع — مرآة `BuildOptions`/`BuildAllParties` في الخلفية.
 */
function borrowerPartyOptions(doc: DocumentResponse): AppellantOption[] {
  const borrowerHeirs = doc.borrowerHeirs ?? [];
  const guarantors = doc.guarantors ?? [];
  return [
    ...(borrowerHeirs.length === 0
      ? [{
          kind: 'borrower',
          partyId: doc.id,
          name:
            triple(doc.borrowerName, doc.borrowerFather, doc.borrowerFamily) ||
            doc.borrowerRepresentativeName ||
            'المقترض',
        }]
      : []),
    ...guarantors
      .filter((g) => (g.heirs ?? []).length === 0)
      .map((g) => ({
        kind: 'guarantor',
        partyId: g.id ?? 0,
        name: triple(g.name, g.father, g.family),
      })),
    ...plainHeirOptions([{ heirs: borrowerHeirs }, ...guarantors]),
  ];
}

/** المتدخلون وأوراثهم كأطراف استئناف (تُضاف لكل الاتجاهات كما في الخلفية). */
function interventionOptions(doc: DocumentResponse): AppellantOption[] {
  return (doc.interventions ?? []).flatMap((i) => [
    // المتدخل المتوفى يُستبدل بورثته (لا يظهر اسمه كطرف مستقل).
    ...(i.heirs ?? []).length === 0
      ? [{
          kind: 'intervention',
          partyId: i.id ?? 0,
          name:
            i.nature === 'natural'
              ? triple(i.name, i.father, i.family) || i.representativeName || '—'
              : i.entityName ?? '—',
        }]
      : [],
    ...(i.heirs ?? []).map((h) => ({
      kind: 'intervention-heir',
      partyId: h.id ?? 0,
      name: triple(h.name, h.father, h.family),
    })),
  ]);
}

/** خيارات الجهة العامة طالبة التدخل في ملف «الجهة العامة متدخلة». */
function intervenerEntityOptions(doc: DocumentResponse): AppellantOption[] {
  return (doc.intervenerPublicEntities ?? []).map((e) => ({
    kind: 'intervener-entity',
    partyId: e.id ?? 0,
    name: e.name ?? '—',
  }));
}

/** خيارات الأطراف الأصلية (طالب/منفذ عليه) في ملف «الجهة العامة متدخلة». */
function intervenerOriginalOptions(doc: DocumentResponse): AppellantOption[] {
  return (doc.intervenerParties ?? []).map((p) => {
    const name =
      p.nature === 'natural'
        ? triple(p.name, p.father, p.family) || p.representativeName || '—'
        : p.name ?? '—';
    return {
      kind: p.nature === 'public' ? 'intervener-public-party' : 'intervener-party',
      partyId: p.id ?? 0,
      name,
    };
  });
}

/**
 * سجل كامل لأطراف الملف من الجهتين — أساس خانة «المستأنف عليهم»:
 * كل أطراف الملف ناقص المختارين ضمن المستأنف (مواجهة الجميع حكمًا).
 */
export function buildAllParties(doc: DocumentResponse): AppellantOption[] {
  if (isIntervener(doc.generalEntitySide)) {
    return [
      ...intervenerEntityOptions(doc),
      ...intervenerOriginalOptions(doc),
      ...interventionOptions(doc),
    ];
  }
  if (isExecutedLike(doc.generalEntitySide)) {
    const applicants = doc.executionApplicants ?? [];
    const naturalPersons = doc.executedNaturalPersons ?? [];
    return [
      ...applicants.map(executionApplicantOption),
      ...naturalPersons.map(executedNaturalOption),
      ...executedPublicOptions(doc),
      ...interventionOptions(doc),
    ];
  }
  return [
    ...applicantEntityOptions(doc),
    ...borrowerPartyOptions(doc),
    ...interventionOptions(doc),
  ];
}

/**
 * خيارات «المستأنف» بحسب الاتجاه وصفة الملف — مرآة لمنطق الخلفية BuildOptions:
 * مستأنِفين ← الجهات العامة طالبة التنفيذ فقط؛
 * مستأنف علينا ← المنفذ عليهم (طبيعيون وجهات) في وضع «منفذ عليه»،
 * والمقترض والكفلاء وورثته في وضع «الجهة العامة طالبة تنفيذ».
 */
export function buildAppellantOptions(doc: DocumentResponse, direction: AppealDirection): AppellantOption[] {
  const executed = isExecutedLike(doc.generalEntitySide);
  if (isIntervener(doc.generalEntitySide)) {
    if (direction === APPEAL_DIRECTION_APPELLANTS) {
      return [...intervenerEntityOptions(doc), ...interventionOptions(doc)];
    }
    return [...intervenerOriginalOptions(doc), ...interventionOptions(doc)];
  }
  if (direction === APPEAL_DIRECTION_APPELLANTS) {
    if (executed) {
      const applicants = doc.executionApplicants ?? [];
      return [
        // الوارث الحي هو الطرف، فيبقى للاستئناف أطراف.
        ...applicants.map(executionApplicantOption),
        ...interventionOptions(doc),
      ];
    }
    return [
      ...applicantEntityOptions(doc),
      ...interventionOptions(doc),
    ];
  }
  if (executed) {
    const naturalPersons = doc.executedNaturalPersons ?? [];
    return [
      ...naturalPersons.map(executedNaturalOption),
      ...executedPublicOptions(doc),
      ...interventionOptions(doc),
    ];
  }
  return [
    ...borrowerPartyOptions(doc),
    ...interventionOptions(doc),
  ];
}
