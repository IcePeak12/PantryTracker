import { BarcodeFormat, BrowserCodeReader, BrowserMultiFormatReader } from '@zxing/browser';

const supportedFormats = [
  BarcodeFormat.EAN_13,
  BarcodeFormat.EAN_8,
  BarcodeFormat.UPC_A,
  BarcodeFormat.UPC_E,
  BarcodeFormat.CODE_128
];

export function normalizeBarcode(value) {
  return String(value ?? '').trim().replaceAll(' ', '');
}

export function mapBarcodeFormat(value) {
  if (value === BarcodeFormat.EAN_13) return 'EAN_13';
  if (value === BarcodeFormat.EAN_8) return 'EAN_8';
  if (value === BarcodeFormat.UPC_A) return 'UPC_A';
  if (value === BarcodeFormat.UPC_E) return 'UPC_E';
  if (value === BarcodeFormat.CODE_128) return 'CODE_128';
  const normalized = String(value ?? '').toUpperCase().replaceAll('-', '_').replaceAll(' ', '_');
  return ({ EAN_13: 'EAN_13', EAN_8: 'EAN_8', UPC_A: 'UPC_A', UPC_E: 'UPC_E', CODE_128: 'CODE_128' })[normalized] ?? 'UNKNOWN';
}

export function createBarcodeScanner(dotnet) {
  let reader;
  let controls;
  let videoElement;
  let options;
  let activeCameraId;
  let cameras = [];
  let paused = false;
  let stopped = true;
  let disposed = false;
  let torchAvailable = false;
  let generation = 0;
  let cooldownUntil = 0;
  const seen = new Map();

  const ensureSupported = () => {
    if (!window.isSecureContext) throw scannerError('insecure-context');
    if (!navigator.mediaDevices?.getUserMedia || !navigator.mediaDevices?.enumerateDevices) throw scannerError('not-supported');
  };

  const scannerError = code => Object.assign(new Error(code), { scannerCode: code });

  const stopControls = async () => {
    generation++;
    const current = controls;
    controls = undefined;
    if (current) await Promise.resolve(current.stop()).catch(() => undefined);
    const stream = videoElement?.srcObject;
    if (stream?.getTracks) stream.getTracks().forEach(track => track.stop());
    if (videoElement) { videoElement.pause(); videoElement.srcObject = null; }
    torchAvailable = false;
  };

  const state = () => ({
    isRunning: !stopped,
    isPaused: paused,
    isTorchAvailable: torchAvailable,
    cameras,
    activeCameraId
  });

  const notifyError = async error => {
    if (disposed) return;
    const code = error?.scannerCode
      ?? (error?.name === 'NotAllowedError' || error?.name === 'SecurityError' ? 'permission-denied'
        : error?.name === 'NotFoundError' || error?.name === 'OverconstrainedError' ? 'camera-unavailable'
          : 'unknown');
    await dotnet.invokeMethodAsync('OnScannerError', code);
  };

  const begin = async cameraId => {
    ensureSupported();
    await stopControls();
    const ownGeneration = generation;
    stopped = false;
    paused = false;
    reader = new BrowserMultiFormatReader(undefined, {
      delayBetweenScanAttempts: 100,
      delayBetweenScanSuccess: options.cooldownMilliseconds
    });
    reader.possibleFormats = supportedFormats;
    const video = cameraId
      ? { deviceId: { exact: cameraId }, width: { ideal: options.idealWidth }, height: { ideal: options.idealHeight } }
      : { facingMode: { ideal: 'environment' }, width: { ideal: options.idealWidth }, height: { ideal: options.idealHeight } };
    controls = await reader.decodeFromConstraints({ audio: false, video }, videoElement, async result => {
      if (!result || disposed || stopped || paused || ownGeneration !== generation) return;
      const rawText = result.getText();
      const normalizedText = normalizeBarcode(rawText);
      const now = Date.now();
      const previous = seen.get(normalizedText) ?? 0;
      if (!normalizedText || now < cooldownUntil || now - previous < options.debounceMilliseconds) return;
      seen.set(normalizedText, now);
      cooldownUntil = now + options.cooldownMilliseconds;
      for (const [code, timestamp] of seen) if (now - timestamp >= options.debounceMilliseconds) seen.delete(code);
      await dotnet.invokeMethodAsync('OnBarcodeDetected', rawText, normalizedText, mapBarcodeFormat(result.getBarcodeFormat()), new Date(now).toISOString());
    });
    activeCameraId = cameraId ?? videoElement.srcObject?.getVideoTracks?.()[0]?.getSettings?.().deviceId;
    torchAvailable = typeof controls.switchTorch === 'function';
    cameras = (await BrowserCodeReader.listVideoInputDevices()).map((camera, index) => ({
      deviceId: camera.deviceId,
      label: camera.label || `Kamera ${index + 1}`
    }));
    return state();
  };

  return {
    async start(videoElementId, requestedOptions) {
      if (disposed) throw scannerError('disposed');
      videoElement = document.getElementById(videoElementId);
      if (!(videoElement instanceof HTMLVideoElement)) throw scannerError('not-supported');
      options = requestedOptions;
      try { return await begin(options.cameraId); } catch (error) { stopped = true; await stopControls(); await notifyError(error); throw error; }
    },
    async pause() { if (!stopped && !paused) { paused = true; await stopControls(); } },
    async resume() { if (!stopped && paused) return begin(activeCameraId); return state(); },
    async stop() { stopped = true; paused = false; seen.clear(); await stopControls(); },
    async switchCamera(cameraId) { if (stopped) throw scannerError('camera-unavailable'); return begin(cameraId); },
    async setTorch(enabled) {
      if (!torchAvailable || !controls?.switchTorch) throw scannerError('torch-unavailable');
      await controls.switchTorch(Boolean(enabled));
    },
    async dispose() {
      if (disposed) return;
      disposed = true;
      stopped = true;
      paused = false;
      seen.clear();
      await stopControls();
      dotnet = undefined;
      reader = undefined;
      videoElement = undefined;
    }
  };
}

export function signalScanFeedback(vibrate, sound) {
  if (vibrate && navigator.vibrate) navigator.vibrate(45);
  if (!sound) return;
  try {
    const AudioContext = window.AudioContext || window.webkitAudioContext;
    if (!AudioContext) return;
    const context = new AudioContext();
    const oscillator = context.createOscillator();
    const gain = context.createGain();
    oscillator.frequency.value = 880;
    gain.gain.value = 0.035;
    oscillator.connect(gain); gain.connect(context.destination);
    oscillator.start(); oscillator.stop(context.currentTime + 0.06);
    oscillator.onended = () => context.close();
  } catch { /* Feedback is optional and must never break scanning. */ }
}
