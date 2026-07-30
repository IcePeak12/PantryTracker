import assert from 'node:assert/strict';
import { test } from 'node:test';

globalThis.window = { isSecureContext: true };

const scanner = await import('../assets/js/barcode-scanner.js');

test('barcode normalization preserves leading zeroes', () => {
  assert.equal(scanner.normalizeBarcode(' 00 123 '), '00123');
});

test('ZXing format mapping is restricted to supported one dimensional formats', () => {
  assert.equal(scanner.mapBarcodeFormat('EAN_13'), 'EAN_13');
  assert.equal(scanner.mapBarcodeFormat('UPC-A'), 'UPC_A');
  assert.equal(scanner.mapBarcodeFormat('QR_CODE'), 'UNKNOWN');
});
