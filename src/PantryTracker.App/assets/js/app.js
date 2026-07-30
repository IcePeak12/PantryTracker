import '@tabler/core/dist/js/tabler.min.js';
import { BrowserMultiFormatReader } from '@zxing/browser';

const openSheets = new Map();

export function storageGet(key) { return localStorage.getItem(key); }
export function storageSet(key, value) { localStorage.setItem(key, value); }
export function storageRemove(key) { localStorage.removeItem(key); }
export function isOnline() { return navigator.onLine; }
export function focusElement(id) { document.getElementById(id)?.focus(); }

export function registerConnectivity(dotnet) {
  const notify = () => dotnet.invokeMethodAsync('SetOnline', navigator.onLine);
  window.addEventListener('online', notify);
  window.addEventListener('offline', notify);
  return { dispose: () => { window.removeEventListener('online', notify); window.removeEventListener('offline', notify); } };
}

export function openSheet(id, dotnet) {
  const root = document.getElementById(id);
  if (!root) return;
  const previous = document.activeElement;
  const focusables = () => [...root.querySelectorAll('button:not([disabled]), input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])')];
  const onKey = event => {
    if (event.key === 'Escape') { event.preventDefault(); dotnet.invokeMethodAsync('RequestClose'); return; }
    if (event.key !== 'Tab') return;
    const items = focusables();
    if (!items.length) return;
    const first = items[0]; const last = items[items.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  };
  root.addEventListener('keydown', onKey);
  document.body.classList.add('sheet-open');
  (focusables()[0] ?? root).focus();
  openSheets.set(id, { previous, onKey });
}

export function closeSheet(id) {
  const state = openSheets.get(id);
  const root = document.getElementById(id);
  if (state && root) root.removeEventListener('keydown', state.onKey);
  document.body.classList.remove('sheet-open');
  state?.previous?.focus();
  openSheets.delete(id);
}

export function createBarcodeReader() { return new BrowserMultiFormatReader(); }
