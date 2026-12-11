// Rebuilds wwwroot/directions from the `@maplibre/maplibre-gl-directions` npm package:
//   wwwroot/directions/maplibre-gl-directions.js   ESM bundle (as shipped)
//   wwwroot/directions/LICENSE                     upstream license
//   wwwroot/directions/VERSION                     pinned upstream version
//
// The upstream package has no runtime `maplibre-gl` import: the instance receives the
// map object, so the bundle is copied as-is.
//
// Usage:
//   node scripts/vendor-directions.mjs            # rebuild from VENDORED_VERSION
//   node scripts/vendor-directions.mjs 0.10.1
//
// Run this whenever VENDORED_VERSION changes, then bump THIRD-PARTY-NOTICES.txt.
// Behind a TLS-intercepting proxy, run with NODE_TLS_REJECT_UNAUTHORIZED=0.

import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const pluginRoot = path.resolve(here, '..');

// Pin lives here (and in THIRD-PARTY-NOTICES.txt); there is no package.json in this
// folder on purpose, so `npm install` at the repo root never walks into it.
const VENDORED_VERSION = '0.10.1';

const isWindows = process.platform === 'win32';
const requested = process.argv[2];
const version = requested ?? VENDORED_VERSION;
const work = fs.mkdtempSync(path.join(os.tmpdir(), 'vendor-directions-'));
const targetDir = path.join(pluginRoot, 'wwwroot', 'directions');
const packageDir = path.join(work, 'node_modules', '@maplibre', 'maplibre-gl-directions');

try {
    fs.writeFileSync(
        path.join(work, 'package.json'),
        JSON.stringify({ name: 'vendor-directions', private: true, type: 'module' }),
    );

    console.log(`installing @maplibre/maplibre-gl-directions@${version} in ${work}`);
    const npm = isWindows
        ? spawnSync(`npm install --no-audit --no-fund --silent @maplibre/maplibre-gl-directions@${version}`, {
              cwd: work,
              stdio: 'inherit',
              shell: true,
          })
        : spawnSync('npm', ['install', '--no-audit', '--no-fund', '--silent', `@maplibre/maplibre-gl-directions@${version}`], {
              cwd: work,
              stdio: 'inherit',
          });
    if (npm.status !== 0) {
        throw new Error(`npm install failed with status ${npm.status}`);
    }

    const installed = JSON.parse(fs.readFileSync(path.join(packageDir, 'package.json'), 'utf8')).version;

    fs.mkdirSync(targetDir, { recursive: true });

    const source = path.join(packageDir, 'dist', 'maplibre-gl-directions.js');
    const banner = `/*! @maplibre/maplibre-gl-directions v${installed} | MIT | https://github.com/maplibre/maplibre-gl-directions */\n`;
    fs.writeFileSync(path.join(targetDir, 'maplibre-gl-directions.js'), banner + fs.readFileSync(source, 'utf8'));

    fs.copyFileSync(path.join(packageDir, 'LICENSE'), path.join(targetDir, 'LICENSE'));
    fs.writeFileSync(path.join(targetDir, 'VERSION'), `${installed}\n`);

    console.log(`\nvendored @maplibre/maplibre-gl-directions@${installed} -> ${path.relative(pluginRoot, targetDir)}`);
    console.log('Update THIRD-PARTY-NOTICES.txt when the version changes.');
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
