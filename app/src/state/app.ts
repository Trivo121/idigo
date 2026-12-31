import { create } from 'zustand';
import { backend, BackendError, CONTRACT_VERSION, type Album, type Folder, type IndexStatus, type ItemFilter, type ItemId, type ModelStatus, type Settings, type View } from '@/backend';
import { toast } from '@/ui';

export type SettingsSection = 'folders' | 'indexing' | 'search' | 'quick' | 'look' | 'skipped' | 'storage' | 'help';

export type Page =
  | { name: 'items'; view: View }
  | { name: 'albums' }
  | { name: 'trash' }
  | { name: 'settings'; section: SettingsSection };

export type ExtraFilter = Omit<ItemFilter, 'view'>;

interface AppStore {
  status: 'loading' | 'setup' | 'ready' | 'failed';
  failure: string;
  engineRunning: boolean;
  version: string;
  settings: Settings;
  index: IndexStatus;
  model: ModelStatus;
  folders: Folder[];
  albums: Album[];
  trashCount: number;

  page: Page;
  filter: ExtraFilter;
  search: string;
  ignoredChips: string[];
  /** Whether the list of keyboard shortcuts is open. */
  shortcuts: boolean;

  start: () => Promise<void>;
  finishSetup: () => Promise<void>;
  go: (page: Page) => void;
  setFilter: (filter: ExtraFilter) => void;
  /** Changes some conditions and keeps the others. An empty value removes a condition. */
  changeFilter: (patch: { [K in keyof ExtraFilter]?: ExtraFilter[K] | undefined }) => void;
  /** Leaves the album or folder, and keeps the words and filters. */
  searchAll: () => void;
  setSearch: (text: string) => void;
  ignoreChip: (id: string) => void;
  changeSettings: (patch: Partial<Settings>) => Promise<void>;
}

const ALL: Page = { name: 'items', view: { type: 'all' } };

/** Runs a request and shows a message if it fails. Returns undefined on failure. */
export async function attempt<T>(work: () => Promise<T>): Promise<T | undefined> {
  try {
    return await work();
  } catch (error) {
    toast(messageOf(error));
    return undefined;
  }
}

export function messageOf(error: unknown): string {
  if (error instanceof BackendError && error.code === 'internal') return 'Something went wrong. Nothing was changed. Try again.';
  return error instanceof Error ? error.message : 'Something went wrong. Try again.';
}

let listening = false;

export const useApp = create<AppStore>((set, get) => ({
  status: 'loading',
  failure: '',
  engineRunning: true,
  version: '',
  settings: { theme: 'system', tileSize: 'medium', tileFit: 'fill', groupBy: 'month', indexSpeed: 'normal', indexOnBattery: false, pictureSearch: true, hotkey: '', startWithWindows: false },
  index: { state: 'scanning', total: 0, textReady: 0, pictureReady: 0, skipped: 0, minutesLeft: null },
  model: { state: 'notInstalled', sizeBytes: 0, downloadedBytes: 0 },
  folders: [],
  albums: [],
  trashCount: 0,

  page: ALL,
  filter: {},
  search: '',
  ignoredChips: [],
  shortcuts: false,

  start: async () => {
    if (!listening) {
      listening = true;
      const refreshIndex = () => void backend.call('index.getStatus', {}).then((index) => set({ index }), () => undefined);
      backend.on('index.changed', (index) => set({ index }));
      backend.on('model.changed', (model) => set({ model }));
      backend.on('settings.changed', (settings) => set({ settings }));
      backend.on('folders.changed', (folders) => { set({ folders }); refreshIndex(); });
      backend.on('albums.changed', (albums) => set({ albums }));
      backend.on('trash.changed', ({ count }) => { set({ trashCount: count }); refreshIndex(); });
      backend.on('engine.changed', ({ running }) => {
        set({ engineRunning: running });
        if (running) void get().start();
      });
    }
    set({ status: 'loading' });
    try {
      const state = await backend.call('app.getState', {});
      if (state.contractVersion !== CONTRACT_VERSION) throw new Error('The app and its engine are different versions. Reinstall to fix this.');
      const [index, model, folders, albums, trash] = await Promise.all([
        backend.call('index.getStatus', {}),
        backend.call('model.get', {}),
        backend.call('folders.list', {}),
        backend.call('albums.list', {}),
        backend.call('trash.list', {}),
      ]);
      set({ status: state.setupDone ? 'ready' : 'setup', engineRunning: true, version: state.appVersion, settings: state.settings, index, model, folders, albums, trashCount: trash.length });
    } catch (error) {
      set({ status: 'failed', failure: messageOf(error) });
    }
  },

  finishSetup: async () => {
    await backend.call('app.completeSetup', {});
    set({ page: ALL });
    await get().start();
  },

  go: (page) => set({ page, filter: {}, search: '', ignoredChips: [] }),
  setFilter: (filter) => set({ filter }),
  changeFilter: (patch) =>
    set((s) => ({ filter: Object.fromEntries(Object.entries({ ...s.filter, ...patch }).filter(([, v]) => v && !(Array.isArray(v) && !v.length))) })),
  searchAll: () => set({ page: ALL }),
  setSearch: (search) =>
    set((s) => ({
      search,
      ignoredChips: search.trim() ? s.ignoredChips : [],
      // Searching from a page without pictures searches everything.
      page: s.page.name === 'items' || !search.trim() ? s.page : ALL,
    })),
  ignoreChip: (id) => set((s) => ({ ignoredChips: [...s.ignoredChips, id] })),

  changeSettings: async (patch) => {
    const before = get().settings;
    set({ settings: { ...before, ...patch } });
    try {
      set({ settings: await backend.call('settings.update', patch) });
    } catch (error) {
      set({ settings: before });
      toast(messageOf(error));
    }
  },
}));

// ---------------------------------------------------------------- selection

interface SelectionStore {
  ids: ReadonlySet<ItemId>;
  /** Where a range starts, as a position in the grid. */
  anchor: number;
  set: (ids: Iterable<ItemId>, anchor?: number) => void;
  toggle: (id: ItemId, at: number) => void;
  clear: () => void;
}

export const useSelection = create<SelectionStore>((set) => ({
  ids: new Set(),
  anchor: 0,
  set: (ids, anchor) => set((s) => ({ ids: new Set(ids), anchor: anchor ?? s.anchor })),
  toggle: (id, at) =>
    set((s) => {
      const ids = new Set(s.ids);
      if (!ids.delete(id)) ids.add(id);
      return { ids, anchor: at };
    }),
  clear: () => set((s) => (s.ids.size ? { ids: new Set() } : s)),
}));
