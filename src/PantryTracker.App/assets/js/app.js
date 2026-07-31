import '@tabler/core/dist/js/tabler.min.js';
export { createBarcodeScanner, mapBarcodeFormat, normalizeBarcode, signalScanFeedback } from './barcode-scanner.js';
export { processThumbnail } from './thumbnail-processor.js';
export { offlineGetSnapshot, offlineSaveSnapshot, offlineGetOperations, offlineSaveOperation, offlineDeleteOperation } from './offline-store.js';
export { registerPwaUpdates } from './pwa.js';

const openSheets = new Map();
const themeStorageKey = 'pantry.theme';
const colorScheme = window.matchMedia('(prefers-color-scheme: dark)');
const getThemePreference = () => localStorage.getItem(themeStorageKey) || 'system';
const applyTheme = () => {
  const preference = getThemePreference();
  const theme = preference === 'system' ? (colorScheme.matches ? 'dark' : 'light') : preference;
  document.documentElement.dataset.bsTheme = theme;
  return theme;
};
colorScheme.addEventListener('change', () => {
  if (getThemePreference() === 'system') applyTheme();
});
applyTheme();

export function getTheme() { return document.documentElement.dataset.bsTheme === 'dark' ? 'dark' : 'light'; }
export function toggleTheme() {
  const theme = getTheme() === 'dark' ? 'light' : 'dark';
  localStorage.setItem(themeStorageKey, theme);
  document.documentElement.dataset.bsTheme = theme;
  return theme;
}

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
  const root = id.startsWith('selector:') ? document.querySelector(id.slice(9)) : document.getElementById(id);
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
  const root = id.startsWith('selector:') ? document.querySelector(id.slice(9)) : document.getElementById(id);
  if (state && root) root.removeEventListener('keydown', state.onKey);
  document.body.classList.remove('sheet-open');
  state?.previous?.focus();
  openSheets.delete(id);
}
