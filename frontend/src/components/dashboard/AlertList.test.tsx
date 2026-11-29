import { describe, expect, it } from 'vitest';
import { render } from '@testing-library/react';
import { AlertList } from './AlertList';
import { makeHeadAlertSummary } from '../../test/factories';

function alerts(count: number) {
  return Array.from({ length: count }, (_, index) =>
    makeHeadAlertSummary({ id: index + 1, messagePreview: `تنبيه ${index + 1}` }),
  );
}

describe('AlertList — content-visibility للقوائم الطويلة', () => {
  it('يفعّل الاستبعاد خارج الشاشة فوق 50 صفًا', () => {
    const { container } = render(
      <AlertList alerts={alerts(51)} isLoading={false} error={null} />,
    );
    expect(container.querySelector('ul')).toHaveAttribute('data-virtualize');
  });

  it('لا يغيّر دوم/سلوك القوائم حتى 50 صفًا', () => {
    const { container } = render(
      <AlertList alerts={alerts(50)} isLoading={false} error={null} />,
    );
    expect(container.querySelector('ul')).not.toHaveAttribute('data-virtualize');
    expect(container.querySelectorAll('li')).toHaveLength(50);
  });
});
