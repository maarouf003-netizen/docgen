import { ASSET_KINDS } from '../form/documentFormConstants';
import { assetDisplayName } from '../../utils/assetDisplay';
import { blockedAssetIds } from '../../utils/delegationAssets';
import { sideConfig } from '../../utils/sideConfig';
import type { AssetDto, DelegationDto, DocumentResponse } from '../../types';
import { SectionCard } from './SectionCard';

/**
 * يعرض قائمة الأموال المرهونة (المنقولة وغير المنقولة) في بطاقات، مع شارة حالة
 * الحجز لكل مال (من `seizureDate` الخاص به: خضراء «تم القاء الحجز» أو حمراء
 * «لم يتم القاء الحجز») وشارة زرقاء «مناب» للمال المحجوب بإنابة سارية
 * (مطابقة واحد-لواحد عبر `blockedAssetIds` — فالتوأم السليم لا يُوسم).
 */
export function AssetsSection({ doc, delegations = [] }: { doc: DocumentResponse; delegations?: DelegationDto[] }) {
  const assets = doc.assets ?? [];
  const blocked = blockedAssetIds(delegations, assets);
  // عبارة «حجز المنظومة» (حقل الملف `doc.seizureDate`) تخصّ صفتي «طالبة تنفيذ»/«طالبة ترميم»
  // فقط — تُخفى تمامًا لصفة «الجهة العامة متدخلة» (قرار المالك) ولغيرها من الصفات.
  const showSeizureBanner = sideConfig(doc.generalEntitySide)?.hasSeizureBanner ?? false;
  const systemSeized = Boolean(doc.seizureDate?.trim());
  return (
    <SectionCard title="الأموال المنقولة وغير المنقولة">
      {showSeizureBanner && (
        <p
          className={`mb-2 rounded-lg border px-3 py-2 text-sm font-medium ${
            systemSeized
              ? 'bg-gray-50 text-gray-800 border-gray-200'
              : 'bg-danger-50 text-danger-800 border-danger-200'
          }`}
        >
          {systemSeized ? 'تم القاء حجز المنظومة' : 'لم يتم القاء حجز المنظومة'}
        </p>
      )}
      {assets.length === 0 && <p className="text-gray-500 text-sm">لا توجد أموال مرهونة</p>}
      {assets.map((r, i) => (
        <AssetRow key={r.id ?? i} asset={r} delegated={r.id != null && blocked.has(r.id)} />
      ))}
    </SectionCard>
  );
}

function AssetRow({ asset: r, delegated }: { asset: AssetDto; delegated: boolean }) {
  const kind = r.assetKind;
  const seized = Boolean(r.seizureDate?.trim());
  return (
    <div className="rounded-lg border border-gray-100 bg-gray-50/60 px-3 py-2.5 mb-2 last:mb-0 text-sm">
      <div className="flex flex-wrap items-center gap-x-5 gap-y-1">
        <span className="font-bold text-brand-900">{assetDisplayName(r)}</span>
        <span
          className={`rounded-full px-2 py-0.5 text-xs font-medium whitespace-nowrap ${
            seized ? 'bg-gray-100 text-gray-800' : 'bg-danger-100 text-danger-800'
          }`}
        >
          {seized ? 'تم القاء الحجز' : 'لم يتم القاء الحجز'}
        </span>
        {delegated && (
          <span className="rounded-full px-2 py-0.5 text-xs font-medium whitespace-nowrap bg-gray-100 text-gray-800">
            مناب
          </span>
        )}
        <Rows kind={kind} asset={r} />
        <span className="inline-flex items-center gap-1">
          <span className="text-gray-500">الملاك</span>
          <span className="text-gray-800">{(r.owners ?? []).join(' و ') || '—'}</span>
        </span>
      </div>
    </div>
  );
}

function Row({ label, value }: { label: string; value: string | null | undefined }) {
  return (
    <span className="inline-flex items-center gap-1 min-w-0 max-w-full">
      <span className="text-gray-500 shrink-0">{label}</span>
      <span className="text-gray-800 break-words">{value || '—'}</span>
    </span>
  );
}

/** صفوف العرض الخاصة بكل نوع أصل. */
function Rows({ kind, asset: r }: { kind: string | null | undefined; asset: AssetDto }) {
  if (kind === ASSET_KINDS.realEstate) {
    return (
      <>
        <Row label="رقم العقار" value={r.propertyNumber} />
        <Row label="رقم المحضر" value={r.caseNumber} />
        <Row label="المنطقة العقارية" value={r.propertyDistrict} />
        <Row label="المصالح العقارية المختصة" value={r.landRegistry} />
        <Row label="نوع الحق" value={r.rightType} />
        <Row label="تاريخ القاء الحجز" value={r.seizureDate?.slice(0, 10)} />
        {r.shareType ? <Row label="مقدار الحصة" value={r.shareType} /> : null}
      </>
    );
  }
  if (kind === ASSET_KINDS.vehicle) {
    return (
      <>
        <Row label="النوع" value={r.vehicleType} />
        <Row label="الفئة" value={r.vehicleClass} />
        <Row label="رقم اللوحة" value={r.plateNumber} />
        <Row label="محافظة المركبة" value={r.vehicleGovernorate} />
        <Row label="نوع الحق" value={r.rightType} />
        <Row label="تاريخ القاء الحجز" value={r.seizureDate?.slice(0, 10)} />
        {r.shareType ? <Row label="مقدار الحصة" value={r.shareType} /> : null}
      </>
    );
  }
  if (kind === ASSET_KINDS.shop) {
    return (
      <>
        <Row label="رقم السجل" value={r.registerNumber} />
        <Row label="تاريخ التسجيل" value={r.registrationDate?.slice(0, 10)} />
        <Row label="المحافظة" value={r.shopGovernorate} />
        <Row label="وصف المتجر" value={r.shopDescription} />
        <Row label="الموقع" value={r.shopLocation} />
        <Row label="تاريخ القاء الحجز" value={r.seizureDate?.slice(0, 10)} />
        {r.shareType ? <Row label="مقدار الحصة" value={r.shareType} /> : null}
      </>
    );
  }
  if (kind === ASSET_KINDS.salaryGuarantee) {
    return (
      <>
        <Row label="الجهة العامة" value={r.publicEntity} />
        {r.notes ? <Row label="ملاحظات" value={r.notes} /> : null}
        <Row label="تاريخ القاء الحجز" value={r.seizureDate?.slice(0, 10)} />
      </>
    );
  }
   if (kind === ASSET_KINDS.unregisteredShop) {
     return (
       <>
         <Row label="رقم الترخيص" value={r.licenseNumber} />
         <Row label="تاريخ الترخيص" value={r.licenseDate?.slice(0, 10)} />
         <Row label="الجهة مصدرة الترخيص" value={r.licenseIssuer} />
         <Row label="تاريخ القاء الحجز" value={r.seizureDate?.slice(0, 10)} />
         {r.notes ? <Row label="ملاحظات" value={r.notes} /> : null}
       </>
     );
   }
   if (kind === ASSET_KINDS.otherMovables) {
     return (
       <>
         <Row label="وصف المنقولات" value={r.movableDescription} />
         <Row label="ملاحظات" value={r.notes} />
         <Row label="تاريخ القاء الحجز" value={r.seizureDate?.slice(0, 10)} />
       </>
     );
   }
   return <Row label="تاريخ القاء الحجز" value={r.seizureDate?.slice(0, 10)} />;
 }