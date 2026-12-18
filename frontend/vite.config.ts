import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

/**
 * P6-05: تقرير حزمة محلي بلا اعتمادية إضافية — يجمع أحجام كل ملفات `dist`
 * في `bundle-report.json` ليتحقق منه `scripts/bundle-budget.mjs` في `CI`.
 */
function bundleReport(): Plugin {
  return {
    name: 'docgen-bundle-report',
    apply: 'build',
    generateBundle(_options, bundle) {
      const files = Object.values(bundle).map((item) => ({
        file: item.fileName,
        bytes: item.type === 'chunk' ? Buffer.byteLength(item.code, 'utf8') : item.source.length,
        type: item.type,
      }))
      this.emitFile({
        type: 'asset',
        fileName: 'bundle-report.json',
        source: JSON.stringify({ files }, null, 2),
      })
    },
  }
}

export default defineConfig({
  plugins: [react(), tailwindcss(), bundleReport()],
  build: {
    rolldownOptions: {
      output: {
        // تقسيم صريح للمكتبات المشتركة الكبيرة: إبقاء حزمة الدخول ضمن سقف
        // `entryBytes` (300KB) مع حفظ المكتبات في حزم مستقلة قابلة للتخزين المؤقت
        // بدل أن يدمجها Rolldown تلقائيًا في `index` (P6-05).
        codeSplitting: {
          groups: [
            {
              name: 'react-vendor',
              test: /node_modules[\\/](react|react-dom|scheduler)[\\/]/,
              priority: 30,
            },
            {
              name: 'router-vendor',
              test: /node_modules[\\/]react-router(-dom)?[\\/]/,
              priority: 20,
            },
            {
              name: 'query-vendor',
              test: /node_modules[\\/]@tanstack[\\/]/,
              priority: 20,
            },
            {
              name: 'axios-vendor',
              test: /node_modules[\\/]axios[\\/]/,
              priority: 10,
            },
          ],
        },
      },
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.VITE_API_TARGET || 'http://localhost:5199',
        changeOrigin: true,
      },
    },
  },
})
