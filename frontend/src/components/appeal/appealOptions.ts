import { isExecutedLike } from '../../utils/documentDisplay';
import { APPEAL_DIRECTION_APPELLANTS } from '../../utils/appealStatus';
import type { AppealDirection, DocumentResponse } from '../../types';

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

/** متوفى حلّ ورثته محله: «إضافة لتركة» مع ورثة فقط (مطابق لعرض أطراف الملف). */
function isEstateOnly(p: { representationType?: string | null; heirs?: unknown[] | null }): boolean {
  return (p.heirs?.length ?? 0) > 0 && p.representationType === 'إضافة لتركة';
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

/**
 * سجل كامل لأطراف الملف من الجهتين — أساس خانة «المستأنف عليهم»:
 * كل أطراف الملف ناقص المختارين ضمن المستأنف (مواجهة الجميع حكمًا).
 */
export function buildAllParties(doc: DocumentResponse): AppellantOption[] {
  const executed = isExecutedLike(doc.generalEntitySide);
  if (executed) {
    const naturalPersons = doc.executedNaturalPersons ?? [];
    return [
      ...(doc.executionApplicants ?? []).filter((a) => !isEstateOnly(a)).map((a) => ({
        kind: 'execution-applicant',
        partyId: a.id ?? 0,
        name: triple(a.name, a.father, a.family) || a.legalRepresentative || '—',
      })),
      ...naturalPersons.filter((p) => !isEstateOnly(p)).map((p) => ({
        kind: 'executed-natural',
        partyId: p.id ?? 0,
        name: triple(p.name, p.father, p.family),
      })),
      // الورثة كما في الخلفية: متداخلون تحت طالبي التنفيذ والطبيعيين، والجمع كامل.
      ...(doc.executionApplicants ?? []).flatMap((a) =>
        (a.heirs ?? []).map((h) => ({
          kind: 'executed-heir',
          partyId: h.id ?? 0,
          name: triple(h.heirName, h.heirFather, h.heirFamily),
        })),
      ),
      ...naturalPersons.flatMap((p) =>
        (p.heirs ?? []).map((h) => ({
          kind: 'executed-heir',
          partyId: h.id ?? 0,
          name: triple(h.heirName, h.heirFather, h.heirFamily),
        })),
      ),
      ...(doc.executedPublicEntities ?? []).map((e) => ({
        kind: 'executed-public',
        partyId: e.id ?? 0,
        name: e.entityName ?? '—',
      })),
      ...interventionOptions(doc),
    ];
  }
  const borrowerHeirs = doc.borrowerHeirs ?? [];
  return [
    ...(doc.applicantPublicEntities ?? []).map((e) => ({
      kind: 'applicant-entity',
      partyId: e.id ?? 0,
      name: e.name ?? '—',
    })),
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
    ...(doc.guarantors ?? []).filter((g) => (g.heirs ?? []).length === 0).map((g) => ({
      kind: 'guarantor',
      partyId: g.id ?? 0,
      name: triple(g.name, g.father, g.family),
    })),
    ...borrowerHeirs.map((h) => ({
      kind: 'heir',
      partyId: h.id ?? 0,
      name: triple(h.name, h.father, h.family),
    })),
    ...(doc.guarantors ?? []).flatMap((g) =>
      (g.heirs ?? []).map((h) => ({
        kind: 'heir',
        partyId: h.id ?? 0,
        name: triple(h.name, h.father, h.family),
      })),
    ),
    ...interventionOptions(doc),
  ];
}

/**
 * خيارات «المستأنف» بحسب الاتجاه وصفة الملف — مرآة لمنطق الخلفية BuildOptions:
 * مستأنِفين ← الجهات العامة طالبة التنفيذ فقط؛
 * مستأنف علينا ← المنفذ عليهم (طبيعيون وورثتهم وجهات) في وضع «منفذ عليه»،
 * والمقترض والكفلاء وورثته في وضع «الجهة العامة طالبة تنفيذ».
 */
export function buildAppellantOptions(doc: DocumentResponse, direction: AppealDirection): AppellantOption[] {
  const executed = isExecutedLike(doc.generalEntitySide);
  if (direction === APPEAL_DIRECTION_APPELLANTS) {
    if (executed) {
      return [
        ...(doc.executionApplicants ?? []).flatMap((a) =>
          isEstateOnly(a)
            ? (a.heirs ?? []).map((h) => ({
                kind: 'executed-heir',
                partyId: h.id ?? 0,
                name: triple(h.heirName, h.heirFather, h.heirFamily),
              }))
            : [{
                kind: 'execution-applicant',
                partyId: a.id ?? 0,
                name: triple(a.name, a.father, a.family) || a.legalRepresentative || '—',
              }],
        ),
        ...interventionOptions(doc),
      ];
    }
    return [
      ...(doc.applicantPublicEntities ?? []).map((e) => ({
        kind: 'applicant-entity',
        partyId: e.id ?? 0,
        name: e.name ?? '—',
      })),
      ...interventionOptions(doc),
    ];
  }
  if (executed) {
    // ترتيب مرآة للخلفية: الطبيعيون ثم الجهات المنفذ عليها ثم كل الورثة
    // (الورثة في الاستجابة متداخلون تحت طالبي التنفيذ والطبيعيين، والخلفية
    // تبني خياراتها من الجمع الكامل لهم).
    const naturalPersons = doc.executedNaturalPersons ?? [];
    const applicants = doc.executionApplicants ?? [];
    const heirOption = (h: { id?: number | null; heirName?: string | null; heirFather?: string | null; heirFamily?: string | null }) => ({
      kind: 'executed-heir',
      partyId: h.id ?? 0,
      name: triple(h.heirName, h.heirFather, h.heirFamily),
    });
    return [
      ...naturalPersons.filter((p) => !isEstateOnly(p)).map((p) => ({
        kind: 'executed-natural',
        partyId: p.id ?? 0,
        name: triple(p.name, p.father, p.family),
      })),
      ...(doc.executedPublicEntities ?? []).map((e) => ({
        kind: 'executed-public',
        partyId: e.id ?? 0,
        name: e.entityName ?? '—',
      })),
      ...applicants.flatMap((a) => (a.heirs ?? []).map(heirOption)),
      ...naturalPersons.flatMap((p) => (p.heirs ?? []).map(heirOption)),
      ...interventionOptions(doc),
    ];
  }
  const borrowerHeirs = doc.borrowerHeirs ?? [];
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
    ...(doc.guarantors ?? []).filter((g) => (g.heirs ?? []).length === 0).map((g) => ({
      kind: 'guarantor',
      partyId: g.id ?? 0,
      name: triple(g.name, g.father, g.family),
    })),
    ...borrowerHeirs.map((h) => ({
      kind: 'heir',
      partyId: h.id ?? 0,
      name: triple(h.name, h.father, h.family),
    })),
    ...(doc.guarantors ?? []).flatMap((g) =>
      (g.heirs ?? []).map((h) => ({
        kind: 'heir',
        partyId: h.id ?? 0,
        name: triple(h.name, h.father, h.family),
      })),
    ),
    ...interventionOptions(doc),
  ];
}
