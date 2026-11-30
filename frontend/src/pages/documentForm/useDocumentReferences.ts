import { useMemo, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../../api/client';
import { blockedAssetIds } from '../../utils/delegationAssets';
import type { AppealDto, AssetDto, DelegationDto, ExecutionCircuitDto } from '../../types';

const EMPTY_DELEGATIONS: DelegationDto[] = [];
const EMPTY_APPEALS: AppealDto[] = [];

interface UseDocumentReferencesInput {
  id: string | undefined;
  isEdit: boolean;
  assets: AssetDto[];
  isMirror: boolean;
}

/**
 * البيانات المرجعية والارتباطات المحيطة بملف قائم: دوائر الفرع (سجل الدوائر)،
 * الإنابات والاستئنافات (لقفل الأصول ومنع الحذف)، ونوافذ الاختيار. كل الجلب
 * منتقل حرفيًا من `DocumentForm` مع حارس سباق `cancelled` نفسه.
 */
export function useDocumentReferences({ id, isEdit, assets, isMirror }: UseDocumentReferencesInput) {
  // نافذة اختيار الجهة العامة من السجل المرجعي (المرحلة 2): الجهة المستهدفة
  // من الطرفين ورقم صفها، وتُملأ حقولها النصية من القيد المختار مع ربطه.
  const [registryPicker, setRegistryPicker] = useState<
    { side: 'applicant' | 'executed'; index: number } | null
  >(null);
  // سجل دوائر التنفيذ (BQ-004): الحقل زر مقفل بداخله «اختيار» — القائمة من
  // دوائر الفرع حصرًا، والإلزامية تمنع الحفظ مع تركيز أول خطأ.
  // انتقالي: فرع بلا سجل (قائمة فارغة/فشل تحميل) يُقبل النص الحر حتى يُعبَّأ السجل.
  const [circuitPickerOpen, setCircuitPickerOpen] = useState(false);
  const circuitPickerButtonRef = useRef<HTMLButtonElement>(null);
  // `P6-01g/20`: دوائر الفرع بمفتاح مشترك مع نافذة الاختيار؛ الفشل/الجهل = null
  // (يُقبل النص الحر حتى يُعبَّأ السجل) كما كان.
  const circuitsQuery = useQuery({
    queryKey: ['execution-circuits', 'picker', '/execution-circuits/for-lawyer'],
    queryFn: async ({ signal }) => {
      const { data } = await api.get<ExecutionCircuitDto[]>(
        '/execution-circuits/for-lawyer',
        { signal },
      );
      return data ?? [];
    },
    retry: false,
  });
  const branchCircuits = circuitsQuery.isError
    ? null
    : (circuitsQuery.data ?? null);

  // إنابات الملف في وضع التعديل — لقفل «الحجز بعد التسطير» أماميًا (مرآة مريحة فقط؛
  // الخلفية هي الضامن). الفشل مفتوح: التحرير يستمر بلا قفل والرفض النهائي خلفيًا.
  // مفتاح مشترك مع `DocumentView` حتى لا يتكرر جلب الإنابات لنفس الملف.
  const delegationsQuery = useQuery({
    queryKey: ['documents', 'detail', id, 'delegations'],
    enabled: isEdit && id !== undefined,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<DelegationDto[]>(`/documents/${id}/delegations`, { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const delegations = delegationsQuery.data ?? EMPTY_DELEGATIONS;
  const delegationsKnown = !isEdit || id === undefined || !delegationsQuery.isPending;

  // الأصول المرجعية بإنابة سارية (مطابقة اللقطات نفسها المستعملة في العرض) — لا قفل
  // قبل العلم بها (مفتوح عند الجهل/الفشل)، ولا قفل على صفوف بلا معرف (جديدة).
  const referencedAssetIds = useMemo(
    () => (delegationsKnown ? blockedAssetIds(delegations, assets) : new Set<number>()),
    [delegations, assets, delegationsKnown],
  );

  // استئنافات الملف في وضع التعديل — لمنع الحذف استباقيًا عند العلم المؤكد بارتباط
  // (إنابة بأي حالة عبر قائمة الإنابات أعلاه، أو ملف مناب، أو أي استئناف بأي حالة).
  // مرآة مريحة فقط والخلفية هي الضامن: الفشل مفتوح (زر مفعّل والرفض النهائي خلفيًا).
  const appealsQuery = useQuery({
    queryKey: ['documents', 'detail', id, 'appeals'],
    enabled: isEdit && id !== undefined,
    queryFn: async ({ signal }) => {
      const { data } = await api.get<AppealDto[]>(`/documents/${id}/appeals`, { signal });
      return Array.isArray(data) ? data : [];
    },
  });
  const appeals = appealsQuery.data ?? EMPTY_APPEALS;

  // ارتباط مؤكد يمنع الحذف: أي إنابة (القائمة تشمل إنابة المناب نفسه) أو ملف مناب
  // أو أي استئناف — بلا اعتبار للحالة. المصفوفات الفارغة تعني «لا ارتباط معلوم»
  // (جهل/فشل) فيبقى الزر مفعّلًا والخلفي يرفض — فشل مفتوح.
  const hasLinkedMatter = delegations.length > 0 || isMirror || appeals.length > 0;

  return {
    registryPicker,
    setRegistryPicker,
    circuitPickerOpen,
    setCircuitPickerOpen,
    branchCircuits,
    circuitPickerButtonRef,
    referencedAssetIds,
    delegationsKnown,
    hasLinkedMatter,
  };
}
