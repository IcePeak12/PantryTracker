export async function registerPwaUpdates(dotnet) {
  if (!('serviceWorker' in navigator)) return { supported: false, dispose() {}, check() {}, activate() {} };
  const serviceWorkerUrl = new URL('service-worker.js', document.baseURI);
  const registration = await navigator.serviceWorker.register(serviceWorkerUrl, { updateViaCache: 'none' });
  let disposed = false;
  let reloading = false;
  const notifyWaiting = () => { if (!disposed && registration.waiting) dotnet.invokeMethodAsync('UpdateAvailable'); };
  const onUpdateFound = () => {
    const worker = registration.installing;
    if (!worker) return;
    worker.addEventListener('statechange', () => { if (worker.state === 'installed' && navigator.serviceWorker.controller) notifyWaiting(); });
  };
  const onControllerChange = () => { if (reloading) window.location.reload(); };
  registration.addEventListener('updatefound', onUpdateFound);
  navigator.serviceWorker.addEventListener('controllerchange', onControllerChange);
  notifyWaiting();
  return {
    supported: true,
    check: () => registration.update(),
    activate: () => { if (registration.waiting) { reloading = true; registration.waiting.postMessage({ type: 'SKIP_WAITING' }); } },
    dispose: () => { disposed = true; registration.removeEventListener('updatefound', onUpdateFound); navigator.serviceWorker.removeEventListener('controllerchange', onControllerChange); }
  };
}
