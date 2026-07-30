const databaseName = 'pantry-tracker-offline';
const databaseVersion = 1;
const snapshotStore = 'snapshots';
const operationStore = 'operations';

function openDatabase() {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open(databaseName, databaseVersion);
    request.onupgradeneeded = () => {
      const database = request.result;
      if (!database.objectStoreNames.contains(snapshotStore)) database.createObjectStore(snapshotStore, { keyPath: 'householdId' });
      if (!database.objectStoreNames.contains(operationStore)) {
        const store = database.createObjectStore(operationStore, { keyPath: 'clientOperationId' });
        store.createIndex('createdAt', 'createdAt');
      }
    };
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error ?? new Error('indexeddb-open-failed'));
  });
}

async function transaction(storeName, mode, work) {
  const database = await openDatabase();
  try {
    return await new Promise((resolve, reject) => {
      const tx = database.transaction(storeName, mode);
      const request = work(tx.objectStore(storeName));
      let result = null;
      request.onsuccess = () => { result = request.result ?? null; };
      request.onerror = () => reject(request.error ?? new Error('indexeddb-request-failed'));
      tx.oncomplete = () => resolve(result);
      tx.onabort = () => reject(tx.error ?? new Error('indexeddb-transaction-aborted'));
      tx.onerror = () => reject(tx.error ?? new Error('indexeddb-transaction-failed'));
    });
  } finally { database.close(); }
}

export function offlineGetSnapshot(householdId) { return transaction(snapshotStore, 'readonly', store => store.get(householdId)); }
export function offlineSaveSnapshot(snapshot) { return transaction(snapshotStore, 'readwrite', store => store.put(snapshot)); }
export function offlineGetOperations() { return transaction(operationStore, 'readonly', store => store.getAll()).then(items => (items ?? []).sort((a, b) => String(a.createdAt).localeCompare(String(b.createdAt)))); }
export function offlineSaveOperation(operation) { return transaction(operationStore, 'readwrite', store => store.put(operation)); }
export function offlineDeleteOperation(clientOperationId) { return transaction(operationStore, 'readwrite', store => store.delete(clientOperationId)); }
