// The isobus.net export the user loaded, kept in this browser's IndexedDB only, so that DDI names are there on the next
// visit. One record: the file's name and its bytes.
const database = 'isoxml-explorer';
const storeName = 'ddi-export';
const key = 'export';

function open() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open(database, 1);
        request.onupgradeneeded = () => request.result.createObjectStore(storeName);
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error ?? new Error('The browser storage cannot be opened.'));
        request.onblocked = () => reject(new Error('The browser storage is in use by another tab.'));
    });
}

async function run(mode, action) {
    const db = await open();
    try {
        return await new Promise((resolve, reject) => {
            const transaction = db.transaction(storeName, mode);
            const request = action(transaction.objectStore(storeName));
            transaction.oncomplete = () => resolve(request.result);
            transaction.onerror = () => reject(transaction.error ?? new Error('The browser storage failed.'));
            transaction.onabort = () => reject(transaction.error ?? new Error('The browser storage refused the change.'));
        });
    } finally {
        db.close();
    }
}

let kept = null;

// The kept file's name, or null; the bytes are fetched apart, as a byte array crosses to .NET only on its own.
export async function readName() {
    kept = (await run('readonly', store => store.get(key))) ?? null;
    return kept?.name ?? null;
}

export function readContent() {
    const content = kept?.content ?? null;
    kept = null;
    return content;
}

export async function write(name, content) {
    await run('readwrite', store => store.put({ name, content }, key));
}

export async function remove() {
    await run('readwrite', store => store.delete(key));
}
