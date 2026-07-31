import assert from 'node:assert/strict';
import { test } from 'node:test';

class FakeFileReader {
  readAsDataURL() {
    this.result = 'data:image/webp;base64,AQID';
    this.onload();
  }
}

globalThis.FileReader = FakeFileReader;
globalThis.URL = {
  createObjectURL: () => 'blob:thumbnail',
  revokeObjectURL: () => undefined
};
globalThis.document = {
  createElement: name => name === 'img'
    ? { naturalWidth: 640, naturalHeight: 480, decode: async () => undefined }
    : {
        getContext: () => ({ drawImage() {}, clearRect() {} }),
        toBlob: callback => callback(new Blob([new Uint8Array([1, 2, 3])], { type: 'image/webp' }))
      }
};

const { processThumbnail } = await import('../assets/js/thumbnail-processor.js');

test('thumbnail processor accepts a mobile HEIC image without createImageBitmap', async () => {
  const result = await processThumbnail({ arrayBuffer: async () => new ArrayBuffer(4) }, 'image/heic', 4);

  assert.equal(result.contentType, 'image/webp');
  assert.equal(result.extension, 'webp');
  assert.deepEqual([...result.data], [1, 2, 3]);
  assert.match(result.previewUrl, /^data:image\/webp/);
});
