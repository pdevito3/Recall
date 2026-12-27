import path from 'path'
import { defineConfig, mergeConfig, type PluginOption } from 'vite'
import base from './vite.config'

/**
 * The build of the functional suite (playwright.config.ts): the production build of the app, plus the page of the shared
 * components, at the same path as on the dev server. It goes to dist-functional, so dist stays the build that ships.
 *
 * The page shares chunks with the app, so the chunks differ from those of `pnpm build`. The first page budget counts the
 * chunks of each input, so this build leaves it out, and `pnpm build` checks it.
 */
const isBudget = (plugin: PluginOption) => typeof plugin === 'object' && plugin !== null && 'name' in plugin && plugin.name === 'first-page-budget'

const routeFile = /\/src\/(routes\/.+)\.tsx\?tsr-split/

export default mergeConfig(
  { ...base, plugins: base.plugins?.filter((plugin) => !isBudget(plugin)) },
  defineConfig({
    build: {
      outDir: 'dist-functional',
      rollupOptions: {
        input: {
          index: path.resolve(__dirname, 'index.html'),
          'shared-components': path.resolve(__dirname, 'src/test/fixtures/shared-components.html'),
        },
        output: {
          // Most route files have the name index, so Vite names their chunks index-<hash>.js. A test that waits for the
          // code of one page needs the path of its route in the name.
          chunkFileNames: (chunk) => `assets/${chunk.facadeModuleId?.match(routeFile)?.[1] ?? '[name]'}-[hash].js`,
        },
      },
    },
  }),
)
