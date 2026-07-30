export async function processThumbnail(streamReference, contentType, length) {
  const allowed = new Set(['image/jpeg', 'image/png', 'image/webp']);
  if (!allowed.has(contentType)) throw new Error('unsupported-image-type');
  if (length <= 0 || length > 10 * 1024 * 1024) throw new Error('image-too-large');
  const source = new Blob([await streamReference.arrayBuffer()], { type: contentType });
  let bitmap;
  try {
    bitmap = await createImageBitmap(source, { imageOrientation: 'from-image' });
    const side = Math.min(bitmap.width, bitmap.height);
    const target = Math.min(256, side);
    const canvas = document.createElement('canvas');
    canvas.width = target; canvas.height = target;
    const context = canvas.getContext('2d', { alpha: false });
    if (!context) throw new Error('canvas-unavailable');
    context.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, target, target);
    let content = 'image/webp';
    let blob = await canvasToBlob(canvas, content, .82);
    if (!blob || blob.type !== content) { content = 'image/jpeg'; blob = await canvasToBlob(canvas, content, .84); }
    if (!blob) throw new Error('image-export-failed');
    const bytes = new Uint8Array(await blob.arrayBuffer());
    const previewUrl = await blobToDataUrl(blob);
    context.clearRect(0, 0, target, target);
    canvas.width = 0; canvas.height = 0;
    return { data: bytes, contentType: content, extension: content === 'image/webp' ? 'webp' : 'jpg', previewUrl };
  } finally { bitmap?.close(); }
}

function canvasToBlob(canvas, type, quality) { return new Promise(resolve => canvas.toBlob(resolve, type, quality)); }
function blobToDataUrl(blob) { return new Promise((resolve, reject) => { const reader = new FileReader(); reader.onload = () => resolve(reader.result); reader.onerror = reject; reader.readAsDataURL(blob); }); }
