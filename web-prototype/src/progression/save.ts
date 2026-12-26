import { migrateProgress, type ProgressData } from "./progression";

export interface SaveSlot {
  slot: number;
  savedAt: number;
  data: ProgressData;
}

export const SLOT_COUNT = 3;
const DB = "rescue-city";
const STORE = "saves";
const LS_PREFIX = "rescue-city-save-";

function openDb(): Promise<IDBDatabase | null> {
  return new Promise((resolve) => {
    try {
      // Accessing indexedDB itself can throw (e.g. storage disabled / sandboxed iframes).
      if (typeof indexedDB === "undefined") return resolve(null);
      const req = indexedDB.open(DB, 1);
      req.onupgradeneeded = () => req.result.createObjectStore(STORE, { keyPath: "slot" });
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => resolve(null);
      req.onblocked = () => resolve(null);
    } catch {
      resolve(null);
    }
  });
}

/** Save slots in IndexedDB with a localStorage fallback (e.g. private browsing). */
export class SaveStore {
  private db: Promise<IDBDatabase | null> = openDb();

  async load(slot: number): Promise<SaveSlot | null> {
    const db = await this.db;
    let raw: SaveSlot | null = null;
    if (db) {
      raw = await new Promise<SaveSlot | null>((resolve) => {
        try {
          const req = db.transaction(STORE, "readonly").objectStore(STORE).get(slot);
          req.onsuccess = () => resolve((req.result as SaveSlot) ?? null);
          req.onerror = () => resolve(null);
        } catch {
          resolve(null);
        }
      });
    }
    if (!raw) {
      try {
        const s = localStorage.getItem(LS_PREFIX + slot);
        if (s) raw = JSON.parse(s) as SaveSlot;
      } catch {
        raw = null;
      }
    }
    return raw ? { slot, savedAt: raw.savedAt ?? 0, data: migrateProgress(raw.data) } : null;
  }

  async save(slot: number, data: ProgressData): Promise<void> {
    const entry: SaveSlot = { slot, savedAt: Date.now(), data: structuredClone(data) };
    const db = await this.db;
    if (db) {
      await new Promise<void>((resolve) => {
        try {
          const tx = db.transaction(STORE, "readwrite");
          tx.objectStore(STORE).put(entry);
          tx.oncomplete = () => resolve();
          tx.onerror = () => resolve();
          tx.onabort = () => resolve();
        } catch {
          resolve();
        }
      });
    }
    try {
      localStorage.setItem(LS_PREFIX + slot, JSON.stringify(entry));
    } catch {
      // Ignore quota/private-mode errors; IndexedDB copy may still exist.
    }
  }

  async remove(slot: number): Promise<void> {
    const db = await this.db;
    if (db) {
      await new Promise<void>((resolve) => {
        try {
          const tx = db.transaction(STORE, "readwrite");
          tx.objectStore(STORE).delete(slot);
          tx.oncomplete = () => resolve();
          tx.onerror = () => resolve();
          tx.onabort = () => resolve();
        } catch {
          resolve();
        }
      });
    }
    try {
      localStorage.removeItem(LS_PREFIX + slot);
    } catch {
      // ignore
    }
  }

  async list(): Promise<(SaveSlot | null)[]> {
    const out: (SaveSlot | null)[] = [];
    for (let i = 0; i < SLOT_COUNT; i++) out.push(await this.load(i));
    return out;
  }
}
