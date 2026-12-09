import { describe, it, expect, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import Dialog from './Dialog';

function renderDialog(onClose = vi.fn()) {
  const view = render(
    <>
      <button type="button">فتح الحوار</button>
      <Dialog title="عنوان الحوار" onClose={onClose}>
        <button type="button">الأول</button>
        <button type="button">الأخير</button>
      </Dialog>
    </>,
  );
  return { ...view, onClose };
}

describe('Dialog — حبس التركيز والإغلاق والتمرير (M-4)', () => {
  it('يعرض role=dialog وaria-modal وaria-labelledby يشير إلى العنوان المرئي', () => {
    renderDialog();

    const dialog = screen.getByRole('dialog', { name: 'عنوان الحوار' });
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    const titleId = dialog.getAttribute('aria-labelledby');
    expect(titleId).toBeTruthy();
    expect(document.getElementById(titleId!)).toHaveTextContent('عنوان الحوار');
  });

  it('Escape يغلق الحوار ما لم يكن الإغلاق معطّلًا', () => {
    const { onClose, unmount } = renderDialog();
    const dialog = screen.getByRole('dialog');

    fireEvent.keyDown(dialog, { key: 'Escape' });
    expect(onClose).toHaveBeenCalledTimes(1);

    unmount();
    const closeDisabled = vi.fn();
    render(
      <Dialog title="محفوظ" onClose={closeDisabled} closeDisabled>
        <p>جارٍ الحفظ</p>
      </Dialog>,
    );
    const lockedDialog = screen.getByRole('dialog', { name: 'محفوظ' });
    fireEvent.keyDown(lockedDialog, { key: 'Escape' });
    expect(closeDisabled).not.toHaveBeenCalled();
  });

  it('يقفل تمرير الخلفية أثناء الفتح ويعيده عند الإغلاق', () => {
    document.body.style.overflow = 'auto';
    const { unmount } = renderDialog();
    expect(document.body.style.overflow).toBe('hidden');

    unmount();
    expect(document.body.style.overflow).toBe('auto');
    document.body.style.overflow = '';
  });

  it('يحبس التركيز داخل اللوحة ويعيده إلى العنصر السابق', () => {
    const trigger = document.createElement('button');
    trigger.textContent = 'زر سابق';
    document.body.appendChild(trigger);
    trigger.focus();

    const { unmount } = render(
      <Dialog title="حبس" onClose={vi.fn()}>
        <button type="button">الأول</button>
        <button type="button">الأخير</button>
      </Dialog>,
    );

    const dialog = screen.getByRole('dialog', { name: 'حبس' });
    expect(dialog).toHaveFocus();

    // أول عنصر قابل للتركيز فعليًا هو زر الإغلاق في الترويسة.
    const first = screen.getByRole('button', { name: 'إغلاق' });
    const last = screen.getByRole('button', { name: 'الأخير' });

    last.focus();
    fireEvent.keyDown(last, { key: 'Tab' });
    expect(first).toHaveFocus();

    first.focus();
    fireEvent.keyDown(first, { key: 'Tab', shiftKey: true });
    expect(last).toHaveFocus();

    unmount();
    expect(trigger).toHaveFocus();
    trigger.remove();
  });
});
