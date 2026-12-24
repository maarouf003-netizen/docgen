import { ASSET_KINDS } from '../components/form/documentFormConstants';
import type { AssetDto } from '../types';

/** تسمية نوع الأصل للعرض داخل بطاقته (عقار / مركبة / متجر / كفالة رواتب / متجر غير مسجل). */
export function assetKindLabel(kind: string | null | undefined): string {
  switch (kind) {
    case ASSET_KINDS.vehicle:
      return 'مركبة';
    case ASSET_KINDS.shop:
      return 'متجر';
    case ASSET_KINDS.salaryGuarantee:
      return 'كفالة رواتب';
    case ASSET_KINDS.unregisteredShop:
      return 'متجر غير مسجل';
    case ASSET_KINDS.otherMovables:
      return 'منقولات أخرى';
    default:
      return 'عقار';
  }
}

/**
 * تسمية قراءة للأصل في قوائم الاختيار والعرض (مثال مركبة: «مركبة سيارة — لوحة 123»).
 * للعقار تُبنى الهوية من رقم المحضر ثم رقم العقار ثم المنطقة العقارية بترتيب «الأساس» —
 * مرآة حرفية لـ `AssetDisplay.Label` الخلفية (شرطُ مطابقة أموال الإنابة). قيمة النوع تُقدَّم
 * قبل التفاصيل الخاصة به.
 */
export function assetDisplayName(a: AssetDto): string {
  if (a.assetKind === ASSET_KINDS.vehicle) {
    const type = (a.vehicleType ?? '').trim();
    const plate = (a.plateNumber ?? '').trim();
    if (type && plate) return `مركبة ${type} — لوحة ${plate}`;
    if (plate) return `مركبة لوحة ${plate}`;
    return type ? `مركبة ${type}` : `مركبة ${a.id ?? ''}`.trim();
  }
  if (a.assetKind === ASSET_KINDS.shop) {
    const reg = (a.registerNumber ?? '').trim();
    if (reg) return `متجر سجل رقم ${reg}`;
    return (a.shopDescription ?? '').trim() || `متجر ${a.id ?? ''}`.trim();
  }
  if (a.assetKind === ASSET_KINDS.salaryGuarantee) {
    const entity = (a.publicEntity ?? '').trim();
    return entity ? `كفالة رواتب — ${entity}` : 'كفالة رواتب';
  }
  if (a.assetKind === ASSET_KINDS.unregisteredShop) {
    const license = (a.licenseNumber ?? '').trim();
    return license ? `متجر غير مسجل ترخيص رقم ${license}` : `متجر غير مسجل ${a.id ?? ''}`.trim();
  }
  if (a.assetKind === ASSET_KINDS.otherMovables) {
    const description = (a.movableDescription ?? '').trim();
    return description ? `منقولات أخرى — ${description}` : `منقولات أخرى ${a.id ?? ''}`.trim();
  }
  // العقار: الهوية بترتيب «الأساس» — المحضر ← رقم العقار ← المنطقة العقارية (بلا أجزاء فارغة).
  const parts: string[] = [];
  const caseNumber = (a.caseNumber ?? '').trim();
  const propertyNumber = (a.propertyNumber ?? '').trim();
  const district = (a.propertyDistrict ?? '').trim();
  if (caseNumber) parts.push(`المحضر ${caseNumber}`);
  if (propertyNumber) parts.push(`العقار ${propertyNumber}`);
  if (district) parts.push(`المنطقة العقارية ${district}`);
  if (parts.length > 0) return parts.join(' من ');
  // لا هوية متاحة: يبقى مسار الوصف الحر ثم المعرف (أصول وصفية/قديمة) — مرآة الخلفية.
  const property = (a.property ?? '').trim();
  return property || `عقار ${a.id ?? ''}`.trim();
}
