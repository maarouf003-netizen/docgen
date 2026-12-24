import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { AssetsSection } from './AssetsSection';
import type { AssetDto, DelegationDto, DocumentResponse } from '../../types';

function asset(id: number, overrides: Record<string, unknown> = {}): AssetDto {
  return {
    id,
    assetKind: 'عقار',
    propertyNumber: '77',
    propertyDistrict: 'المزة',
    ...overrides,
  } as unknown as AssetDto;
}

function doc(assets: AssetDto[], overrides: Partial<DocumentResponse> = {}): DocumentResponse {
  return { assets, ...overrides } as unknown as DocumentResponse;
}

function snapshot(id: number, label: string): DelegationDto['assets'][number] {
  return { id, assetKind: 'عقار', assetLabel: label, snapshotAdjusted: false };
}

function blockingDelegation(
  snapshots: DelegationDto['assets'],
  blocksAssets = true,
): DelegationDto {
  return { id: 1, blocksAssets, assets: snapshots } as DelegationDto;
}

describe('AssetsSection', () => {
  it('يعرض البطاقة وحالة الفراغ', () => {
    render(<AssetsSection doc={doc([])} />);

    expect(screen.getByText('الأموال المنقولة وغير المنقولة')).toBeInTheDocument();
    expect(screen.getByText('لا توجد أموال مرهونة')).toBeInTheDocument();
  });

  it('شارة الحجز: خضراء لمال له تاريخ إلقاء حجز وحمراء لمن لا تاريخ له', () => {
    render(
      <AssetsSection
        doc={doc([
          asset(5, { propertyNumber: '77', seizureDate: '2026-08-01' }),
          asset(6, { propertyNumber: '78' }),
        ])}
      />,
    );

    expect(screen.getAllByText('تم القاء الحجز')).toHaveLength(1);
    expect(screen.getAllByText('لم يتم القاء الحجز')).toHaveLength(1);
  });

  it('تاريخ فراغ-فقط يُعامل كغياب (شارة حمراء)', () => {
    render(<AssetsSection doc={doc([asset(5, { seizureDate: '   ' })])} />);

    expect(screen.queryByText('تم القاء الحجز')).not.toBeInTheDocument();
    expect(screen.getByText('لم يتم القاء الحجز')).toBeInTheDocument();
  });

  it('يعرض رقم المحضر ونوع الحق للعقار والمركبة', () => {
    render(
      <AssetsSection
        doc={doc([
          asset(5, { propertyNumber: '77', caseNumber: '45/2026', rightType: 'حق انتفاع' }),
          asset(6, {
            assetKind: 'مركبة',
            plateNumber: '123',
            rightType: 'حق رقبة',
          }),
        ])}
      />,
    );

    expect(screen.getByText('رقم المحضر')).toBeInTheDocument();
    expect(screen.getByText('45/2026')).toBeInTheDocument();
    expect(screen.getAllByText('نوع الحق')).toHaveLength(2);
    expect(screen.getByText('حق انتفاع')).toBeInTheDocument();
    expect(screen.getByText('حق رقبة')).toBeInTheDocument();
  });

  it('شارة «مناب» زرقاء للمال المحجوب بإنابة سارية فقط', () => {
    render(
      <AssetsSection
        doc={doc([asset(5, { propertyNumber: '77' }), asset(6, { propertyNumber: '78' })])}
        delegations={[blockingDelegation([snapshot(10, 'العقار 77 من المنطقة العقارية المزة')])]}
      />,
    );

    expect(screen.getAllByText('مناب')).toHaveLength(1);
  });

  it('لا «مناب» لأموال إنابة غير حاجبة (منتهية)', () => {
    render(
      <AssetsSection
        doc={doc([asset(5, { propertyNumber: '77' })])}
        delegations={[blockingDelegation([snapshot(10, 'العقار 77 من المنطقة العقارية المزة')], false)]}
      />,
    );

    expect(screen.queryByText('مناب')).not.toBeInTheDocument();
  });

  it('التوأم السليم لا يُوسم «مناب» (استهلاك واحد-لواحد)', () => {
    render(
      <AssetsSection
        doc={doc([
          asset(5, { propertyNumber: '77' }),
          asset(6, { propertyNumber: '77' }),
        ])}
        delegations={[blockingDelegation([snapshot(10, 'العقار 77 من المنطقة العقارية المزة')])]}
      />,
    );

    expect(screen.getAllByText('مناب')).toHaveLength(1);
  });

  it('عبارة حجز المنظومة خضراء عند تعبئة seizureDate لصفة «طالبة تنفيذ»', () => {
    render(
      <AssetsSection
        doc={doc([], { generalEntitySide: 'applicant', seizureDate: '2026-08-01' })}
      />,
    );

    expect(screen.getByText('تم القاء حجز المنظومة')).toBeInTheDocument();
    expect(screen.queryByText('لم يتم القاء حجز المنظومة')).not.toBeInTheDocument();
  });

  it('عبارة حجز المنظومة حمراء عند غياب seizureDate لصفة «طالبة ترميم»', () => {
    render(<AssetsSection doc={doc([], { generalEntitySide: 'restoration' })} />);

    expect(screen.getByText('لم يتم القاء حجز المنظومة')).toBeInTheDocument();
    expect(screen.queryByText('تم القاء حجز المنظومة')).not.toBeInTheDocument();
  });

  it('يعرض بطاقة «منقولات أخرى» بوصف المنقولات والملاحظات وتاريخ الحجز والملاك', () => {
    render(
      <AssetsSection
        doc={doc([
          asset(9, {
            assetKind: 'منقولات أخرى',
            movableDescription: 'ثلاجة كهربائية',
            notes: 'بحالة جيدة',
            seizureDate: '2026-08-01',
            owners: ['أحمد الخطيب'],
          }),
        ])}
      />,
    );

    expect(screen.getByText('منقولات أخرى — ثلاجة كهربائية')).toBeInTheDocument();
    expect(screen.getByText('وصف المنقولات')).toBeInTheDocument();
    expect(screen.getByText('ثلاجة كهربائية')).toBeInTheDocument();
    expect(screen.getByText('ملاحظات')).toBeInTheDocument();
    expect(screen.getByText('بحالة جيدة')).toBeInTheDocument();
    expect(screen.getByText('تاريخ القاء الحجز')).toBeInTheDocument();
    expect(screen.getByText('2026-08-01')).toBeInTheDocument();
    expect(screen.getByText('الملاك')).toBeInTheDocument();
    expect(screen.getByText('أحمد الخطيب')).toBeInTheDocument();
  });

  it('عبارة حجز المنظومة تُخفى لصفة «الجهة العامة متدخلة» حتى مع وجود seizureDate', () => {
    render(
      <AssetsSection
        doc={doc([], { generalEntitySide: 'intervener', seizureDate: '2026-08-01' })}
      />,
    );

    expect(screen.queryByText('تم القاء حجز المنظومة')).not.toBeInTheDocument();
    expect(screen.queryByText('لم يتم القاء حجز المنظومة')).not.toBeInTheDocument();
  });
});
