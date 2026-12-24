import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { ApplicantAssetsSection } from './ApplicantAssetsSection';
import type { ApplicantAssetsSectionProps } from './ApplicantAssetsSection';

function props(overrides: Partial<ApplicantAssetsSectionProps> = {}): ApplicantAssetsSectionProps {
  return {
    lock: false,
    assets: [],
    onEstateSet: vi.fn(),
    seizureLockedIds: new Set<number>(),
    onEstateRemove: vi.fn(),
    onOwnerToggle: vi.fn(),
    onSingleOwnerSet: vi.fn(),
    onEstateAdd: vi.fn(),
    ownerOptions: () => [],
    ...overrides,
  };
}

describe('ApplicantAssetsSection', () => {
  it('لا يعرض قسم الأموال أو أزرار الإضافة في الملف المناب (lock)', () => {
    const { container } = render(<ApplicantAssetsSection {...props({ lock: true })} />);
    expect(container).toBeEmptyDOMElement();
    expect(screen.queryByText('الأموال المنقولة وغير المنقولة')).not.toBeInTheDocument();
  });

  it('يعرض القسم وأزرار الأنواع الستة عند التحرير', () => {
    render(<ApplicantAssetsSection {...props()} />);
    expect(screen.getByText('الأموال المنقولة وغير المنقولة')).toBeInTheDocument();
    for (const name of [/إضافة عقار/, /إضافة مركبة/, /إضافة متجر$/, /إضافة كفالة رواتب/, /إضافة متجر غير مسجل/, /منقولات أخرى/]) {
      expect(screen.getByRole('button', { name })).toBeInTheDocument();
    }
  });

  it('أزرار الإضافة بهوية brand وحالة hover مجتازة للتباين بلا إيموجي ولا لون ساكن', () => {
    const { container } = render(<ApplicantAssetsSection {...props()} />);
    const buttons = Array.from(container.querySelectorAll('button'));
    expect(buttons.length).toBe(6);
    for (const button of buttons) {
      expect(button.className).toContain('bg-brand-700');
      expect(button.className).toContain('hover:bg-brand-800');
      expect(button.className).not.toContain('hover:bg-brand-600');
      expect(button.textContent).not.toMatch(/\p{Extended_Pictographic}/u);
      const svg = button.querySelector('svg');
      expect(svg).not.toBeNull();
      expect(svg?.getAttribute('aria-hidden')).toBe('true');
      expect(svg?.getAttribute('stroke')).toBe('currentColor');
    }
  });
});
