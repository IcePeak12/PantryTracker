import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';

const root = new URL('../', import.meta.url);

test('published service worker keeps Supabase APIs network-only and supports safe activation', async () => {
  const source = await readFile(new URL('wwwroot/service-worker.published.js', root), 'utf8');
  assert.match(source, /SKIP_WAITING/);
  assert.match(source, /clients\.claim/);
  for (const path of ['/rest/v1/', '/auth/v1/', '/storage/v1/', '/realtime/v1/']) assert.match(source, new RegExp(path.replaceAll('/', '\\/')));
  assert.match(source, /self\.registration\.scope/);
  assert.match(source, /new URL\('index\.html', baseUrl\)/);
});

test('manifest is installable and base-path relative', async () => {
  const manifest = JSON.parse(await readFile(new URL('wwwroot/manifest.webmanifest', root), 'utf8'));
  assert.equal(manifest.lang, 'cs-CZ');
  assert.equal(manifest.display, 'standalone');
  assert.equal(manifest.start_url, './');
  assert.equal(manifest.scope, './');
  assert.deepEqual(manifest.icons.map(icon => icon.sizes).sort(), ['192x192', '512x512']);
});

test('page does not reference a scoped CSS bundle when no scoped styles exist', async () => {
  const index = await readFile(new URL('wwwroot/index.html', root), 'utf8');
  assert.doesNotMatch(index, /PantryTracker\.App\.styles\.css/);
});

test('update adapter announces a waiting worker and activates it on demand', async () => {
  const messages = [];
  const worker = { postMessage: message => messages.push(message) };
  const registration = {
    waiting: worker,
    installing: null,
    addEventListener() {},
    removeEventListener() {},
    update: async () => undefined
  };
  globalThis.document = { baseURI: 'https://example.test/PantryTracker/' };
  globalThis.window = { location: { reload() {} } };
  Object.defineProperty(globalThis, 'navigator', { configurable: true, value: {
    serviceWorker: {
      controller: {},
      register: async url => { assert.equal(url.href, 'https://example.test/PantryTracker/service-worker.js'); return registration; },
      addEventListener() {},
      removeEventListener() {}
    }
  } });
  const notifications = [];
  const { registerPwaUpdates } = await import('../assets/js/pwa.js');

  const adapter = await registerPwaUpdates({ invokeMethodAsync: name => notifications.push(name) });
  adapter.activate();

  assert.deepEqual(notifications, ['UpdateAvailable']);
  assert.deepEqual(messages, [{ type: 'SKIP_WAITING' }]);
  adapter.dispose();
});
