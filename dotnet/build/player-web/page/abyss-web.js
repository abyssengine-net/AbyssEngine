// A game built with AbyssEngine, in a browser: what its WebAssembly module asks of the page. Written by
// a build from dotnet/build/player-web/page/abyss-web.js; see abyss_core::web in the engine.
//
// The calls of WASI's first version (wasi_snapshot_preview1) that the game's C library makes, answered
// here: clocks, random bytes, the console, and a disk in memory at "/" (WASI's first directory, number
// 3) holding the files the page fetched, its packs among them. /data, a player's data, is kept in the
// browser's IndexedDB: read back before the game starts (loadKept) and written as it changes.
//
// And the browser's own rules a game meets: its sound starts with the player's first press or click
// (resumeAudioOnInput), as a browser starts none before; and the mouse stays locked to it while it
// wants it, Escape that lets it go told to the game as Escape is (keepPointerLock); and every finger on
// its canvas is the game's, which the browser would pan and zoom the page with (keepTouches). And which
// of its modules the browser plays, one for each graphics API the game was built for (graphicsFor).
//
// And a web page the game opens (abyss_core::link), in a new tab: abyssOpenLink, which the engine
// calls by that name, there as soon as this file is. A browser opens a tab for a page only in answer
// to a click or a key, which a link the game opens a frame after one still is; one it refuses
// anyway waits for the player's next click or key, inside which it is opened. And whether the player
// points with a finger (abyssTouchScreen), which the engine asks as the game starts. And whether the
// browser asks before the page is left (abyssHoldLeave), while the game holds its quit.
//
// And the game's own scripts, its web/ folder, and the calls between them and its code
// (abyss_core::page): a [JSImport] method calls a function of the script named after its class
// (abyssPageCall), and the page calls a [JSExport] method through the game.js the build writes
// (callGame), answered at the start of the game's next frame (abyssGameSettled).
//
// And the game played on its page (play): the module for the graphics API the browser draws through
// and the packs fetched, the scripts loaded, and the game started, the page told how far along it
// is, what it is doing and why it could not. Every page a build writes calls it, the engine's
// templates and a game's own, so a page is its looks alone.

// What the build says of the game, written into this file as it writes the page: its name, its packs
// with the main one first, the graphics APIs it was built for, each a module, its scripts, and the
// size of each module and pack, as a server that compresses them, or sends them in chunks, says
// another or none.
const built = /* @ABYSS_BUILT@ */ { title: "", packs: [], graphics: [], scripts: [], sizes: {} };
const named = { webgpu: "WebGPU", webgl2: "WebGL2" };


let memory;
const ROOT = 3;
const KEPT = "/data";
const pending = { 1: "", 2: "" };

// path -> { kind: "file", data: Uint8Array, size } | { kind: "dir" }
const nodes = new Map([["/", { kind: "dir" }]]);
// handle -> { path, node, at, append }
const open = new Map();
let nextHandle = 10;

const SUCCESS = 0, BADF = 8, EXIST = 20, INVAL = 28, ISDIR = 31, NOSYS = 52, NOENT = 44, NOTDIR = 54, NOTEMPTY = 55, SPIPE = 70;
const DIR = 3, FILE = 4, CHAR = 2;

// A link the game asked to open that the browser refused a tab for, until the next click or key.
let waitingLink = null;
const openTab = (url) => {
  const tab = window.open(url, "_blank");
  if (tab) tab.opener = null;
  return tab !== null;
};
globalThis.abyssOpenLink = (url) => {
  if (!openTab(url)) waitingLink = url;
};

// Whether the browser asks before the game's page is left (abyss_core::leave): its own question,
// "Leave site?", the only one a page may have asked as its tab closes or reloads, held while the
// game says it has something to lose.
const askBeforeLeaving = (event) => {
  event.preventDefault();
  event.returnValue = "";
};
globalThis.abyssHoldLeave = (held) => {
  if (held) addEventListener("beforeunload", askBeforeLeaving);
  else removeEventListener("beforeunload", askBeforeLeaving);
};

// Whether the player points with a finger, as a phone or a tablet has them do: what gives a game's
// documents the class "touch", and opens a dropdown's list in the middle of the screen
// (abyss_core::ui::style::UiTouch). The browser's own answer for its primary pointer, as CSS's
// (pointer: coarse) is: a laptop with a touch screen still points with its mouse.
globalThis.abyssTouchScreen = () => matchMedia("(pointer: coarse)").matches;

// How far in from each edge of the game's canvas what covers the page reaches, a phone's notch or
// its rounded corners: CSS's env(safe-area-inset-*) over the canvas, in the page's pixels, which are
// the game's logical ones; measured as the page is resized or turned, and the engine told how many
// times it measured another, which it asks each frame (abyss_core::display, the safe area). A
// browser gives insets only to a page whose viewport covers the whole screen (viewport-fit=cover).
let safeArea = [0, 0, 0, 0];
let safeAreaTold = 0;
let safeAreaProbe = null;
function measureSafeArea() {
  if (!document.body) return;
  if (!safeAreaProbe) {
    safeAreaProbe = document.createElement("div");
    safeAreaProbe.style.cssText =
      "position: fixed; left: 0; top: 0; width: 0; height: 0; visibility: hidden; pointer-events: none;" +
      "padding: env(safe-area-inset-top) env(safe-area-inset-right) env(safe-area-inset-bottom) env(safe-area-inset-left)";
    document.body.append(safeAreaProbe);
  }
  const padded = getComputedStyle(safeAreaProbe);
  const inset = (side) => parseFloat(padded[`padding${side}`]) || 0;
  const width = document.documentElement.clientWidth;
  const height = document.documentElement.clientHeight;
  const canvas = document.getElementById("abyss")?.getBoundingClientRect() ?? { top: 0, left: 0, right: width, bottom: height };
  const measured = [
    Math.max(0, inset("Top") - canvas.top),
    Math.max(0, inset("Right") - (width - canvas.right)),
    Math.max(0, inset("Bottom") - (height - canvas.bottom)),
    Math.max(0, inset("Left") - canvas.left),
  ];
  if (measured.some((value, side) => value !== safeArea[side])) {
    safeArea = measured;
    safeAreaTold++;
  }
}
addEventListener("resize", measureSafeArea);
addEventListener("orientationchange", measureSafeArea);
globalThis.abyssSafeAreaTold = () => {
  if (!safeAreaProbe) measureSafeArea();
  return safeAreaTold;
};
globalThis.abyssSafeArea = () => new Float64Array(safeArea);

// How the player's browser writes numbers, for the language it is set to: its decimal separator,
// then its zero digit, as a number field writes a number (abyss_core::localization::system).
globalThis.abyssNumberFormat = () => {
  const parts = new Intl.NumberFormat(undefined, { useGrouping: false }).formatToParts(1.5);
  const separator = parts.find((part) => part.type === "decimal")?.value ?? ".";
  const zero = new Intl.NumberFormat().format(0);
  return separator + zero;
};

// A phone's keyboard for the game's text and number fields (abyss_core::ui::keyboard, web): a field
// of the page's, hidden, which a browser shows its keyboard for as it shows none for a canvas. The
// engine tells the page where the game's fields are on the canvas and which keys each takes, and a
// finger lifted on one focuses the page's field there and then, as iOS's Safari opens a keyboard
// only from the finger's own handler; the engine keeps the two fields saying the same, reads Done,
// and lets go of the page's field as the game's lets go of focus. On a touch screen alone.
const keyboard = { field: null, kind: "", rects: new Float64Array(0), kinds: [], done: 0, held: false };
const KEYS = {
  text: { type: "text", inputMode: "text" },
  digits: { type: "text", inputMode: "numeric" },
  decimal: { type: "text", inputMode: "decimal" },
  // A number that takes a minus: a pad of digits has none.
  signed: { type: "text", inputMode: "text" },
  phone: { type: "text", inputMode: "tel" },
  email: { type: "text", inputMode: "email" },
  url: { type: "text", inputMode: "url" },
  password: { type: "password", inputMode: "text" },
  pin: { type: "password", inputMode: "numeric" },
};
function keyboardField() {
  if (keyboard.field) return keyboard.field;
  const field = document.createElement("input");
  field.setAttribute("enterkeyhint", "done");
  field.setAttribute("aria-hidden", "true");
  // Seen by the browser, which shows no keyboard for a field hidden or off the page, but not by the
  // player: clear, its caret too, at the top of the page, where a keyboard never covers it, so the
  // browser does not scroll the page to show it; of 16 pixels, as iOS zooms into a smaller field.
  field.style.cssText =
    "position: fixed; left: 0; top: 0; width: 1px; height: 1px; margin: 0; padding: 0; border: 0; opacity: 0;" +
    "font-size: 16px; caret-color: transparent; pointer-events: none;";
  field.addEventListener("keydown", (event) => {
    if (event.key !== "Enter") return;
    event.preventDefault();
    keyboard.done++;
  });
  document.body.append(field);
  keyboard.field = field;
  return field;
}
function dressKeyboard(kind) {
  const field = keyboardField();
  if (keyboard.kind === kind) return field;
  const keys = KEYS[kind] ?? KEYS.text;
  field.type = keys.type;
  field.inputMode = keys.inputMode;
  // Suggestions and capitals for prose alone: none for an address, a number or a secret.
  const prose = kind === "text";
  field.autocomplete = prose ? "on" : "off";
  field.setAttribute("autocapitalize", prose ? "sentences" : "off");
  field.setAttribute("autocorrect", prose ? "on" : "off");
  field.spellcheck = prose;
  keyboard.kind = kind;
  return field;
}
const keyboardFocused = () => keyboard.field !== null && document.activeElement === keyboard.field;
// How far up the keyboard reaches over the canvas, in the page's pixels: what of the canvas the
// browser's visual viewport leaves below it, as the keyboard shrinks that and not the page.
function keyboardCovered() {
  const view = globalThis.visualViewport;
  const canvas = document.getElementById("abyss");
  if (!view || !canvas || !keyboardFocused()) return 0;
  return Math.max(0, canvas.getBoundingClientRect().bottom - (view.offsetTop + view.height));
}
// The game's field a point of the page is on, by its place in what the engine told; -1 for none.
function keyboardFieldAt(x, y) {
  const canvas = document.getElementById("abyss");
  if (!canvas) return -1;
  const box = canvas.getBoundingClientRect();
  const rects = keyboard.rects;
  for (let at = 0; at * 4 + 3 < rects.length; at++) {
    const left = box.left + rects[at * 4], top = box.top + rects[at * 4 + 1];
    if (x >= left && x <= left + rects[at * 4 + 2] && y >= top && y <= top + rects[at * 4 + 3]) return at;
  }
  return -1;
}
// winit focuses the canvas as each finger comes down (winit 0.30.13, web_sys/pointer.rs:113-119),
// which would close the keyboard at every touch: whether the page's field had focus is noted before,
// and focus given back after, so the game alone says when its field lets go.
addEventListener("pointerdown", (event) => {
  keyboard.held = event.pointerType !== "mouse" && keyboardFocused();
}, { capture: true });
addEventListener("pointerdown", () => {
  if (keyboard.held && !keyboardFocused()) keyboard.field.focus({ preventScroll: true });
  keyboard.held = false;
});
addEventListener("pointerup", (event) => {
  if (event.pointerType === "mouse" || event.target?.id !== "abyss") return;
  const at = keyboardFieldAt(event.clientX, event.clientY);
  if (at < 0) return;
  const field = dressKeyboard(keyboard.kinds[at]);
  // A keyboard the player closed leaves the field focused, which focusing again does not reopen.
  if (keyboardFocused() && keyboardCovered() === 0) field.blur();
  field.focus({ preventScroll: true });
});
globalThis.abyssKeyboardFields = (rects, kinds) => {
  keyboard.rects = rects;
  keyboard.kinds = kinds.split("\n");
};
globalThis.abyssKeyboardFocus = (kind, text, start, end) => {
  // Another kind of keys for a field already focused: its keyboard is shown again for them.
  if (keyboardFocused() && keyboard.kind !== kind) keyboard.field.blur();
  const field = dressKeyboard(kind);
  field.value = text;
  field.focus({ preventScroll: true });
  field.setSelectionRange(start, end);
};
globalThis.abyssKeyboardBlur = () => {
  if (keyboardFocused()) keyboard.field.blur();
};
globalThis.abyssKeyboardText = () => keyboard.field?.value ?? "";
globalThis.abyssKeyboardState = () => {
  const field = keyboard.field;
  return new Float64Array([field?.selectionStart ?? 0, field?.selectionEnd ?? 0, keyboard.done, keyboardCovered()]);
};
globalThis.abyssKeyboardWrite = (text, start, end) => {
  const field = keyboardField();
  if (field.value !== text) field.value = text;
  // Not on a field without focus, which iOS's Safari would focus for it.
  if (keyboardFocused()) field.setSelectionRange(start, end);
};

for (const type of ["pointerdown", "pointerup", "keydown", "touchend"]) {
  addEventListener(type, () => {
    if (waitingLink === null) return;
    const url = waitingLink;
    waitingLink = null;
    openTab(url);
  }, { capture: true });
}

export function attach(wasmMemory) {
  memory = wasmMemory;
}

// The game's scripts by name, the module the game is bound to the page by, and the page's calls to
// the game waiting for their answers, by number.
const scripts = new Map();
let gameReady;
const game = new Promise((resolve) => (gameReady = resolve));
const answers = new Map();
const json = (value) => JSON.stringify(value === undefined ? null : value);
const reason = (failed) => (failed instanceof Error ? failed.message : String(failed));

// The engine's own calls to the page, as a script no game's can be named (#engine): its add-ons'
// list read and an add-on fetched into the disk at a path under /data, which is kept, going on from
// what a fetch before left where the host answers a range, its SHA-256 worked out here; how far one
// has got, read each frame; one stopped; and the address the page was opened with ?content= to
// download from. A fetch nothing arrives for `stall` ms of is stopped.
const fetches = new Map();
scripts.set("#engine", {
  async fetchText(url) {
    const response = await fetch(url, { cache: "no-store" });
    if (!response.ok) throw new Error(`${response.status} ${response.statusText}`);
    return await response.text();
  },

  async fetchInto(id, url, path, from, stall) {
    const controller = new AbortController();
    const state = { received: from, controller, timer: 0 };
    const waited = () => {
      clearTimeout(state.timer);
      state.timer = setTimeout(() => controller.abort(new Error(`${url} stopped arriving for ${stall / 1000} s`)), stall);
    };
    fetches.set(id, state);
    path = normalize(path);
    try {
      waited();
      const response = await fetch(url, { cache: "no-store", headers: from > 0 ? { Range: `bytes=${from}-` } : {}, signal: controller.signal });
      if (!response.ok) throw new Error(`${url} could not be downloaded: ${response.status} ${response.statusText}`);
      makeDirs(parentOf(path));
      let node = nodes.get(path);
      if (!(from > 0 && response.status === 206 && node?.kind === "file")) {
        node = { kind: "file", data: new Uint8Array(0), size: 0 };
        nodes.set(path, node);
      }

      state.received = node.size;
      const reader = response.body.getReader();
      for (;;) {
        waited();
        const { done, value } = await reader.read();
        if (done) break;
        grow(node, node.size + value.length);
        node.data.set(value, node.size);
        node.size += value.length;
        state.received = node.size;
        // Kept as the page goes away, not at every piece: a whole file written each time would cost
        // the square of its length.
        dirty.add(path);
      }

      changed(path);
      const sha256 = crypto.subtle
        ? [...new Uint8Array(await crypto.subtle.digest("SHA-256", node.data.subarray(0, node.size)))].map((b) => b.toString(16).padStart(2, "0")).join("")
        : null;
      return { size: node.size, sha256 };
    } catch (failed) {
      if (nodes.has(path)) changed(path);
      throw controller.signal.aborted && controller.signal.reason instanceof Error ? controller.signal.reason : failed;
    } finally {
      clearTimeout(state.timer);
      fetches.delete(id);
    }
  },

  fetched(id) {
    return fetches.get(id)?.received ?? -1;
  },

  stopFetch(id) {
    fetches.get(id)?.controller.abort(new Error("cancelled"));
  },

  // The address the page was opened to download add-ons from in place of the game's settings' —
  // ?content=, which the editor's Build And Run gives — whole, or null.
  contentAddress() {
    const given = new URLSearchParams(location.search).get("content");
    return given ? new URL(given, location.href).href : null;
  },

  // Where the editor's Profiler is, for a build that has it: ?profiler=, which the editor's Build And
  // Run gives, or null.
  profilerAddress() {
    return new URLSearchParams(location.search).get("profiler") || null;
  },

  // What the page was opened with for the game's network as it starts, as a desktop's command line
  // says it - ?join= the server it joins, ?code= the game it joins through the relay, ?relay= a
  // relay other than the engine's own - or null.
  networkOption(name) {
    return new URLSearchParams(location.search).get(name) || null;
  },
});

// Loads the game's scripts before the game starts, what its [JSImport] methods call there from its
// first frame: its own beside the page, as its web folder has them, and its packages', <id>/<name>
// each, in packages/<id>.
export async function useScripts(names) {
  for (const name of names) scripts.set(name, await import(name.includes("/") ? `./packages/${name}.js` : `./${name}.js`));
}

// The module wasm-bindgen wrote for the game, once it is running: what the page's calls go through.
export function attachGame(module) {
  gameReady(module);
}

// A [JSImport] method's call: the function's value, or a promise answered as it settles. Written for
// the engine as a first letter, v a value, w a promise, e an error, then the value as JSON or why.
globalThis.abyssPageCall = (script, name, args, call) => {
  try {
    const found = scripts.get(script);
    if (!found) return `eweb/${script}.js is not among the game's scripts`;
    if (typeof found[name] !== "function") return `eweb/${script}.js exports no function ${name}`;
    const value = found[name](...JSON.parse(args));
    if (value && typeof value.then === "function") {
      game.then((bound) => value.then(
        (kept) => bound.abyssPageSettled(call, true, json(kept)),
        (broken) => bound.abyssPageSettled(call, false, reason(broken))));
      return "w";
    }
    return "v" + json(value);
  } catch (failed) {
    return "e" + reason(failed);
  }
};

// Calls the game's [JSExport] method, by its class and name: a promise of what it gives, which the game
// answers at the start of its next frame.
export async function callGame(type, name, args) {
  const bound = await game;
  return new Promise((resolve, reject) => {
    answers.set(bound.abyssCallGame(type, name, JSON.stringify(args)), { resolve, reject });
  });
}

/**
 * Plays the game on the page, into its canvas, #abyss: fetches the module for the graphics API the
 * browser draws through and the packs, reads back the player's data, loads the game's scripts, and
 * starts it. Every page a build writes calls it once.
 *
 * @param {object} [page] What the page shows of it.
 * @param {(done: number) => void} [page.progress] How much of the module and the packs has arrived, 0 to 1.
 * @param {(doing: string) => void} [page.status] What it is doing: "Loading", "Ready", then "Starting".
 * @param {() => Promise<void>} [page.ready] Waited for once all is loaded, before the game starts: a press of
 *   Play, which lets its sound start with its first frame, as a browser starts none before one.
 * @param {(why: string) => void} [page.failed] Why it could not play: a browser that cannot draw it, a file
 *   that could not be fetched, a game that stopped as it started.
 * @returns {Promise<boolean>} Whether the game started.
 */
export async function play({ progress = () => {}, status = () => {}, ready, failed = () => {} } = {}) {
  // How far along: what has come of the module and the packs, of the sizes the build wrote.
  const fetched = new Map();
  const counted = (name) => (received) => {
    fetched.set(name, received);
    let got = 0;
    let all = 0;
    for (const [file, has] of fetched) {
      got += has;
      all += Math.max(built.sizes[file] ?? 0, has);
    }
    progress(all > 0 ? got / all : 0);
  };

  try {
    status("Loading");
    resumeAudioOnInput();
    keepPointerLock();
    keepTouches();
    const api = await graphicsFor(built.graphics);
    if (!api) {
      throw new Error(`This browser cannot draw ${built.title}, which needs ${built.graphics.map((each) => named[each]).join(" or ")}.`);
    }
    const bound = await import(`./game-${api}.js`);
    const module = `game-${api}_bg.wasm`;
    for (const file of [module, ...built.packs]) {
      fetched.set(file, 0);
    }
    const wasm = fetch(module).then(async (response) => {
      if (!response.ok) throw new Error(`${module} could not be fetched: ${response.status} ${response.statusText}`);
      const reader = response.body.getReader();
      const chunks = [];
      let received = 0;
      for (;;) {
        const { done, value } = await reader.read();
        if (done) break;
        chunks.push(value);
        received += value.length;
        counted(module)(received);
      }
      return new Blob(chunks).arrayBuffer();
    });
    await Promise.all(built.packs.map((pack) => fetchFile(pack, `/${pack}`, counted(pack))));
    await loadKept();
    await useScripts(built.scripts);

    const exports = await bound.default({ module_or_path: await wasm });
    attach(exports.memory);
    allocate = exports.__wbindgen_malloc;
    attachGame(bound);
    if (ready) {
      status("Ready");
      await ready();
    }

    status("Starting");
    document.getElementById("abyss")?.focus();
    const code = bound.start();
    if (code !== 0) {
      throw new Error(`The game stopped as it started (${code}). The browser's console says why.`);
    }
    return true;
  } catch (stopped) {
    console.error(stopped);
    failed(String(stopped?.message ?? stopped));
    return false;
  }
}

globalThis.abyssGameSettled = (call, ok, text) => {
  const waiting = answers.get(call);
  if (!waiting) return;
  answers.delete(call);
  if (ok) waiting.resolve(JSON.parse(text));
  else waiting.reject(new Error(text));
};

const view = () => new DataView(memory.buffer);
const bytes = () => new Uint8Array(memory.buffer);
const decoder = new TextDecoder();
const encoder = new TextEncoder();
const readString = (ptr, len) => decoder.decode(bytes().slice(ptr, ptr + len));

function normalize(path) {
  const parts = [];
  for (const part of path.split("/")) {
    if (!part || part === ".") continue;
    if (part === "..") parts.pop();
    else parts.push(part);
  }
  return "/" + parts.join("/");
}
const parentOf = (path) => (path === "/" ? "/" : path.slice(0, path.lastIndexOf("/")) || "/");
const childrenOf = (dir) => {
  const prefix = dir === "/" ? "/" : dir + "/";
  const names = new Set();
  for (const path of nodes.keys()) {
    if (path !== dir && path.startsWith(prefix)) names.add(path.slice(prefix.length).split("/")[0]);
  }
  return [...names];
};

function resolve(dirfd, ptr, len) {
  const base = dirfd === ROOT ? "/" : open.get(dirfd)?.node?.kind === "dir" ? open.get(dirfd).path : null;
  if (base === null) return null;
  const path = readString(ptr, len);
  return normalize(path.startsWith("/") ? path : base + "/" + path);
}

function makeDirs(path) {
  const parts = path.split("/").filter(Boolean);
  let at = "";
  for (const part of parts) {
    at += "/" + part;
    if (!nodes.has(at)) {
      nodes.set(at, { kind: "dir" });
      changed(at);
    }
  }
}

/** Puts a fetched file on the disk, by its path from the root ("/game.abypack"). */
export function addFile(path, data) {
  path = normalize(path);
  makeDirs(parentOf(path));
  const array = data instanceof Uint8Array ? data : new Uint8Array(data);
  nodes.set(path, { kind: "file", data: array, size: array.length });
}

// What is kept: /data, in IndexedDB, a record a path.
//
// But the key a player's protected preferences are encrypted with (abyss_core::preferences::protected,
// .protected-key in their folder) is kept sealed: encrypted with AES-GCM by a key of the page's own,
// made non-extractable and kept in IndexedDB beside it, so the browser's storage copied out of it opens
// nowhere else, though a script on the page could still use the key. Sealed before the transaction that
// keeps it, as a transaction ends at the first await that is not its own. A page with no crypto.subtle,
// which only a secure context has, keeps it as it is.
const isKept = (path) => path === KEPT || path.startsWith(KEPT + "/");
const isSealed = (path) => isKept(path) && path.endsWith("/.protected-key");
const dirty = new Set();
let flushing = null;

function changed(path) {
  if (!isKept(path)) return;
  dirty.add(path);
  if (!flushing) flushing = setTimeout(() => { flushing = null; keepNow(); }, 250);
}

function database() {
  return new Promise((resolveDb, reject) => {
    const request = indexedDB.open("abyss-player-data", 2);
    request.onupgradeneeded = () => {
      const db = request.result;
      if (!db.objectStoreNames.contains("files")) db.createObjectStore("files");
      if (!db.objectStoreNames.contains("keys")) db.createObjectStore("keys");
    };
    request.onsuccess = () => resolveDb(request.result);
    request.onerror = () => reject(request.error);
  });
}

const answered = (request) => new Promise((done, fail) => { request.onsuccess = () => done(request.result); request.onerror = () => fail(request.error); });
const finished = (transaction) => new Promise((done, fail) => { transaction.oncomplete = done; transaction.onerror = () => fail(transaction.error); });

/**
 * The page's own key, which seals what is kept sealed: made the first time make says so, never to
 * be read by anyone, the page included; null without crypto.subtle, or none yet.
 */
async function pageKey(db, make) {
  if (!globalThis.crypto?.subtle) return null;
  const kept = await answered(db.transaction("keys", "readonly").objectStore("keys").get("sealing"));
  if (kept || !make) return kept ?? null;
  const key = await crypto.subtle.generateKey({ name: "AES-GCM", length: 256 }, false, ["encrypt", "decrypt"]);
  // Added, not put: a key another call made meanwhile is the one kept, and the one used.
  const store = db.transaction("keys", "readwrite").objectStore("keys");
  store.add(key, "sealing");
  try {
    await finished(store.transaction);
    return key;
  } catch {
    return await answered(db.transaction("keys", "readonly").objectStore("keys").get("sealing"));
  }
}

/** A file's record sealed with the page's key; null where there is none to seal with. */
async function seal(db, data) {
  const key = await pageKey(db, true);
  if (!key) return null;
  const iv = crypto.getRandomValues(new Uint8Array(12));
  return { kind: "sealed", iv, data: new Uint8Array(await crypto.subtle.encrypt({ name: "AES-GCM", iv }, key, data)) };
}

/** A sealed record's file; null where the page's key is gone or another's, or it was changed. */
async function unseal(db, record) {
  try {
    const key = await pageKey(db, false);
    return key ? new Uint8Array(await crypto.subtle.decrypt({ name: "AES-GCM", iv: record.iv }, key, record.data)) : null;
  } catch {
    return null;
  }
}

/** Writes what changed under /data to IndexedDB. */
export async function keepNow() {
  if (dirty.size === 0) return;
  const paths = [...dirty];
  dirty.clear();
  try {
    const db = await database();
    const sealed = new Map();
    for (const path of paths) {
      const node = nodes.get(path);
      if (node?.kind !== "file" || !isSealed(path)) continue;
      try {
        const record = await seal(db, node.data.slice(0, node.size));
        if (record) sealed.set(path, record);
      } catch (error) {
        console.warn(`${path} could not be sealed, so it is kept as it is:`, error);
      }
    }
    const store = db.transaction("files", "readwrite").objectStore("files");
    for (const path of paths) {
      const node = nodes.get(path);
      if (!node) store.delete(path);
      else if (node.kind === "dir") store.put({ kind: "dir" }, path);
      else store.put(sealed.get(path) ?? { kind: "file", data: node.data.slice(0, node.size) }, path);
    }
    await finished(store.transaction);
    db.close();
  } catch (error) {
    console.error("The player's data could not be kept:", error);
    paths.forEach((path) => dirty.add(path));
  }
}

/** Reads /data back from IndexedDB onto the disk: before the game starts. */
export async function loadKept() {
  nodes.set(KEPT, { kind: "dir" });
  try {
    navigator.storage?.persist?.();
    const db = await database();
    const store = db.transaction("files", "readonly").objectStore("files");
    const [keys, values] = await Promise.all([answered(store.getAllKeys()), answered(store.getAll())]);
    const put = (path, data) => {
      makeDirs(parentOf(path));
      nodes.set(path, { kind: "file", data, size: data.length });
    };
    for (let i = 0; i < keys.length; i++) {
      const [path, value] = [keys[i], values[i]];
      if (value.kind === "dir") {
        makeDirs(parentOf(path));
        nodes.set(path, { kind: "dir" });
      } else if (value.kind === "sealed") {
        // One that cannot be opened is left off the disk: the engine makes a new key, and the
        // protected preferences it kept start afresh.
        const data = await unseal(db, value);
        if (data) put(path, data);
        else console.warn(`${path} could not be opened with this browser's key, so it is left out`);
      } else {
        put(path, value.data);
      }
    }
    db.close();
    return keys.length;
  } catch (error) {
    console.error("The player's data could not be read back:", error);
    return 0;
  }
}

addEventListener("pagehide", () => keepNow());

// Arguments and the environment: none.
export function args_sizes_get(count, size) { view().setUint32(count, 0, true); view().setUint32(size, 0, true); return SUCCESS; }
export function args_get() { return SUCCESS; }
export function environ_sizes_get(count, size) { view().setUint32(count, 0, true); view().setUint32(size, 0, true); return SUCCESS; }
export function environ_get() { return SUCCESS; }

// Clocks: 0 the wall's, the others the page's own since it opened.
export function clock_res_get(_id, resolution) { view().setBigUint64(resolution, 1000n, true); return SUCCESS; }
export function clock_time_get(id, _precision, time) {
  const nanos = id === 0 ? BigInt(Date.now()) * 1000000n : BigInt(Math.round(performance.now() * 1e6));
  view().setBigUint64(time, nanos, true);
  return SUCCESS;
}

export function random_get(buffer, length) {
  for (let done = 0; done < length; done += 65536) {
    crypto.getRandomValues(new Uint8Array(memory.buffer, buffer + done, Math.min(65536, length - done)));
  }
  return SUCCESS;
}

export function proc_exit(code) { throw new Error(`The game exited with code ${code}`); }
export function sched_yield() { return SUCCESS; }

// Waiting: nothing can be waited for on the page's one thread, so every subscription is answered at
// once, as if what it waited for had come.
export function poll_oneoff(subscriptions, events, count, eventCount) {
  const v = view();
  for (let i = 0; i < count; i++) {
    const s = subscriptions + i * 48, e = events + i * 32;
    v.setBigUint64(e, v.getBigUint64(s, true), true);
    v.setUint16(e + 8, 0, true);
    v.setUint8(e + 10, v.getUint8(s + 8));
    v.setBigUint64(e + 16, 0n, true);
    v.setUint16(e + 24, 0, true);
  }
  v.setUint32(eventCount, count, true);
  return SUCCESS;
}

function fillStat(ptr, kind, size) {
  const v = view();
  for (let i = 0; i < 64; i += 8) v.setBigUint64(ptr + i, 0n, true);
  v.setUint8(ptr + 16, kind);
  v.setBigUint64(ptr + 24, 1n, true);
  v.setBigUint64(ptr + 32, BigInt(size), true);
}

export function fd_prestat_get(fd, prestat) {
  if (fd !== ROOT) return BADF;
  view().setUint32(prestat, 0, true);
  view().setUint32(prestat + 4, 1, true);
  return SUCCESS;
}
export function fd_prestat_dir_name(fd, ptr, len) {
  if (fd !== ROOT || len < 1) return BADF;
  bytes()[ptr] = 47; // "/"
  return SUCCESS;
}

export function fd_fdstat_get(fd, stat) {
  let kind;
  if (fd <= 2) kind = CHAR;
  else if (fd === ROOT) kind = DIR;
  else if (open.has(fd)) kind = open.get(fd).node.kind === "dir" ? DIR : FILE;
  else return BADF;
  const v = view();
  v.setUint8(stat, kind);
  v.setUint16(stat + 2, fd > ROOT && open.get(fd).append ? 1 : 0, true);
  v.setBigUint64(stat + 8, 0xffffffffffffffffn, true);
  v.setBigUint64(stat + 16, 0xffffffffffffffffn, true);
  return SUCCESS;
}
export function fd_fdstat_set_flags() { return SUCCESS; }
export function fd_fdstat_set_rights() { return SUCCESS; }

export function fd_filestat_get(fd, stat) {
  if (fd === ROOT) { fillStat(stat, DIR, 0); return SUCCESS; }
  if (fd <= 2) { fillStat(stat, CHAR, 0); return SUCCESS; }
  const handle = open.get(fd);
  if (!handle) return BADF;
  fillStat(stat, handle.node.kind === "dir" ? DIR : FILE, handle.node.size ?? 0);
  return SUCCESS;
}
export function fd_filestat_set_times() { return SUCCESS; }
export function path_filestat_set_times() { return SUCCESS; }

function grow(node, size) {
  if (size > node.data.length) {
    const data = new Uint8Array(Math.max(size, node.data.length * 2, 1024));
    data.set(node.data.subarray(0, node.size));
    node.data = data;
  }
}

export function fd_filestat_set_size(fd, size) {
  const handle = open.get(fd);
  if (!handle || handle.node.kind !== "file") return BADF;
  const length = Number(size);
  grow(handle.node, length);
  if (length > handle.node.size) handle.node.data.fill(0, handle.node.size, length);
  handle.node.size = length;
  changed(handle.path);
  return SUCCESS;
}
export function fd_allocate(fd, offset, length) {
  const handle = open.get(fd);
  if (!handle || handle.node.kind !== "file") return BADF;
  const end = Number(offset) + Number(length);
  if (end > handle.node.size) return fd_filestat_set_size(fd, BigInt(end));
  return SUCCESS;
}

export function path_open(dirfd, _lookup, pathPtr, pathLen, oflags, _base, _inheriting, fdflags, opened) {
  const path = resolve(dirfd, pathPtr, pathLen);
  if (path === null) return BADF;
  const CREAT = 1, DIRECTORY = 2, EXCL = 4, TRUNC = 8;
  let node = nodes.get(path);
  if (node) {
    if ((oflags & CREAT) && (oflags & EXCL)) return EXIST;
    if (node.kind === "dir" && (oflags & TRUNC)) return ISDIR;
    if (node.kind === "file" && (oflags & DIRECTORY)) return NOTDIR;
    if (node.kind === "file" && (oflags & TRUNC)) { node.size = 0; changed(path); }
  } else {
    if (!(oflags & CREAT)) return NOENT;
    if (nodes.get(parentOf(path))?.kind !== "dir") return NOENT;
    node = { kind: "file", data: new Uint8Array(0), size: 0 };
    nodes.set(path, node);
    changed(path);
  }
  const handle = nextHandle++;
  open.set(handle, { path, node, at: 0, append: (fdflags & 1) !== 0 });
  view().setUint32(opened, handle, true);
  return SUCCESS;
}

export function fd_close(fd) { return open.delete(fd) ? SUCCESS : BADF; }
export function fd_sync() { return SUCCESS; }
export function fd_datasync() { return SUCCESS; }
export function fd_advise() { return SUCCESS; }

function readInto(node, iovs, count, at) {
  const v = view();
  let done = 0;
  for (let i = 0; i < count; i++) {
    const ptr = v.getUint32(iovs + i * 8, true);
    const len = v.getUint32(iovs + i * 8 + 4, true);
    const n = Math.max(0, Math.min(len, node.size - (at + done)));
    if (n > 0) bytes().set(node.data.subarray(at + done, at + done + n), ptr);
    done += n;
    if (n < len) break;
  }
  return done;
}

function writeFrom(node, iovs, count, at) {
  const v = view();
  let done = 0;
  for (let i = 0; i < count; i++) {
    const ptr = v.getUint32(iovs + i * 8, true);
    const len = v.getUint32(iovs + i * 8 + 4, true);
    grow(node, at + done + len);
    node.data.set(bytes().subarray(ptr, ptr + len), at + done);
    done += len;
  }
  node.size = Math.max(node.size, at + done);
  return done;
}

export function fd_read(fd, iovs, count, read) {
  if (fd === 0) { view().setUint32(read, 0, true); return SUCCESS; }
  const handle = open.get(fd);
  if (!handle) return BADF;
  if (handle.node.kind !== "file") return ISDIR;
  const n = readInto(handle.node, iovs, count, handle.at);
  handle.at += n;
  view().setUint32(read, n, true);
  return SUCCESS;
}
export function fd_pread(fd, iovs, count, offset, read) {
  const handle = open.get(fd);
  if (!handle) return BADF;
  if (handle.node.kind !== "file") return ISDIR;
  view().setUint32(read, readInto(handle.node, iovs, count, Number(offset)), true);
  return SUCCESS;
}

export function fd_write(fd, iovs, count, written) {
  const v = view();
  if (fd === 1 || fd === 2) {
    let total = 0, text = "";
    for (let i = 0; i < count; i++) {
      const ptr = v.getUint32(iovs + i * 8, true);
      const len = v.getUint32(iovs + i * 8 + 4, true);
      text += readString(ptr, len);
      total += len;
    }
    pending[fd] += text;
    let newline;
    while ((newline = pending[fd].indexOf("\n")) >= 0) {
      (fd === 1 ? console.log : console.error)(pending[fd].slice(0, newline));
      pending[fd] = pending[fd].slice(newline + 1);
    }
    v.setUint32(written, total, true);
    return SUCCESS;
  }
  const handle = open.get(fd);
  if (!handle) return BADF;
  if (handle.node.kind !== "file") return ISDIR;
  if (handle.append) handle.at = handle.node.size;
  const n = writeFrom(handle.node, iovs, count, handle.at);
  handle.at += n;
  changed(handle.path);
  v.setUint32(written, n, true);
  return SUCCESS;
}
export function fd_pwrite(fd, iovs, count, offset, written) {
  const handle = open.get(fd);
  if (!handle) return BADF;
  if (handle.node.kind !== "file") return ISDIR;
  const n = writeFrom(handle.node, iovs, count, Number(offset));
  changed(handle.path);
  view().setUint32(written, n, true);
  return SUCCESS;
}

export function fd_seek(fd, offset, whence, position) {
  const handle = open.get(fd);
  if (!handle || handle.node.kind !== "file") return fd <= 2 ? SPIPE : BADF;
  const base = whence === 0 ? 0 : whence === 1 ? handle.at : handle.node.size;
  const at = base + Number(offset);
  if (at < 0) return INVAL;
  handle.at = at;
  view().setBigUint64(position, BigInt(at), true);
  return SUCCESS;
}
export function fd_tell(fd, position) {
  const handle = open.get(fd);
  if (!handle) return BADF;
  view().setBigUint64(position, BigInt(handle.at), true);
  return SUCCESS;
}

export function fd_readdir(fd, buf, len, cookie, used) {
  const dir = fd === ROOT ? "/" : open.get(fd)?.node?.kind === "dir" ? open.get(fd).path : null;
  if (dir === null) return NOTDIR;
  const names = [".", "..", ...childrenOf(dir).sort()];
  const v = view();
  let at = 0;
  for (let i = Number(cookie); i < names.length && at < len; i++) {
    const name = encoder.encode(names[i]);
    const child = names[i] === "." || names[i] === ".." ? null : nodes.get((dir === "/" ? "" : dir) + "/" + names[i]);
    const entry = new Uint8Array(24 + name.length);
    const ev = new DataView(entry.buffer);
    ev.setBigUint64(0, BigInt(i + 1), true);
    ev.setBigUint64(8, BigInt(i + 1), true);
    ev.setUint32(16, name.length, true);
    ev.setUint8(20, child?.kind === "file" ? FILE : DIR);
    entry.set(name, 24);
    const n = Math.min(entry.length, len - at);
    bytes().set(entry.subarray(0, n), buf + at);
    at += n;
  }
  v.setUint32(used, at, true);
  return SUCCESS;
}

export function path_filestat_get(dirfd, _flags, pathPtr, pathLen, stat) {
  const path = resolve(dirfd, pathPtr, pathLen);
  if (path === null) return BADF;
  const node = nodes.get(path);
  if (!node) return NOENT;
  fillStat(stat, node.kind === "dir" ? DIR : FILE, node.size ?? 0);
  return SUCCESS;
}

export function path_create_directory(dirfd, pathPtr, pathLen) {
  const path = resolve(dirfd, pathPtr, pathLen);
  if (path === null) return BADF;
  if (nodes.has(path)) return EXIST;
  if (nodes.get(parentOf(path))?.kind !== "dir") return NOENT;
  nodes.set(path, { kind: "dir" });
  changed(path);
  return SUCCESS;
}

export function path_remove_directory(dirfd, pathPtr, pathLen) {
  const path = resolve(dirfd, pathPtr, pathLen);
  if (path === null) return BADF;
  const node = nodes.get(path);
  if (!node) return NOENT;
  if (node.kind !== "dir") return NOTDIR;
  if (childrenOf(path).length > 0) return NOTEMPTY;
  nodes.delete(path);
  changed(path);
  return SUCCESS;
}

export function path_unlink_file(dirfd, pathPtr, pathLen) {
  const path = resolve(dirfd, pathPtr, pathLen);
  if (path === null) return BADF;
  const node = nodes.get(path);
  if (!node) return NOENT;
  if (node.kind === "dir") return ISDIR;
  nodes.delete(path);
  changed(path);
  return SUCCESS;
}

export function path_rename(fromfd, fromPtr, fromLen, tofd, toPtr, toLen) {
  const from = resolve(fromfd, fromPtr, fromLen), to = resolve(tofd, toPtr, toLen);
  if (from === null || to === null) return BADF;
  const node = nodes.get(from);
  if (!node) return NOENT;
  if (nodes.get(parentOf(to))?.kind !== "dir") return NOENT;
  const target = nodes.get(to);
  if (target?.kind === "dir" && (node.kind !== "dir" || childrenOf(to).length > 0)) return target.kind === "dir" && node.kind !== "dir" ? ISDIR : NOTEMPTY;
  if (target?.kind === "file" && node.kind === "dir") return NOTDIR;
  const moved = [[from, to]];
  if (node.kind === "dir") {
    for (const path of nodes.keys()) if (path.startsWith(from + "/")) moved.push([path, to + path.slice(from.length)]);
  }
  for (const [a, b] of moved) {
    const n = nodes.get(a);
    nodes.delete(a);
    nodes.set(b, n);
    changed(a);
    changed(b);
    for (const handle of open.values()) if (handle.path === a) handle.path = b;
  }
  return SUCCESS;
}

export function path_readlink() { return INVAL; }
export function path_symlink() { return NOSYS; }
export function path_link() { return NOSYS; }

// WASI's second version, as .NET's HttpClient sends through it in a WASI build (wasi:http, and the
// streams, errors, polls and clock it uses, all @0.2.0), answered by the browser's fetch: a request
// kept here as .NET builds it and fetched once its body is finished, or as it is handed over where it
// has none, and its response's body read as it comes. Nothing here waits: a poll says at once which
// of what it is asked about has come, and the engine asks once a frame (Abyss.Core's Browser.Step).
// The build points the module's imports of each interface at the object below named for it.
//
// What a call gives back goes into one block of the module's memory, grown as needed: .NET copies it
// before its next call and frees none of it (its bindings, WasiHttpWorld and WasiPollWorld).

let allocate;
let scratch = 0;
let scratchSize = 0;
function scratchFor(size) {
  if (size > scratchSize) {
    scratchSize = Math.max(size, scratchSize * 2, 4096);
    scratch = allocate(scratchSize, 8) >>> 0;
  }
  return scratch;
}

const resources = new Map();
let nextResource = 1;
const keep = (thing) => {
  const handle = nextResource++;
  resources.set(handle, thing);
  return handle;
};
const held = (handle) => resources.get(handle);
const drop = (handle) => void resources.delete(handle);

/** A result of a resource, .NET's `result<handle>`: ok at 0, the handle at 4. */
function handedOver(out, thing) {
  const v = view();
  v.setUint8(out, 0);
  v.setUint32(out + 4, keep(thing), true);
}

/** A response's body, read into chunks as it comes, which the game's reads take from. */
function bodyOf(response) {
  const body = { chunks: [], done: false, failed: null, reader: response.body?.getReader() ?? null };
  body.cancel = () => {
    if (!body.done) body.reader.cancel().catch(() => {});
  };
  if (!body.reader) {
    body.done = true;
    return body;
  }
  (async () => {
    try {
      for (;;) {
        const { done, value } = await body.reader.read();
        if (done) break;
        body.chunks.push(value);
      }
    } catch (error) {
      body.failed = error;
    }
    body.done = true;
  })();
  return body;
}

/** Fetches what a request says, once, settling its future with the response or why there is none. */
function send(request, future) {
  if (request.started) return;
  request.started = true;
  const url = `${request.scheme}://${request.authority}${request.path}`;
  if (request.abandoned) {
    future.failed = new Error("its body was never finished");
    future.settled = true;
    return;
  }
  const headers = new Headers();
  for (const [name, value] of request.headers) {
    try {
      headers.append(name, decoder.decode(value));
    } catch {
      // A name or value that isn't valid HTTP. The ones the browser keeps to itself, such as
      // Cookie and Host, don't throw here: fetch leaves them out.
    }
  }
  const body = request.body && request.method !== "GET" && request.method !== "HEAD" ? new Blob(request.body.chunks) : undefined;
  fetch(url, { method: request.method, headers, body, signal: future.controller.signal })
    .then((response) => {
      future.response = {
        status: response.status,
        headers: [...response.headers].map(([name, value]) => [name, encoder.encode(value)]),
        body: bodyOf(response),
      };
      future.settled = true;
    })
    .catch((error) => {
      if (error?.name !== "AbortError") {
        // fetch says only "Failed to fetch", whether the site refused the page or never answered.
        const site = new URL(url).origin;
        const cors = site !== location.origin ? ` ${site} must allow ${location.origin} (CORS).` : "";
        console.warn(`The game's request for ${url} failed: ${reason(error)}.${cors}`);
      }
      future.failed = error;
      future.settled = true;
    });
}

const methods = ["GET", "HEAD", "POST", "PUT", "DELETE", "CONNECT", "OPTIONS", "TRACE", "PATCH"];

export const wasiClocksMonotonicClock = {
  now: () => BigInt(Math.round(performance.now() * 1e6)),
  resolution: () => 1000n,
  "subscribe-duration"(nanos) {
    const due = performance.now() + Number(nanos) / 1e6;
    return keep({ ready: () => performance.now() >= due });
  },
  "subscribe-instant"(instant) {
    const due = Number(instant) / 1e6;
    return keep({ ready: () => performance.now() >= due });
  },
};

export const wasiIoPoll = {
  "[resource-drop]pollable": drop,
  "[method]pollable.ready": (handle) => (held(handle)?.ready() ? 1 : 0),
  // A page cannot wait: back at once, for what called it to look again.
  "[method]pollable.block": () => {},
  poll(list, count, out) {
    const ready = [];
    for (let i = 0; i < count; i++) {
      if (held(view().getUint32(list + i * 4, true))?.ready()) ready.push(i);
    }
    const at = scratchFor(Math.max(ready.length, 1) * 4);
    const v = view();
    ready.forEach((index, i) => v.setUint32(at + i * 4, index, true));
    v.setUint32(out, at, true);
    v.setUint32(out + 4, ready.length, true);
  },
};

export const wasiIoError = {
  "[resource-drop]error": drop,
  "[method]error.to-debug-string"(handle, out) {
    const text = encoder.encode(held(handle)?.message ?? "");
    const at = scratchFor(Math.max(text.length, 1));
    bytes().set(text, at);
    view().setUint32(out, at, true);
    view().setUint32(out + 4, text.length, true);
  },
};

export const wasiIoStreams = {
  // What has come of a response's body, up to `wanted` bytes; nothing yet, a poll says when more
  // has; and once it has all come, closed, or why it stopped.
  "[method]input-stream.read"(handle, wanted, out) {
    const body = held(handle);
    if (body.chunks.length === 0) {
      const v = view();
      if (!body.done) {
        v.setUint8(out, 0);
        v.setUint32(out + 4, 0, true);
        v.setUint32(out + 8, 0, true);
      } else if (body.failed) {
        v.setUint8(out, 1);
        v.setUint8(out + 4, 0);
        v.setUint32(out + 8, keep({ message: reason(body.failed) }), true);
      } else {
        v.setUint8(out, 1);
        v.setUint8(out + 4, 1);
      }
      return;
    }
    let left = Number(wanted);
    const taken = [];
    while (left > 0 && body.chunks.length > 0) {
      const chunk = body.chunks[0];
      if (chunk.length <= left) {
        taken.push(body.chunks.shift());
        left -= chunk.length;
      } else {
        taken.push(chunk.subarray(0, left));
        body.chunks[0] = chunk.subarray(left);
        left = 0;
      }
    }
    const length = taken.reduce((sum, part) => sum + part.length, 0);
    const at = scratchFor(length);
    const b = bytes();
    let to = at;
    for (const part of taken) {
      b.set(part, to);
      to += part.length;
    }
    const v = view();
    v.setUint8(out, 0);
    v.setUint32(out + 4, at, true);
    v.setUint32(out + 8, length, true);
  },
  "[method]input-stream.subscribe"(handle) {
    const body = held(handle);
    return keep({ ready: () => body.chunks.length > 0 || body.done });
  },
  "[resource-drop]input-stream"(handle) {
    held(handle)?.cancel();
    drop(handle);
  },
  // A request's body, kept whole until it is finished: a write is never held back.
  "[method]output-stream.check-write"(_handle, out) {
    const v = view();
    v.setUint8(out, 0);
    v.setBigUint64(out + 8, 1n << 20n, true);
  },
  "[method]output-stream.write"(handle, ptr, length, out) {
    held(handle).body.chunks.push(bytes().slice(ptr, ptr + length));
    view().setUint8(out, 0);
  },
  "[method]output-stream.flush"(_handle, out) {
    view().setUint8(out, 0);
  },
  "[method]output-stream.subscribe": () => keep({ ready: () => true }),
  "[resource-drop]output-stream": drop,
};

export const wasiHttpTypes = {
  "[static]fields.from-list"(list, count, out) {
    const entries = [];
    for (let i = 0; i < count; i++) {
      const v = view();
      const at = list + i * 16;
      const value = v.getUint32(at + 8, true);
      entries.push([readString(v.getUint32(at, true), v.getUint32(at + 4, true)), bytes().slice(value, value + v.getUint32(at + 12, true))]);
    }
    handedOver(out, { entries });
  },
  "[method]fields.entries"(handle, out) {
    const entries = held(handle).entries;
    const names = entries.map(([name]) => encoder.encode(name));
    const size = entries.reduce((sum, [, value], i) => sum + 16 + names[i].length + value.length, 0);
    const at = scratchFor(Math.max(size, 16));
    const b = bytes();
    const v = view();
    let data = at + entries.length * 16;
    entries.forEach(([, value], i) => {
      const entry = at + i * 16;
      b.set(names[i], data);
      v.setUint32(entry, data, true);
      v.setUint32(entry + 4, names[i].length, true);
      data += names[i].length;
      b.set(value, data);
      v.setUint32(entry + 8, data, true);
      v.setUint32(entry + 12, value.length, true);
      data += value.length;
    });
    v.setUint32(out, at, true);
    v.setUint32(out + 4, entries.length, true);
  },
  "[resource-drop]fields": drop,

  "[constructor]outgoing-request"(fields) {
    const request = { headers: held(fields)?.entries ?? [], method: "GET", scheme: "https", authority: "", path: "/", body: null };
    drop(fields);
    return keep(request);
  },
  "[method]outgoing-request.set-method"(handle, tag, ptr, length) {
    held(handle).method = tag === 9 ? readString(ptr, length) : methods[tag];
    return 0;
  },
  "[method]outgoing-request.set-scheme"(handle, has, tag, ptr, length) {
    held(handle).scheme = !has || tag === 1 ? "https" : tag === 0 ? "http" : readString(ptr, length);
    return 0;
  },
  "[method]outgoing-request.set-authority"(handle, has, ptr, length) {
    held(handle).authority = has ? readString(ptr, length) : "";
    return 0;
  },
  "[method]outgoing-request.set-path-with-query"(handle, has, ptr, length) {
    held(handle).path = has ? readString(ptr, length) : "/";
    return 0;
  },
  "[method]outgoing-request.body"(handle, out) {
    const request = held(handle);
    request.body = { chunks: [], finished: false, request };
    handedOver(out, request.body);
  },
  "[resource-drop]outgoing-request": drop,
  "[resource-drop]request-options": drop,

  "[method]outgoing-body.write"(handle, out) {
    handedOver(out, { body: held(handle) });
  },
  "[static]outgoing-body.finish"(handle, _hasTrailers, _trailers, out) {
    const body = held(handle);
    drop(handle);
    body.finished = true;
    if (body.request.future) send(body.request, body.request.future);
    view().setUint8(out, 0);
  },
  "[resource-drop]outgoing-body"(handle) {
    const body = held(handle);
    drop(handle);
    if (body && !body.finished) {
      body.request.abandoned = true;
      if (body.request.future) send(body.request, body.request.future);
    }
  },

  "[method]future-incoming-response.subscribe"(handle) {
    const future = held(handle);
    return keep({ ready: () => future.settled });
  },
  // Not yet; or the response, once; or why there is none, which .NET says as an error code of
  // WASI's (DESTINATION_UNAVAILABLE), the browser's own reason in its console.
  "[method]future-incoming-response.get"(handle, out) {
    const future = held(handle);
    const v = view();
    if (!future.settled) {
      v.setUint8(out, 0);
      return;
    }
    v.setUint8(out, 1);
    if (future.taken) {
      v.setUint8(out + 8, 1);
      return;
    }
    future.taken = true;
    v.setUint8(out + 8, 0);
    if (future.failed) {
      v.setUint8(out + 16, 1);
      v.setUint8(out + 24, 3);
      return;
    }
    v.setUint8(out + 16, 0);
    v.setUint32(out + 24, keep(future.response), true);
  },
  "[resource-drop]future-incoming-response"(handle) {
    const future = held(handle);
    drop(handle);
    if (future && !future.settled) future.controller.abort();
  },

  "[method]incoming-response.status": (handle) => held(handle).status,
  "[method]incoming-response.headers": (handle) => keep({ entries: held(handle).headers }),
  "[method]incoming-response.consume"(handle, out) {
    handedOver(out, held(handle).body);
  },
  "[resource-drop]incoming-response": drop,
  "[method]incoming-body.stream"(handle, out) {
    handedOver(out, held(handle));
  },
  "[static]incoming-body.finish"(handle) {
    drop(handle);
    return keep({});
  },
  "[resource-drop]incoming-body": drop,
  "[resource-drop]future-trailers": drop,
};

export const wasiHttpOutgoingHandler = {
  // The request handed over: fetched now, or once its body is finished.
  handle(handle, _hasOptions, _options, out) {
    const request = held(handle);
    drop(handle);
    const future = { settled: false, taken: false, failed: null, response: null, controller: new AbortController() };
    request.future = future;
    if (!request.body || request.body.finished || request.abandoned) send(request, future);
    const v = view();
    v.setUint8(out, 0);
    v.setUint32(out + 8, keep(future), true);
  },
};

// The browser's WebSockets, as a web build's System.Net.WebSockets.Client asks for them: the engine's
// own, compiled in place of the runtime's (dotnet/src/Abyss.Web.WebSockets.Client), a ClientWebSocket's
// calls here by handle. A message comes whole and is kept until the game has read all of it; a wait
// is a pollable among the HTTP ones above, asked about once a frame.

const SOCKET_CONNECTING = 0;
const SOCKET_OPEN = 1;
const SOCKET_CLOSED = 2;
const SOCKET_DROPPED = 3;

const socketState = (socket) =>
  socket === undefined || socket.dropped ? SOCKET_DROPPED : socket.closed ? SOCKET_CLOSED : socket.opened ? SOCKET_OPEN : SOCKET_CONNECTING;

/** Writes as much of a string's UTF-8 as fits at `into`, giving its whole length. */
function writeString(value, into, length) {
  const said = encoder.encode(value);
  bytes().set(said.subarray(0, length), into);
  return said.length;
}

export const abyssWebWebSocket = {
  open(url, urlLength, protocols, protocolsLength, leftOut, leftOutLength) {
    const address = readString(url, urlLength);
    const asked = protocolsLength > 0 ? readString(protocols, protocolsLength).split(",") : [];
    const socket = { browser: null, messages: [], opened: false, closed: null, dropped: false };
    if (leftOutLength > 0) {
      console.warn(`The game's WebSocket to ${address} opens without ${readString(leftOut, leftOutLength)}: a browser's WebSocket cannot be given them.`);
    }
    try {
      socket.browser = new WebSocket(address, asked);
    } catch (error) {
      // A page served over https may open only wss://.
      console.warn(`The game's WebSocket to ${address} could not be opened: ${reason(error)}`);
      socket.dropped = true;
      return keep(socket);
    }
    const browser = socket.browser;
    browser.binaryType = "arraybuffer";
    browser.onopen = () => {
      socket.opened = true;
    };
    browser.onmessage = (event) => {
      const text = typeof event.data === "string";
      socket.messages.push({ text, data: text ? encoder.encode(event.data) : new Uint8Array(event.data), at: 0 });
    };
    // A close without the other end's close frame, the connection lost or never made, is 1006.
    browser.onclose = (event) => {
      if (event.wasClean && event.code !== 1006) socket.closed = { code: event.code, reason: event.reason };
      else socket.dropped = true;
    };
    return keep(socket);
  },
  state: (handle) => socketState(held(handle)),
  opened(handle) {
    const socket = held(handle);
    return keep({ ready: () => socketState(socket) !== SOCKET_CONNECTING });
  },
  protocol: (handle, into, length) => writeString(held(handle)?.browser?.protocol ?? "", into, length),
  send(handle, message, length, binary) {
    const socket = held(handle);
    if (socketState(socket) !== SOCKET_OPEN || socket.browser.readyState !== WebSocket.OPEN) return 1;
    const data = bytes().slice(message, message + length);
    socket.browser.send(binary ? data : decoder.decode(data));
    return 0;
  },
  // What came: 1 text, 2 binary, its length and whether it ends there at `said` (u32 each); 3 the
  // other end's close, its code there; 4 gone without one; 0 nothing yet.
  receive(handle, into, length, said) {
    const socket = held(handle);
    const v = view();
    const message = socket?.messages[0];
    if (message) {
      const count = Math.min(length, message.data.length - message.at);
      bytes().set(message.data.subarray(message.at, message.at + count), into);
      message.at += count;
      const end = message.at === message.data.length;
      if (end) socket.messages.shift();
      v.setUint32(said, count, true);
      v.setUint32(said + 4, end ? 1 : 0, true);
      return message.text ? 1 : 2;
    }
    const state = socketState(socket);
    if (state === SOCKET_CLOSED) {
      v.setUint32(said, socket.closed.code, true);
      v.setUint32(said + 4, 1, true);
      return 3;
    }
    return state === SOCKET_DROPPED ? 4 : 0;
  },
  arrived(handle) {
    const socket = held(handle);
    return keep({ ready: () => socket === undefined || socket.messages.length > 0 || socketState(socket) >= SOCKET_CLOSED });
  },
  close(handle, code, reasonAt, reasonLength) {
    const browser = held(handle)?.browser;
    if (!browser || browser.readyState >= WebSocket.CLOSING) return;
    // A page may close with 1000 or 3000-4999 alone; any other code is sent as 1000.
    if (code === 0) browser.close();
    else browser.close(code === 1000 || (code >= 3000 && code <= 4999) ? code : 1000, readString(reasonAt, reasonLength));
  },
  closed(handle) {
    const socket = held(handle);
    return keep({ ready: () => socketState(socket) >= SOCKET_CLOSED });
  },
  "close-code": (handle) => held(handle)?.closed?.code ?? 1006,
  "close-reason": (handle, into, length) => writeString(held(handle)?.closed?.reason ?? "", into, length),
  drop(handle) {
    const socket = held(handle);
    if (!socket) return;
    if (socket.browser && socket.browser.readyState < WebSocket.CLOSING) socket.browser.close();
    socket.dropped = true;
    socket.messages.length = 0;
    drop(handle);
  },
};

/**
 * Gives the game every finger on its canvas, #abyss: a browser otherwise pans and zooms the page with
 * them, a second finger zooming it, and takes a finger it pans with from the game as it begins (a
 * pointercancel), so the game reads it lifted.
 */
export function keepTouches() {
  const canvas = document.getElementById("abyss");
  if (canvas) canvas.style.touchAction = "none";
}

/**
 * Keeps the mouse locked to the game while the game wants it, as a browser does not: it lets go on
 * Escape, and the game is never sent that Escape; and it locks the mouse only in answer to a click.
 * So a lock the browser let go of is told to the game as Escape is, which then does what Escape does
 * there, a pause menu say; and while the game wants the lock and has not got it, a click into the
 * game asks for it again.
 */
export function keepPointerLock() {
  let wanted = null;
  const request = Element.prototype.requestPointerLock;
  const exit = Document.prototype.exitPointerLock;

  Element.prototype.requestPointerLock = function (...options) {
    wanted = this;
    const asked = request.apply(this, options);
    // Refused without a click to answer, or too soon after Escape: the next click asks again.
    asked?.catch?.(() => {});
    return asked;
  };
  Document.prototype.exitPointerLock = function () {
    wanted = null;
    return exit.call(this);
  };

  document.addEventListener("pointerlockchange", () => {
    if (document.pointerLockElement || !wanted) return;
    const target = wanted;
    const press = (type) => target.dispatchEvent(new KeyboardEvent(type, { key: "Escape", code: "Escape", keyCode: 27, bubbles: true, cancelable: true }));
    press("keydown");
    // Let go a frame later, so the game sees it held for one.
    requestAnimationFrame(() => requestAnimationFrame(() => press("keyup")));
  });

  addEventListener("pointerdown", (event) => {
    if (wanted && !document.pointerLockElement && event.target === wanted) {
      request.call(wanted)?.catch?.(() => {});
    }
  }, { capture: true });
}

/** Has every AudioContext the game makes start with the player's first press, click or touch. */
export function resumeAudioOnInput() {
  const Made = globalThis.AudioContext ?? globalThis.webkitAudioContext;
  if (!Made) return;
  const contexts = [];
  globalThis.AudioContext = class extends Made {
    constructor(...options) {
      super(...options);
      contexts.push(this);
    }
  };
  const resume = () => contexts.forEach((context) => context.state !== "running" && context.resume());
  for (const type of ["pointerdown", "keydown", "touchend"]) addEventListener(type, resume, { capture: true });
}

/**
 * Which of the game's modules this browser plays, of the graphics APIs it was built for ("webgpu",
 * "webgl2"): WebGPU where the browser gives the page an adapter to draw with, as Bevy's own pages
 * choose, and WebGL2 otherwise. Null when it can draw through none of them.
 */
export async function graphicsFor(built) {
  if (built.includes("webgpu") && navigator.gpu) {
    try {
      if (await navigator.gpu.requestAdapter()) return "webgpu";
    } catch {
      // A browser with WebGPU and no adapter for it, its GPU blocked say: WebGL2's, then.
    }
  }
  if (built.includes("webgl2") && document.createElement("canvas").getContext("webgl2")) return "webgl2";
  return null;
}

/** Fetches a file onto the disk at its path, saying how much of it has come as it does. */
export async function fetchFile(url, path, progress) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url} could not be fetched: ${response.status} ${response.statusText}`);
  const total = Number(response.headers.get("Content-Length")) || 0;
  const reader = response.body.getReader();
  const chunks = [];
  let received = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    chunks.push(value);
    received += value.length;
    progress?.(received, total);
  }
  const bytes = new Uint8Array(received);
  let at = 0;
  for (const chunk of chunks) {
    bytes.set(chunk, at);
    at += chunk.length;
  }
  addFile(path, bytes);
  return received;
}
