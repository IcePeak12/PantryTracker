import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtemp, mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

const scriptPath = fileURLToPath(new URL('./configure-pages.mjs', import.meta.url));

const hash = content => `sha256-${createHash('sha256').update(content).digest('base64')}`;

test('configures the Pages base path and refreshes service worker integrity hashes', async () => {
  const temporaryRoot = await mkdtemp(path.join(os.tmpdir(), 'pantry-pages-'));
  const publishRoot = path.join(temporaryRoot, 'wwwroot');

  try {
    await mkdir(publishRoot);
    const originalIndex = '<html><head><base href="/" /></head></html>\n';
    const originalSettings = '{"Supabase":{"Url":"","PublishableKey":""}}\n';
    const originalManifest = '{"name":"PantryTracker"}\n';
    await writeFile(path.join(publishRoot, 'index.html'), originalIndex);
    await writeFile(path.join(publishRoot, 'appsettings.json'), originalSettings);
    await writeFile(path.join(publishRoot, 'manifest.webmanifest'), originalManifest);
    await writeFile(
      path.join(publishRoot, 'service-worker-assets.js'),
      `self.assetsManifest = ${JSON.stringify({
        version: 'old',
        assets: [
          { hash: hash(originalIndex), url: 'index.html' },
          { hash: hash(originalSettings), url: 'appsettings.json' },
          { hash: hash(originalManifest), url: 'manifest.webmanifest' }
        ]
      }, null, 2)};\n`
    );

    const result = spawnSync(process.execPath, [scriptPath, publishRoot], {
      encoding: 'utf8',
      env: {
        ...process.env,
        REPOSITORY_NAME: 'PantryTracker',
        SUPABASE_URL: 'https://example.supabase.co',
        SUPABASE_PUBLISHABLE_KEY: 'sb_publishable_example'
      }
    });
    assert.equal(result.status, 0, result.stderr);

    const index = await readFile(path.join(publishRoot, 'index.html'), 'utf8');
    const fallback = await readFile(path.join(publishRoot, '404.html'), 'utf8');
    assert.match(index, /<base href="\/PantryTracker\/" \/>/);
    assert.equal(fallback, index);

    const assetsSource = await readFile(path.join(publishRoot, 'service-worker-assets.js'), 'utf8');
    const assets = JSON.parse(assetsSource.match(/^self\.assetsManifest\s*=\s*({[\s\S]*})\s*;\s*$/)[1]);
    assert.notEqual(assets.version, 'old');
    for (const asset of assets.assets) {
      const content = await readFile(path.join(publishRoot, asset.url));
      assert.equal(asset.hash, hash(content), `${asset.url} has a stale integrity hash`);
    }
  } finally {
    await rm(temporaryRoot, { recursive: true, force: true });
  }
});
