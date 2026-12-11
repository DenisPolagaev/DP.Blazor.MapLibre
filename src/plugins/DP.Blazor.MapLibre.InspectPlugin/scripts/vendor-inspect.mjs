// Rebuilds wwwroot/inspect from the `maplibre-gl-inspect` npm package:
//   wwwroot/inspect/index.js    one minified ESM bundle (randomcolor inlined)
//   wwwroot/inspect/style.css   control stylesheet
//   wwwroot/inspect/LICENSE     upstream license
//   wwwroot/inspect/VERSION     pinned upstream version
//
// `maplibre-gl` is a peer dependency: the bundle resolves it to the MapLibre GL JS
// instance the core package puts on globalThis (`prepareMapLibreGl`), so the plugin
// never ships a second copy of MapLibre.
//
// Usage:
//   node scripts/vendor-inspect.mjs            # rebuild from VENDORED_VERSION
//   node scripts/vendor-inspect.mjs 0.0.13
//
// Run this whenever VENDORED_VERSION changes, then bump THIRD-PARTY-NOTICES.txt.
// Behind a TLS-intercepting proxy, run with NODE_TLS_REJECT_UNAUTHORIZED=0.

import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const pluginRoot = path.resolve(here, '..');

// Pin lives here (and in THIRD-PARTY-NOTICES.txt); there is no package.json in this
// folder on purpose, so `npm install` at the repo root never walks into it.
const VENDORED_VERSION = '0.0.13';
const ESBUILD_VERSION = '0.25.10';

const isWindows = process.platform === 'win32';
const requested = process.argv[2];
const version = requested ?? VENDORED_VERSION;
const work = fs.mkdtempSync(path.join(os.tmpdir(), 'vendor-inspect-'));
const targetDir = path.join(pluginRoot, 'wwwroot', 'inspect');
const packageDir = path.join(work, 'node_modules', 'maplibre-gl-inspect');

// Resolves the `maplibre-gl` peer dependency to the page's MapLibre bundle instead of
// bundling a second copy. The core module exposes it as globalThis.maplibregl before
// any plugin module is imported.
const maplibreGlGlobal = {
    name: 'maplibre-gl-global',
    setup(build) {
        build.onResolve({ filter: /^maplibre-gl$/ }, () => ({ path: 'maplibre-gl', namespace: 'maplibre-gl-global' }));
        build.onLoad({ filter: /.*/, namespace: 'maplibre-gl-global' }, () => ({
            contents: 'module.exports = globalThis.maplibregl;',
            loader: 'js',
        }));
    },
};

try {
    fs.writeFileSync(
        path.join(work, 'package.json'),
        JSON.stringify({ name: 'vendor-inspect', private: true, type: 'module' }),
    );

    console.log(`installing maplibre-gl-inspect@${version} and esbuild@${ESBUILD_VERSION} in ${work}`);
    // A single command string with shell:true: passing an argv array makes Node emit
    // DEP0190 (unescaped args), and the values here are plain version numbers.
    const npm = isWindows
        ? spawnSync(`npm install --no-audit --no-fund --silent maplibre-gl-inspect@${version} esbuild@${ESBUILD_VERSION}`, {
              cwd: work,
              stdio: 'inherit',
              shell: true,
          })
        : spawnSync('npm', ['install', '--no-audit', '--no-fund', '--silent', `maplibre-gl-inspect@${version}`, `esbuild@${ESBUILD_VERSION}`], {
              cwd: work,
              stdio: 'inherit',
          });
    if (npm.status !== 0) {
        throw new Error(`npm install failed with status ${npm.status}`);
    }

    const installed = JSON.parse(fs.readFileSync(path.join(packageDir, 'package.json'), 'utf8')).version;

    // Import esbuild from the scratch install: the plugin folder has no node_modules
    // of its own, and the CLI banner flag is awkward to quote through a Windows shell.
    const esbuild = await import(pathToFileURL(path.join(work, 'node_modules', 'esbuild', 'lib', 'main.js')).href);

    fs.mkdirSync(targetDir, { recursive: true });
    await esbuild.build({
        entryPoints: [path.join(packageDir, 'dist', 'index.js')],
        bundle: true,
        format: 'esm',
        minify: true,
        platform: 'browser',
        target: 'es2020',
        legalComments: 'none',
        plugins: [maplibreGlGlobal],
        banner: {
            js: `/*! maplibre-gl-inspect v${installed} | MIT | https://github.com/geoql/maplibre-gl-inspect | bundled with esbuild; randomcolor (CC0) inlined */`,
        },
        outfile: path.join(targetDir, 'index.js'),
    });

    fs.copyFileSync(path.join(packageDir, 'dist', 'style.css'), path.join(targetDir, 'style.css'));
    fs.copyFileSync(path.join(packageDir, 'LICENSE'), path.join(targetDir, 'LICENSE'));
    fs.writeFileSync(path.join(targetDir, 'VERSION'), `${installed}\n`);

    console.log(`\nvendored maplibre-gl-inspect@${installed} -> ${path.relative(pluginRoot, targetDir)}`);
    console.log('Update THIRD-PARTY-NOTICES.txt when the version changes.');

    // esbuild keeps a child service process alive; it holds the scratch install open on Windows.
    esbuild.stop?.();
} finally {
    // Windows keeps the scratch install locked for a moment after the child exits.
    for (let attempt = 0; attempt < 10; attempt++) {
        try {
            fs.rmSync(work, { recursive: true, force: true });
            break;
        } catch (error) {
            if (attempt === 9) {
                console.warn(`could not remove ${work}: ${error.message}`);
                break;
            }
            Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 200);
        }
    }
}
