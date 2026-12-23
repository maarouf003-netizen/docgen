import {
  FUTURE_FILE_YEAR_MESSAGE,
  hasHeirName,
  hasStoredRepresentative,
  isFutureFileYear,
  representativeHeirConflictMessage,
} from '../../components/form/documentFormConstants';
import { isEstateRepresentation } from '../../components/form/representationTypes';
import {
  PRECAUTIONARY_TYPE_BANKING,
  PRECAUTIONARY_TYPE_ORDINARY,
  isPrecautionaryContract,
  normalizePrecautionaryType,
} from '../../utils/contractType';
import type {
  ApplicantPublicEntityDto,
  DocumentUpsertRequest,
  ExecutedNaturalPersonDto,
  ExecutedPublicEntityDto,
  ExecutionApplicantDto,
  ExecutionCircuitDto,
  GuarantorDto,
  HeirDto,
} from '../../types';

export interface DocumentFormValidationInput {
  form: DocumentUpsertRequest;
  isEdit: boolean;
  isMirror: boolean;
  currentYear: number;
  branchCircuits: ExecutionCircuitDto[] | null;
  applicantPublicEntities: ApplicantPublicEntityDto[];
  executedPublicEntities: ExecutedPublicEntityDto[];
  /** أطراف «منفذ عليه» الحقيقية من `useDocumentParties` (ليست داخل `form`). */
  executionApplicants: ExecutionApplicantDto[];
  executedNaturalPersons: ExecutedNaturalPersonDto[];
  borrowerHeirs: HeirDto[];
  guarantors: GuarantorDto[];
  wasOriginallyStruckOff: boolean;
}

export type DocumentFormValidationResult =
  | { message: string; focusCircuit: true }
  | { message: string; focusCircuit?: false; focusField?: string }
  | null;

/** هل الحفظ في وضع «منفذ عليه/عرض وايداع» (تُقيَّد فيه الأطراف الأخرى)؟ */
export function isExecutedSubmit(form: Pick<DocumentUpsertRequest, 'generalEntitySide'>): boolean {
  return form.generalEntitySide === 'executed' || form.generalEntitySide === 'deposit';
}

/**
 * تحقق ما قبل الإرسال، بترتيب الرسائل نفسه المعتمد في النموذج الأصلي.
 * لا يلمس الحالة: يُعيد أول رسالة رفض (مع طلب تركيز حقل الدائرة عند لزومه)،
 * و`null` عند صلاحية الإرسال. الحارس الخلفي يبقى المرجع القاطع.
 */
export function validateDocumentForm(input: DocumentFormValidationInput): DocumentFormValidationResult {
  const { form, isEdit, isMirror, currentYear, branchCircuits } = input;
  const executedSubmit = isExecutedSubmit(form);
  const depositSubmit = form.generalEntitySide === 'deposit';
  const intervenerSubmit = form.generalEntitySide === 'intervener';
  const sideLabel = depositSubmit
    ? 'عرض وايداع'
    : intervenerSubmit
      ? 'الجهة العامة متدخلة'
      : 'الجهة العامة منفذ عليها';

  // سجل الدوائر: الدائرة إلزامية دائمًا وفي كل الأوضاع — تمنع الحفظ مع تركيز أول خطأ.
  // انتقالي: فرع بلا سجل (قائمة فارغة أو تعذّر تحميلها كبيئة الاختبارات) يُقبل بلا دائرة.
  const registryEnforced = (branchCircuits?.length ?? 0) > 0 || form.executionCircuitId != null;
  if (form.executionCircuitId == null && !isMirror && registryEnforced) {
    return { message: 'دائرة التنفيذ مطلوبة — اختر من السجل', focusCircuit: true };
  }

  // قرار الحجز الاحتياطي: «قرار حجز احتياطي» لصفة «طالبة تنفيذ» فقط، ونوع الحجز إلزامي
  // («عادي»/«مصرفي») عند اختياره.
  if (isPrecautionaryContract(form.contractTypeSelector)) {
    if (form.generalEntitySide !== 'applicant') {
      return {
        message: 'نوع السند «احتياطي» متاح فقط لملف «الجهة العامة طالبة التنفيذ»',
        focusField: 'contractTypeSelector',
      };
    }
    const kind = normalizePrecautionaryType(form.precautionaryType);
    if (kind !== PRECAUTIONARY_TYPE_ORDINARY && kind !== PRECAUTIONARY_TYPE_BANKING) {
      return { message: 'اختر نوع الحجز الاحتياطي', focusField: 'precautionaryType' };
    }
  }

  if ((executedSubmit || intervenerSubmit) && (!(form.fileNumber ?? '').trim() || !(form.fileYear ?? '').trim())) {
    return { message: `ملف «${sideLabel}» يجب أن يكون مقيدًا برقم وسنة الملف` };
  }

  // حقول «الملف المرمم»: الرقم والسنة إلزاميان لصفة الترميم وحدها (مرآة
  // `DocumentValidator.ValidateRestorationSourceFields` التي تُستدعى بعد تحقق
  // التدخل وقبل تاريخ القيد/سنة الملف العامة — فالترتيب هنا مقصود)، والنوع اختياري.
  // منع السنة المستقبلية حارس لقيمة قديمة/عبث رغم أن القائمة المنسدلة تمنعها.
  if (form.generalEntitySide === 'restoration') {
    if (!(form.restoredFileNumber ?? '').trim()) {
      return { message: 'رقم الملف المرمم مطلوب لملف «الجهة العامة طالبة ترميم»' };
    }
    if (!(form.restoredFileYear ?? '').trim()) {
      return { message: 'سنة الملف المرمم مطلوبة لملف «الجهة العامة طالبة ترميم»' };
    }
    if (isFutureFileYear((form.restoredFileYear ?? '').trim(), currentYear)) {
      return { message: FUTURE_FILE_YEAR_MESSAGE };
    }
  }

  if (
    !executedSubmit
    && !intervenerSubmit
    && (form.fileNumber ?? '').trim()
    && (form.fileYear ?? '').trim()
    && !(form.fileRegistrationDate ?? '').trim()
  ) {
    return { message: 'تاريخ قيد الملف مطلوب عند إدخال رقم الملف وسنة الملف' };
  }

  // سنة الملف لا تكون مستقبلية في أي وضع (القائمة تمنعها عادةً — وهذا حارس
  // لقيمة قديمة مخزنة أو عبث؛ الخلفية ترفضها أيضًا برسالتها).
  if (isFutureFileYear((form.fileYear ?? '').trim(), currentYear)) {
    return { message: FUTURE_FILE_YEAR_MESSAGE };
  }

  // العودة من مشطوب إلى متداول تستلزم رقم الملف الجديد (تجديد) — يتحقق مسبقًا
  // قبل إرسال النموذج ليطابق اشتراط الخلفية (رقم الملف الجديد إلزامي).
  if (
    isEdit
    && input.wasOriginallyStruckOff
    && !(form.executedStatus ?? '')
    && !(form.renewalFileNumber ?? '').trim()
  ) {
    return { message: 'رقم الملف الجديد مطلوب عند إعادة الملف المشطوب إلى المتداول' };
  }

  // حقول الجهات العامة نصّية مقفلة تُملأ حصرًا من السجل المرجعي: أي صفٍ مُعبأ بلا
  // رابطٍ للسجل يُمنع الحفظ (وهذا يغطي أيضًا المستندات القديمة غير المرتبطة فتتطلب
  // إعادة الاختيار قبل الحفظ). التحرير اليدوي مستحيل بعد القفل، فلم يبقَ مسار آخر.
  if (
    !executedSubmit
    && !intervenerSubmit
    && input.applicantPublicEntities.some((a) => (a.name ?? '').trim() && a.registryId == null)
  ) {
    // الرسالة تتبع صفة الملف: «طالبة الترميم» لملفات الترميم، «طالبة التنفيذ» لغيرها.
    // (بلا أداة تعريف بعد «لل» كي لا تتكرر: «للترميم»/«للتنفيذ» لا «للالترميم».)
    const purpose = form.generalEntitySide === 'restoration' ? 'ترميم' : 'تنفيذ';
    return { message: `يجب اختيار جميع الجهات العامة الطالبة لل${purpose} من السجل المرجعي قبل الحفظ` };
  }
  if (
    executedSubmit
    && input.executedPublicEntities.some(
      (e) => (e.nature ?? 'public') === 'public' && (e.entityName ?? '').trim() && e.registryId == null,
    )
  ) {
    return { message: 'يجب اختيار جميع الجهات العامة المنفذ عليها من السجل المرجعي قبل الحفظ' };
  }

  // صفة «الجهة العامة متدخلة»: تاريخ التدخل + جهة عامة واحدة مربوطة بالسجل + طرف أصلي
  // لكل دور (طالب/منفذ عليه) — مطابقة `DocumentValidator.ValidateIntervenerRequest`.
  if (intervenerSubmit) {
    if (!(form.interventionDate ?? '').trim()) {
      return { message: 'تاريخ التدخل مطلوب لملف «الجهة العامة متدخلة»' };
    }
    const entities = form.intervenerPublicEntities ?? [];
    const filledEntities = entities.filter((e) => (e.name ?? '').trim() || e.registryId != null);
    if (filledEntities.length === 0) {
      return { message: 'اختر الجهة العامة المتدخلة من السجل المرجعي' };
    }
    if (filledEntities.length > 1) {
      return { message: 'الجهة العامة المتدخلة واحدة فقط — أضف أي جهة أخرى من زر «إضافة متدخل»' };
    }
    if (filledEntities.some((e) => e.registryId == null)) {
      return { message: 'الجهة العامة المتدخلة يجب أن تكون مربوطة بالسجل المرجعي' };
    }
    const parties = form.intervenerParties ?? [];
    const hasApplicant = parties.some(
      (p) => (p.name ?? '').trim() && (p.role ?? 'applicant') === 'applicant',
    );
    const hasExecuted = parties.some((p) => (p.name ?? '').trim() && p.role === 'executed');
    if (!hasApplicant) return { message: 'يجب إدخال طالب تنفيذ أصلي واحد على الأقل' };
    if (!hasExecuted) return { message: 'يجب إدخال منفذ عليه أصلي واحد على الأقل' };
    if (parties.some((p) => p.nature === 'public' && (p.name ?? '').trim() && p.registryId == null)) {
      return { message: 'الطرف الجهة العامة يجب أن يكون مربوطًا بالسجل المرجعي' };
    }
    if (
      parties.some(
        (p) =>
          p.nature === 'natural'
          && isEstateRepresentation(p.representationType)
          && !(p.deceasedName ?? '').trim(),
      )
    ) {
      return { message: 'اسم المورث المتوفى مطلوب عند اختيار «إضافة لتركة» أو «أصالة وإضافة»' };
    }
  }

  // وجود الأطراف (ف2) يُفرض خلفيًا في `DocumentValidator.ValidatePartiesPresent` (المصدر
  // القاطع)، فلا نكرّره هنا كي لا يمنع حفظ مسودات لم تُعبّأ أطرافها بعد.

  // §5.2: صفة التركة («إضافة لتركة»/«أصالة وإضافة») تتطلب اسم المورث المتوفى.
  if (executedSubmit) {
    const estateWithoutDeceased =
      input.executionApplicants.some(
        (a) => isEstateRepresentation(a.representationType) && !(a.deceasedName ?? '').trim(),
      )
      || input.executedNaturalPersons.some(
        (p) => isEstateRepresentation(p.representationType) && !(p.deceasedName ?? '').trim(),
      );
    if (estateWithoutDeceased)
      return { message: 'اسم المورث المتوفى مطلوب عند اختيار «إضافة لتركة» أو «أصالة وإضافة»' };
  }

  const repConflict = representativeHeirConflictMessage({
    borrowerNature: form.borrowerNature,
    // الفحص يطابق الحمولة المرسلة: أطراف الجهة الأخرى لا تُرسل ولا تُفحص.
    borrowerHasHeirs: !executedSubmit && input.borrowerHeirs.some(hasHeirName),
    borrowerHasRep: !executedSubmit && hasStoredRepresentative({
      representativeName: form.borrowerRepresentativeName,
      representativeFather: form.borrowerRepresentativeFather,
      representativeFamily: form.borrowerRepresentativeFamily,
    }),
    guarantors: executedSubmit ? [] : input.guarantors,
  });
  if (repConflict) {
    return { message: repConflict };
  }

  return null;
}
