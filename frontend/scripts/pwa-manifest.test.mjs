import { existsSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

const frontendRoot = resolve(import.meta.dirname, '..');
const manifest = JSON.parse(
  readFileSync(join(frontendRoot, 'public', 'manifest.json'), 'utf8'),
);
const indexHtml = readFileSync(join(frontendRoot, 'index.html'), 'utf8');

describe('PWA manifest', () => {
  it('يستوفي شروط قابلية التثبيت في Chrome (الاسم وstart_url وdisplay)', () => {
    expect(manifest.name).toBeTruthy();
    expect(manifest.short_name).toBeTruthy();
    expect(manifest.start_url).toBe('/');
    expect(['fullscreen', 'standalone', 'minimal-ui', 'window-controls-overlay']).toContain(
      manifest.display,
    );
    expect(manifest.prefer_related_applications).not.toBe(true);
  });

  it('يتضمن أيقونتي 192 و512 ونسخة maskable بملفات PNG صحيحة الأبعاد', () => {
    const icons = manifest.icons ?? [];
    expect(
      icons.some((icon) => icon.sizes === '192x192' && (icon.purpose ?? 'any') === 'any'),
    ).toBe(true);
    expect(
      icons.some((icon) => icon.sizes === '512x512' && (icon.purpose ?? 'any') === 'any'),
    ).toBe(true);
    expect(icons.some((icon) => icon.sizes === '512x512' && icon.purpose === 'maskable')).toBe(
      true,
    );

    for (const icon of icons) {
      expect(icon.type).toBe('image/png');
      expect(icon.src.startsWith('/')).toBe(true);
      const filePath = join(frontendRoot, 'public', icon.src.slice(1));
      expect(existsSync(filePath)).toBe(true);
      const bytes = readFileSync(filePath);
      // توقيع PNG: 89 50 4E 47 0D 0A 1A 0A ثم أبعاد IHDR عند 16..23.
      expect(bytes.subarray(0, 8).toString('hex')).toBe('89504e470d0a1a0a');
      const width = bytes.readUInt32BE(16);
      const height = bytes.readUInt32BE(20);
      expect(`${width}x${height}`).toBe(icon.sizes);
    }
  });

  it('index.html يربط الـ manifest ويضبط theme-color وأيقونة favicon.png', () => {
    expect(indexHtml).toContain('<link rel="manifest" href="/manifest.json" />');
    expect(indexHtml).toContain('<meta name="theme-color" content="#064e3b" />');
    expect(indexHtml).toContain('<link rel="icon" type="image/png" href="/favicon.png" />');
    const faviconPath = join(frontendRoot, 'public', 'favicon.png');
    expect(existsSync(faviconPath)).toBe(true);
    const bytes = readFileSync(faviconPath);
    expect(bytes.subarray(0, 8).toString('hex')).toBe('89504e470d0a1a0a');
    expect(`${bytes.readUInt32BE(16)}x${bytes.readUInt32BE(20)}`).toBe('64x64');
  });

  it('شعار الواجهة الجديد logo.png موجود وRGBA والأصول القديمة أُزيلت', () => {
    const logoPath = join(frontendRoot, 'src', 'assets', 'logo.png');
    expect(existsSync(logoPath)).toBe(true);
    const bytes = readFileSync(logoPath);
    expect(bytes.subarray(0, 8).toString('hex')).toBe('89504e470d0a1a0a');
    expect(`${bytes.readUInt32BE(16)}x${bytes.readUInt32BE(20)}`).toBe('512x512');
    // نوع اللون 6 = RGBA (يقبل قناة الشفافية للخلفية المقصوصة على شكل الدرع).
    expect(bytes[25]).toBe(6);
    expect(existsSync(join(frontendRoot, 'src', 'assets', 'national.png'))).toBe(false);
    expect(existsSync(join(frontendRoot, 'public', 'favicon.svg'))).toBe(false);
  });
});
