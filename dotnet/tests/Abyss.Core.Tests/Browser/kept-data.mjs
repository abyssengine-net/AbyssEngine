// The page's keeping of a player's data (dotnet/build/player-web/page/abyss-web.js, keepNow and
// loadKept), run in Node: the page loaded as a browser loads it, its files written through the WASI
// calls the engine makes, kept in an IndexedDB that holds them between "page loads" (each a fresh copy
// of the module), and its WebCrypto Node's own. Run by BrowserStorageTests with the page's path:
//
//   node kept-data.mjs <abyss-web.js>
//
// The IndexedDB here holds what it is given as it is, and is as strict as a browser's about a
// transaction: one is active only in the task that made it, so a request after an await of anything
// else - a WebCrypto call - is refused, as a browser refuses it.

import assert from "node:assert/strict";
import { pathToFileURL } from "node:url";

const page = process.argv[2];
assert.ok(page, "the page's path is its argument");

const later = (work) => setTimeout(work, 0);

// --- An IndexedDB of the parts the page uses ---------------------------------------------------

const databases = new Map();

class Request {
  constructor() {
    this.result = undefined;
    this.error = null;
    this.onsuccess = null;
    this.onerror = null;
    this.onupgradeneeded = null;
  }
}

class Transaction {
  constructor(data, names, mode) {
    this.data = data;
    this.names = [names].flat();
    this.mode = mode;
    this.active = true;
    this.pending = 0;
    this.failed = null;
    this.done = false;
    this.oncomplete = null;
    this.onerror = null;
    later(() => {
      this.active = false;
      this.settle();
    });
  }

  objectStore(name) {
    assert.ok(this.names.includes(name), `the transaction was not opened on ${name}`);
    return new Store(this, name);
  }

  request(work) {
    if (!this.active || this.done) throw new Error("TransactionInactiveError: a request after the transaction's task ended");
    const request = new Request();
    this.pending++;
    later(() => {
      try {
        request.result = work();
        request.onsuccess?.({ target: request });
      } catch (error) {
        request.error = error;
        request.onerror?.({ target: request });
        this.failed = error;
      }
      this.pending--;
      this.settle();
    });
    return request;
  }

  settle() {
    if (this.done || this.active || this.pending > 0) return;
    this.done = true;
    this.error = this.failed;
    later(() => (this.failed ? this.onerror?.() : this.oncomplete?.()));
  }
}

class Store {
  constructor(transaction, name) {
    this.transaction = transaction;
    this.records = transaction.data.stores.get(name);
  }

  writable() {
    assert.equal(this.transaction.mode, "readwrite", "a write in a read-only transaction");
  }

  put(value, key) {
    this.writable();
    return this.transaction.request(() => void this.records.set(key, value));
  }

  add(value, key) {
    this.writable();
    return this.transaction.request(() => {
      if (this.records.has(key)) throw new Error("ConstraintError: the key is there already");
      this.records.set(key, value);
    });
  }

  delete(key) {
    this.writable();
    return this.transaction.request(() => void this.records.delete(key));
  }

  get(key) {
    return this.transaction.request(() => this.records.get(key));
  }

  getAll() {
    return this.transaction.request(() => [...this.records.values()]);
  }

  getAllKeys() {
    return this.transaction.request(() => [...this.records.keys()]);
  }
}

class Database {
  constructor(data) {
    this.data = data;
    this.objectStoreNames = { contains: (name) => data.stores.has(name) };
  }

  createObjectStore(name) {
    this.data.stores.set(name, new Map());
  }

  transaction(names, mode = "readonly") {
    return new Transaction(this.data, names, mode);
  }

  close() {}
}

globalThis.indexedDB = {
  open(name, version) {
    const request = new Request();
    later(() => {
      let data = databases.get(name);
      if (!data) databases.set(name, (data = { version: 0, stores: new Map() }));
      request.result = new Database(data);
      if (version > data.version) {
        const oldVersion = data.version;
        data.version = version;
        request.onupgradeneeded?.({ oldVersion });
      }
      request.onsuccess?.();
    });
    return request;
  },
};

globalThis.addEventListener = () => {};

// --- The page, loaded afresh for each page load -------------------------------------------------

const ROOT = 3, CREAT = 1, TRUNC = 8, NOENT = 44;
let loads = 0;

async function load() {
  const module = await import(`${pathToFileURL(page).href}?load=${++loads}`);
  const memory = new WebAssembly.Memory({ initial: 1 });
  module.attach(memory);
  const view = () => new DataView(memory.buffer);
  const bytes = () => new Uint8Array(memory.buffer);
  const text = (at, value) => {
    const encoded = new TextEncoder().encode(value);
    bytes().set(encoded, at);
    return encoded.length;
  };
  const call = (result, what) => assert.equal(result, 0, `${what} answered ${result}`);
  return {
    module,
    mkdir(path) {
      call(module.path_create_directory(ROOT, 1024, text(1024, path)), `making ${path}`);
    },
    write(path, data) {
      call(module.path_open(ROOT, 0, 1024, text(1024, path), CREAT | TRUNC, 0n, 0n, 0, 4096), `opening ${path}`);
      const handle = view().getUint32(4096, true);
      bytes().set(data, 8192);
      view().setUint32(4100, 8192, true);
      view().setUint32(4104, data.length, true);
      call(module.fd_write(handle, 4100, 1, 4108), `writing ${path}`);
      call(module.fd_close(handle), `closing ${path}`);
    },
    rename(from, to) {
      const fromLength = text(1024, from);
      call(module.path_rename(ROOT, 1024, fromLength, ROOT, 2048, text(2048, to)), `moving ${from}`);
    },
    read(path) {
      const opened = module.path_open(ROOT, 0, 1024, text(1024, path), 0, 0n, 0n, 0, 4096);
      if (opened === NOENT) return null;
      call(opened, `opening ${path}`);
      const handle = view().getUint32(4096, true);
      view().setUint32(4100, 8192, true);
      view().setUint32(4104, 4096, true);
      call(module.fd_read(handle, 4100, 1, 4108), `reading ${path}`);
      const read = view().getUint32(4108, true);
      call(module.fd_close(handle), `closing ${path}`);
      return bytes().slice(8192, 8192 + read);
    },
  };
}

const files = () => databases.get("abyss-player-data").stores.get("files");
const keys = () => databases.get("abyss-player-data").stores.get("keys");
const contains = (haystack, needle) =>
  haystack.some((_, at) => needle.every((byte, i) => haystack[at + i] === byte));

const FOLDER = "data/Null Software/Prism";
const KEY = `/${FOLDER}/.protected-key`;
const PROTECTED = `/${FOLDER}/auth.protected`;
const key = new Uint8Array(33).map((_, at) => (at === 0 ? 0 : 200 + at));
const sealedFile = new Uint8Array([1, 9, 9, 9]);

// 1. The engine writes the key as it writes any file, beside itself and moved over: kept sealed,
//    by a page key no one can read, and a protected file of its own as it is.
{
  const first = await load();
  await first.module.loadKept();
  first.mkdir("data/Null Software");
  first.mkdir(FOLDER);
  first.write(`${FOLDER}/.protected-key.writing`, key);
  first.rename(`${FOLDER}/.protected-key.writing`, `${FOLDER}/.protected-key`);
  first.write(`${FOLDER}/auth.protected`, sealedFile);
  await first.module.keepNow();

  const kept = files().get(KEY);
  assert.equal(kept.kind, "sealed", "the key is kept sealed");
  assert.ok(!contains([...kept.data], [...key.slice(1, 17)]), "nothing of the key in the clear");
  assert.equal(files().get(PROTECTED).kind, "file", "a protected file is kept as the engine wrote it");
  assert.ok(!files().has(`${KEY}.writing`), "the file written beside it is not kept");
  const pageKey = keys().get("sealing");
  assert.equal(pageKey.extractable, false, "the page's key cannot be read");
  assert.deepEqual(pageKey.usages.sort(), ["decrypt", "encrypt"]);
}

// 2. The next load opens it onto the disk as the engine wrote it; written again, it is sealed again
//    with the same page key.
{
  const second = await load();
  await second.module.loadKept();
  assert.deepEqual(second.read(`${FOLDER}/.protected-key`), key);
  assert.deepEqual(second.read(`${FOLDER}/auth.protected`), sealedFile);

  const pageKey = keys().get("sealing");
  second.write(`${FOLDER}/.protected-key`, key);
  await second.module.keepNow();
  assert.equal(files().get(KEY).kind, "sealed");
  assert.equal(keys().get("sealing"), pageKey, "one page key, kept");
}

// 3. Storage whose page key is gone - copied into another browser - leaves the key off the disk, so
//    the engine makes a new one, and the rest as it was.
{
  const pageKey = keys().get("sealing");
  keys().delete("sealing");
  const copied = await load();
  await copied.module.loadKept();
  assert.equal(copied.read(`${FOLDER}/.protected-key`), null, "a key that cannot be opened is left out");
  assert.deepEqual(copied.read(`${FOLDER}/auth.protected`), sealedFile);
  keys().set("sealing", pageKey);
}

// 4. A record changed in the storage is left out too.
{
  const kept = files().get(KEY);
  const changed = { ...kept, data: kept.data.slice() };
  changed.data[0] ^= 1;
  files().set(KEY, changed);
  const tampered = await load();
  await tampered.module.loadKept();
  assert.equal(tampered.read(`${FOLDER}/.protected-key`), null, "a changed key is left out");
}

// 5. A page with no crypto.subtle, as one served over plain HTTP is, keeps the key as it is.
{
  const crypto = globalThis.crypto;
  Object.defineProperty(globalThis, "crypto", { value: { getRandomValues: (array) => crypto.getRandomValues(array) }, configurable: true });
  try {
    const plain = await load();
    await plain.module.loadKept();
    plain.write(`${FOLDER}/.protected-key`, key);
    await plain.module.keepNow();
    assert.equal(files().get(KEY).kind, "file", "kept as it is");
    const again = await load();
    await again.module.loadKept();
    assert.deepEqual(again.read(`${FOLDER}/.protected-key`), key);
  } finally {
    Object.defineProperty(globalThis, "crypto", { value: crypto, configurable: true });
  }
}

console.log("kept data: every check passed");
process.exit(0);
