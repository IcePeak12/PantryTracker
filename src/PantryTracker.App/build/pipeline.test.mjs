import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readFile } from 'node:fs/promises';

test('frontend pipeline has no CDN references', async () => {
  const source = await readFile('assets/styles/index.css', 'utf8');
  assert.equal(source.includes('https://'), false);
});
