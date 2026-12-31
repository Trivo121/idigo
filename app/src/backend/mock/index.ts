import {
  BackendError,
  CONTRACT_VERSION,
  type Album,
  type Backend,
  type DeletedItem,
  type EventName,
  type Events,
  type Folder,
  type IndexStatus,
  type ItemFilter,
  type ItemId,
  type ItemSummary,
  type Mark,
  type Method,
  type Methods,
  type ModelStatus,
  type SearchHit,
  type SearchResponse,
  type Settings,
} from '../types';
import clipUrl from './clip.webm?inline';
import { buildLibrary, factsOf, FOLDERS, TODAY, type MockItem } from './library';
import { parseQuery } from './query';
import { drawScene, placeLines, SCENES } from './scenes';

/**
 * A pretend backend that runs in the browser. It follows the same contract as the real engine.
 *
 * Address options, used by tests and by hand:
 *   ?items=50000          size of the library
 *   ?setup=new            start at the Setup screen, ignoring what was saved
 *   ?setup=done           skip Setup, ignoring what was saved
 *   ?scenario=empty       no folders chosen
 *   ?scenario=nomodel     description search not downloaded
 *   ?scenario=indexing    indexing is part-way and stays there
 *   ?scenario=battery     indexing waits for the charger
 *   ?scenario=diskfull    indexing waits for free disk space
 *   ?fail=items.delete    that request always fails (several can be given, with commas)
 *   ?latency=300          milliseconds each request takes
 */
export interface MockOptions {
  items: number;
  setup: 'new' | 'done' | 'saved';
  scenario: 'normal' | 'empty' | 'nomodel' | 'indexing' | 'battery' | 'diskfull';
  fail: string[];
  latency: number;
}

const MODEL_BYTES = 253_000_000;
const RECYCLE_AFTER_DAYS = 30;
const SAVE_KEY = 'idigo-mock';
const RECENT_SINCE = '2026-11-30';
const KEEP_SEARCHES = 8;

const defaultSettings: Settings = {
  theme: 'system',
  tileSize: 'medium',
  tileFit: 'fill',
  groupBy: 'month',
  indexSpeed: 'normal',
  indexOnBattery: false,
  pictureSearch: true,
  hotkey: 'Ctrl+Shift+Space',
  startWithWindows: false,
};

export function optionsFromAddress(address = typeof location === 'undefined' ? '' : location.search): MockOptions {
  const q = new URLSearchParams(address);
  return {
    items: Number(q.get('items') ?? 3000),
    setup: (q.get('setup') as MockOptions['setup'] | null) ?? 'saved',
    scenario: (q.get('scenario') as MockOptions['scenario'] | null) ?? 'normal',
    fail: q.get('fail')?.split(',') ?? [],
    latency: Number(q.get('latency') ?? 15),
  };
}

function load(): { setupDone: boolean; settings: Settings; searches: string[] } {
  try {
    const saved = JSON.parse(localStorage.getItem(SAVE_KEY) ?? '{}') as { setupDone?: boolean; settings?: Partial<Settings>; searches?: string[] };
    return { setupDone: saved.setupDone ?? false, settings: { ...defaultSettings, ...saved.settings }, searches: saved.searches ?? [] };
  } catch {
    return { setupDone: false, settings: defaultSettings, searches: [] };
  }
}

export function createMockBackend(options: Partial<MockOptions> = {}): Backend {
  const o: MockOptions = { ...optionsFromAddress(), ...options };
  const saved = load();
  let settings = saved.settings;
  let searches = saved.searches;
  let setupDone = o.setup === 'saved' ? saved.setupDone : o.setup === 'done';

  let library = buildLibrary(o.items);
  let byId = new Map(library.map((i) => [i.id, i]));
  let revision = 0;
  let folders: Folder[] =
    setupDone && o.scenario !== 'empty' ? FOLDERS.map((f) => ({ ...f, enabled: true, excluded: [], itemCount: 0, status: 'ok', lastScan: TODAY })) : [];
  const trash = new Map<ItemId, { item: MockItem; deletedAt: string; daysLeft: number; recycleBin: boolean }>();
  let nextAlbum = 1;
  /** In the user's order. */
  let albumOrder: number[] = [];
  const albums = new Map<number, { id: number; name: string; items: ItemId[]; cover?: ItemId }>();
  let model: ModelStatus = {
    state: setupDone && o.scenario !== 'nomodel' ? 'ready' : 'notInstalled',
    sizeBytes: MODEL_BYTES,
    downloadedBytes: setupDone && o.scenario !== 'nomodel' ? MODEL_BYTES : 0,
  };
  /** Share of the library that has been indexed, from 0 to 1. */
  let progress = ['indexing', 'battery', 'diskfull'].includes(o.scenario) ? 0.62 : setupDone ? 1 : 0;
  let pausedBy: IndexStatus['pausedBy'] = o.scenario === 'battery' ? 'battery' : o.scenario === 'diskfull' ? 'diskFull' : undefined;

  // ------------------------------------------------------------ events
  const handlers = new Map<EventName, Set<(payload: never) => void>>();
  const emit = <E extends EventName>(event: E, payload: Events[E]) =>
    handlers.get(event)?.forEach((h) => (h as (p: Events[E]) => void)(payload));
  const save = () => {
    try {
      localStorage.setItem(SAVE_KEY, JSON.stringify({ setupDone, settings, searches }));
    } catch {
      // Storage can be blocked in a preview. Nothing depends on it.
    }
  };
  const changed = (reason: Events['library.changed']['reason']) => {
    revision++;
    emit('library.changed', { reason });
  };

  // ------------------------------------------------------------ reading
  const summary = (i: MockItem): ItemSummary => {
    const { size, colour } = factsOf(i);
    return {
      id: i.id, name: i.name, kind: i.kind, date: i.date, width: size[0], height: size[1], colour,
      favourite: i.favourite, status: i.status, thumbVersion: i.status === 'needsExtension' ? 0 : 1, ...(i.durationMs ? { durationMs: i.durationMs } : {}),
    };
  };
  const find = (id: ItemId) => {
    const item = byId.get(id);
    if (!item) throw new BackendError('notFound', 'This item is no longer in your library.');
    return item;
  };
  const visible = () => {
    const on = new Set(folders.filter((f) => f.enabled).map((f) => f.id));
    return library.filter((i) => on.has(i.folderId) && !trash.has(i.id));
  };

  let filterCache: { key: string; items: MockItem[] } | undefined;
  const filtered = (f: ItemFilter): MockItem[] => {
    const key = `${revision}|${JSON.stringify(f)}`;
    if (filterCache?.key === key) return filterCache.items;
    const { view } = f;
    const inAlbum = view.type === 'album' ? new Set(albums.get(view.id)?.items) : undefined;
    const items = visible().filter(
      (i) =>
        (view.type !== 'recent' || i.added >= RECENT_SINCE) &&
        (view.type !== 'favourites' || i.favourite) &&
        (view.type !== 'screenshots' || i.kind === 'screenshot') &&
        (view.type !== 'videos' || i.kind === 'video') &&
        (view.type !== 'folder' || i.folderId === view.id) &&
        (!inAlbum || inAlbum.has(i.id)) &&
        (!f.kinds?.length || f.kinds.includes(i.kind)) &&
        (!f.folderIds?.length || f.folderIds.includes(i.folderId)) &&
        (!f.from || i.date.slice(0, 10) >= f.from) &&
        (!f.to || i.date.slice(0, 10) <= f.to) &&
        (f.favourite === undefined || i.favourite === f.favourite),
    );
    if (view.type === 'recent') items.sort((a, b) => b.added.localeCompare(a.added) || b.id - a.id);
    filterCache = { key, items };
    return items;
  };

  const listFolders = (): Folder[] => {
    const counts = new Map<number, number>();
    for (const i of library) if (!trash.has(i.id)) counts.set(i.folderId, (counts.get(i.folderId) ?? 0) + 1);
    return folders.map((f) => ({ ...f, itemCount: counts.get(f.id) ?? 0 }));
  };
  const album = (id: number): Album => {
    const a = albums.get(id);
    if (!a) throw new BackendError('notFound', 'This album no longer exists.');
    const live = a.items.filter((i) => byId.has(i) && !trash.has(i));
    const chosen = a.cover !== undefined && live.includes(a.cover) ? a.cover : live[0];
    const cover = chosen === undefined ? undefined : summary(byId.get(chosen)!);
    return { id, name: a.name, itemCount: live.length, ...(cover ? { cover: { id: cover.id, thumbVersion: 1, colour: cover.colour } } : {}) };
  };
  const listAlbums = () => albumOrder.map(album);
  const checkName = (name: string, self?: number) => {
    const clean = name.trim();
    if (!clean) throw new BackendError('nameTaken', 'Give the album a name.');
    for (const a of albums.values())
      if (a.id !== self && a.name.toLowerCase() === clean.toLowerCase()) throw new BackendError('nameTaken', `You already have an album called “${a.name}”.`);
    return clean;
  };

  // ------------------------------------------------------------ indexing
  const status = (): IndexStatus => {
    const total = visible().length;
    const skipped = library.filter((i) => i.status === 'unreadable').length;
    const hasModel = model.state === 'ready' && settings.pictureSearch;
    const state = total === 0 ? 'done' : pausedBy ? 'paused' : progress < 1 ? 'working' : 'done';
    return {
      state, total, skipped,
      ...(pausedBy ? { pausedBy } : {}),
      textReady: Math.round(total * progress),
      pictureReady: hasModel ? Math.round(total * Math.min(1, progress * 1.15)) : 0,
      minutesLeft: state === 'working' ? Math.max(1, Math.round((1 - progress) * 46)) : null,
    };
  };
  let ticking: ReturnType<typeof setInterval> | undefined;
  const startIndexing = () => {
    clearInterval(ticking);
    if (o.scenario === 'indexing') return;
    ticking = setInterval(() => {
      if (pausedBy) return;
      progress = Math.min(1, progress + 0.025);
      if (progress >= 1) clearInterval(ticking);
      emit('index.changed', status());
    }, 700);
  };

  let downloading: ReturnType<typeof setInterval> | undefined;
  const setModel = (next: Partial<ModelStatus>) => {
    model = { ...model, ...next };
    emit('model.changed', model);
  };

  // ------------------------------------------------------------ search
  const search = ({ text, filter, ignoredChips, mode, limit }: Methods['search.run']['params']): SearchResponse => {
    const q = parseQuery(text, TODAY, ignoredChips);
    const pictureSearch: SearchResponse['pictureSearch'] =
      mode === 'fast' ? 'notAsked' : !settings.pictureSearch ? 'turnedOff' : model.state !== 'ready' ? 'noModel' : 'used';
    const pool = filtered(filter).filter((i) => q.matchesDate(i.date) && (!q.kinds.length || q.kinds.includes(i.kind)) && (!q.favourite || i.favourite));
    if (!q.words.length && !q.phrases.length)
      return { chips: q.chips, pictureSearch, hits: q.chips.length ? pool.slice(0, limit).map((i) => ({ item: summary(i), reason: 'name' })) : [] };

    const wanted = [...q.phrases, ...q.words];
    const whole = q.words.join(' ');
    const byText: { item: MockItem; hit: SearchHit; exact: boolean }[] = [];
    const byPicture: { item: MockItem; score: number }[] = [];
    pool.forEach((item, index) => {
      const ready = index < pool.length * progress && item.status !== 'needsExtension';
      const lines = ready ? factsOf(item).lines : [];
      const joined = lines.join('\n').toLowerCase();
      const name = item.name.toLowerCase();
      if (wanted.every((w) => joined.includes(w))) {
        const line = lines.find((l) => l.toLowerCase().includes(wanted[0]!)) ?? lines[0]!;
        const low = line.toLowerCase();
        const ranges = wanted.map((w) => [low.indexOf(w), w.length] as const).filter(([at]) => at >= 0).map(([at, n]): [number, number] => [at, at + n]).sort((a, b) => a[0] - b[0]);
        byText.push({ item, exact: q.words.length > 1 && joined.includes(whole), hit: { item: summary(item), reason: 'text', snippet: { text: line, ranges } } });
      } else if (wanted.every((w) => name.includes(w))) {
        byText.push({ item, exact: false, hit: { item: summary(item), reason: 'name' } });
      }
      if (pictureSearch === 'used' && ready && q.words.length) {
        const { tags } = SCENES[item.scene]!;
        const words = q.words.filter((w) => w.length > 2 && !['the', 'and', 'with', 'near'].includes(w));
        const score = words.filter((w) => tags.some((t) => t === w || t === w.replace(/s$/, ''))).length / Math.max(1, words.length);
        if (score >= 0.5) byPicture.push({ item, score });
      }
    });
    byText.sort((a, b) => Number(b.exact) - Number(a.exact));
    byPicture.sort((a, b) => b.score - a.score);

    // Reciprocal rank fusion, as in docs/BACKEND.md.
    const merged = new Map<ItemId, { hit: SearchHit; score: number }>();
    byText.forEach(({ item, hit, exact }, rank) => merged.set(item.id, { hit, score: 1 / (60 + rank) + (exact ? 1 : 0) }));
    byPicture.forEach(({ item }, rank) => {
      const known = merged.get(item.id);
      if (known) {
        known.score += 1 / (60 + rank);
        if (known.hit.reason === 'text') known.hit.reason = 'both';
      } else merged.set(item.id, { hit: { item: summary(item), reason: 'picture' }, score: 1 / (60 + rank) });
    });
    return { chips: q.chips, pictureSearch, hits: [...merged.values()].sort((a, b) => b.score - a.score).slice(0, limit).map((m) => m.hit) };
  };

  const marks = ({ id, text, ignoredChips }: Methods['search.marks']['params']): Mark[] => {
    const item = find(id);
    const q = parseQuery(text, TODAY, ignoredChips);
    const wanted = [...q.phrases, ...q.words];
    const lines = factsOf(item).lines.map((l) => l.toLowerCase());
    const everything = [...lines, item.name.toLowerCase()].join('\n');
    if (item.kind === 'video' || !wanted.length || !wanted.every((w) => everything.includes(w))) return [];
    return lines.flatMap((line, n) => {
      const ranges: [number, number][] = [];
      for (const w of wanted) for (let at = line.indexOf(w); at >= 0; at = line.indexOf(w, at + w.length)) ranges.push([at, at + w.length]);
      return ranges.length ? [{ line: n, ranges: ranges.sort((a, b) => a[0] - b[0]) }] : [];
    });
  };

  if (setupDone && o.scenario !== 'empty') {
    const like = (tag: string, n: number) => library.filter((i) => SCENES[i.scene]!.tags.includes(tag) && i.status === 'ok').slice(0, n).map((i) => i.id);
    for (const [name, tag, n] of [['Exam notes', 'timetable', 9], ['Receipts', 'receipt', 24], ['Weekend trips', 'mountain', 31]] as const) {
      albums.set(nextAlbum, { id: nextAlbum, name, items: like(tag, n) });
      albumOrder.push(nextAlbum);
      nextAlbum++;
    }
    const usable = library.filter((i) => i.status === 'ok');
    usable.slice(40, 44).forEach((item, n) => trash.set(item.id, { item, deletedAt: `2026-12-${27 - n * 5}T09:12:00`, daysLeft: RECYCLE_AFTER_DAYS - 3 - n * 5, recycleBin: true }));
    // One is past its 30 days on a USB stick, which has no Recycle Bin.
    const onStick = usable.slice(44).find((i) => i.folderId === 4);
    if (onStick) trash.set(onStick.id, { item: onStick, deletedAt: '2026-11-22T18:40:00', daysLeft: 0, recycleBin: false });
  }

  // ------------------------------------------------------------ requests
  const none = () => null;
  const table: { [M in Method]: (params: Methods[M]['params']) => Methods[M]['result'] } = {
    'app.getState': () => ({ contractVersion: CONTRACT_VERSION, appVersion: '0.1.0', setupDone, pcLevel: 'standard', settings }),
    'app.completeSetup': () => {
      setupDone = true;
      save();
      startIndexing();
      return null;
    },
    'app.deleteAllData': () => {
      setupDone = false;
      settings = defaultSettings;
      searches = [];
      folders = [];
      albums.clear();
      albumOrder = [];
      trash.clear();
      progress = 0;
      model = { state: 'notInstalled', sizeBytes: MODEL_BYTES, downloadedBytes: 0 };
      save();
      changed('removed');
      return null;
    },

    'app.openStore': () => null,
    'app.openLink': ({ url }) => {
      if (!/^(https?|mailto):/i.test(url)) throw new BackendError('notSupported', 'This kind of link can’t be opened.');
      return null;
    },

    'folders.suggest': () => [
      { path: FOLDERS[0].path, name: 'Pictures', itemCount: 1284, recommended: true },
      { path: FOLDERS[1].path, name: 'Screenshots', itemCount: 2310, recommended: true },
      { path: FOLDERS[2].path, name: 'Downloads', itemCount: 467, recommended: true },
      { path: 'C:\\Users\\You\\Desktop', name: 'Desktop', itemCount: 38, recommended: false },
    ],
    'folders.pick': () => FOLDERS[3].path,
    'folders.list': listFolders,
    'folders.add': ({ paths }) => {
      for (const path of paths) {
        if (folders.some((f) => f.path === path)) continue;
        const known = FOLDERS.find((f) => f.path === path);
        folders = [...folders, { id: known?.id ?? 100 + folders.length, path, name: known?.name ?? path.split('\\').pop()!, enabled: true, excluded: [], itemCount: 0, status: 'ok', lastScan: TODAY }];
      }
      changed('added');
      emit('folders.changed', listFolders());
      return listFolders();
    },
    'folders.update': ({ id, ...patch }) => {
      folders = folders.map((f) => (f.id === id ? { ...f, ...patch } : f));
      changed('updated');
      emit('folders.changed', listFolders());
      return listFolders().find((f) => f.id === id)!;
    },
    'folders.remove': ({ id }) => {
      folders = folders.filter((f) => f.id !== id);
      changed('removed');
      emit('folders.changed', listFolders());
      return null;
    },

    'timeline.get': ({ filter, groupBy }) => {
      const groups: { key: string; count: number }[] = [];
      const items = filtered(filter);
      for (const i of items) {
        const key = (filter.view.type === 'recent' ? i.added : i.date).slice(0, { day: 10, month: 7, year: 4 }[groupBy]);
        const last = groups.at(-1);
        if (last?.key === key) last.count++;
        else groups.push({ key, count: 1 });
      }
      return { total: items.length, groups };
    },
    'items.list': ({ filter, offset, limit }) => filtered(filter).slice(offset, offset + limit).map(summary),
    'items.ids': ({ filter, from, to }) => filtered(filter).slice(from, to).map((i) => i.id),
    'items.get': ({ id }) => {
      const i = find(id);
      const { lines, size } = factsOf(i);
      const folder = FOLDERS.find((f) => f.id === i.folderId)!;
      return {
        ...summary(i),
        path: `${folder.path}\\${i.name}`,
        folderName: folder.name,
        dateSource: i.folderId === 3 ? 'modified' : 'taken',
        sizeBytes: i.sizeBytes,
        ...(i.kind === 'screenshot' ? {} : { camera: 'Phone camera' }),
        ...(i.kind === 'photo' && i.folderId === 4 ? { location: { latitude: 46.55861, longitude: 8.56139 } } : {}),
        albumIds: [...albums.values()].filter((a) => a.items.includes(id)).map((a) => a.id),
        text:
          i.status === 'needsExtension'
            ? { status: 'waiting', lines: [] }
            : i.kind === 'video'
            ? { status: 'skipped', lines: [] }
            : lines.length
              ? { status: 'done', lines: placeLines(SCENES[i.scene]!, lines, size[0], size[1]) }
              : { status: 'none', lines: [] },
      };
    },
    'items.setFavourite': ({ ids, value }) => {
      ids.forEach((id) => (find(id).favourite = value));
      changed('updated');
      return null;
    },
    'items.delete': ({ ids }) => {
      const result: Methods['items.delete']['result'] = { done: [], failed: [] };
      for (const id of ids) {
        const item = find(id);
        if (item.status === 'cloud') result.failed.push({ id, reason: 'cloudOnly', message: 'This file is only online.' });
        else if (item.status === 'missing') result.failed.push({ id, reason: 'fileMissing', message: 'This file cannot be found.' });
        else {
          trash.set(id, { item, deletedAt: TODAY, daysLeft: RECYCLE_AFTER_DAYS, recycleBin: true });
          result.done.push(id);
        }
      }
      changed('removed');
      emit('trash.changed', { count: trash.size });
      emit('albums.changed', listAlbums());
      return result;
    },
    'items.copy': ({ ids }) => {
      const online = (id: ItemId) => find(id).status === 'cloud';
      if (ids.length === 1 && online(ids[0]!)) throw new BackendError('cloudOnly', 'This file is only online. Open it first to download it.');
      return { done: ids.filter((id) => !online(id)), failed: ids.filter(online).map((id) => ({ id, reason: 'cloudOnly' as const, message: 'This file is only online.' })) };
    },
    'items.open': none,
    'items.reveal': none,
    'items.drag': none,

    'trash.list': () =>
      [...trash.values()]
        .map(({ item, deletedAt, daysLeft, recycleBin }): DeletedItem => ({ item: summary(item), originalPath: `${FOLDERS.find((f) => f.id === item.folderId)!.path}\\${item.name}`, deletedAt, daysLeft, recycleBin }))
        .sort((a, b) => b.daysLeft - a.daysLeft),
    'trash.restore': ({ ids }) => {
      ids.forEach((id) => trash.delete(id));
      changed('added');
      emit('trash.changed', { count: trash.size });
      emit('albums.changed', listAlbums());
      return { done: ids, failed: [] };
    },
    'trash.recycle': ({ ids }) => {
      const gone = new Set(ids);
      ids.forEach((id) => trash.delete(id));
      library = library.filter((i) => !gone.has(i.id));
      byId = new Map(library.map((i) => [i.id, i]));
      changed('removed');
      emit('trash.changed', { count: trash.size });
      return { done: ids, failed: [] };
    },

    'albums.list': listAlbums,
    'albums.create': ({ name, itemIds = [] }) => {
      const id = nextAlbum;
      albums.set(id, { id, name: checkName(name), items: [...itemIds] });
      albumOrder.unshift(id);
      nextAlbum++;
      emit('albums.changed', listAlbums());
      return album(id);
    },
    'albums.rename': ({ id, name }) => {
      album(id);
      albums.get(id)!.name = checkName(name, id);
      emit('albums.changed', listAlbums());
      return album(id);
    },
    'albums.delete': ({ id }) => {
      albums.delete(id);
      albumOrder = albumOrder.filter((a) => a !== id);
      emit('albums.changed', listAlbums());
      return null;
    },
    'albums.addItems': ({ id, itemIds }) => {
      album(id);
      const a = albums.get(id)!;
      a.items = [...new Set([...a.items, ...itemIds])];
      changed('updated');
      emit('albums.changed', listAlbums());
      return album(id);
    },
    'albums.removeItems': ({ id, itemIds }) => {
      album(id);
      const a = albums.get(id)!;
      a.items = a.items.filter((i) => !itemIds.includes(i));
      changed('updated');
      emit('albums.changed', listAlbums());
      return album(id);
    },
    'albums.setCover': ({ id, itemId }) => {
      album(id);
      const a = albums.get(id)!;
      if (!a.items.includes(itemId)) throw new BackendError('notFound', 'This picture is no longer in the album.');
      a.cover = itemId;
      emit('albums.changed', listAlbums());
      return album(id);
    },
    'albums.reorder': ({ ids }) => {
      const known = ids.filter((id) => albums.has(id));
      albumOrder = [...known, ...albumOrder.filter((id) => !known.includes(id))];
      emit('albums.changed', listAlbums());
      return listAlbums();
    },

    'search.run': search,
    'search.suggest': () => (visible().length * progress >= 200 ? 'exam timetable' : null),
    'search.marks': marks,
    'search.recent': () => searches,
    'search.remember': ({ text }) => {
      const clean = text.trim();
      if (clean.length > 1) searches = [clean, ...searches.filter((x) => x.toLowerCase() !== clean.toLowerCase())].slice(0, KEEP_SEARCHES);
      save();
      return searches;
    },
    'search.clearRecent': () => {
      searches = [];
      save();
      return null;
    },

    'index.getStatus': status,
    'index.setPaused': ({ paused }) => {
      pausedBy = paused ? 'user' : undefined;
      emit('index.changed', status());
      return status();
    },
    'index.listSkipped': () =>
      library.filter((i) => i.status === 'unreadable').map((i) => ({ id: i.id, path: `${FOLDERS.find((f) => f.id === i.folderId)!.path}\\${i.name}`, stage: 'read', message: 'The file is damaged or is not a real picture.' })),
    'index.retrySkipped': none,
    'index.reset': () => {
      progress = 0;
      emit('index.changed', status());
      startIndexing();
      return null;
    },

    'model.get': () => model,
    'model.download': () => {
      clearInterval(downloading);
      setModel({ state: 'downloading' });
      downloading = setInterval(() => {
        const downloadedBytes = Math.min(MODEL_BYTES, model.downloadedBytes + MODEL_BYTES / 24);
        if (downloadedBytes < MODEL_BYTES) return setModel({ downloadedBytes });
        clearInterval(downloading);
        setModel({ downloadedBytes, state: 'ready' });
        emit('index.changed', status());
      }, 160);
      return null;
    },
    'model.pauseDownload': () => {
      clearInterval(downloading);
      setModel({ state: 'paused' });
      return null;
    },
    'model.remove': () => {
      setModel({ state: 'notInstalled', downloadedBytes: 0 });
      return null;
    },

    'settings.update': (patch) => {
      settings = { ...settings, ...patch };
      save();
      emit('settings.changed', settings);
      if (pausedBy === 'battery' && settings.indexOnBattery) {
        pausedBy = undefined;
        emit('index.changed', status());
        startIndexing();
      }
      return settings;
    },
    'hotkey.check': ({ hotkey }) => ({ available: hotkey !== 'Alt+Space' }),
    'storage.get': () => ({
      thumbnailsBytes: library.length * 7200,
      indexBytes: library.length * 3900,
      modelBytes: model.state === 'ready' ? MODEL_BYTES : 0,
      deletedItemsBytes: [...trash.values()].reduce((sum, t) => sum + t.item.sizeBytes, 0),
      deletedItemsCount: trash.size,
    }),

    'window.showMain': (target) => {
      emit('main.show', target);
      return null;
    },
    'window.hideQuick': none,
  };

  // ------------------------------------------------------------ pictures
  const drawings = new Map<ItemId, string>();
  const draw = (id: ItemId) => {
    let url = drawings.get(id);
    if (!url) {
      const item = byId.get(id) ?? trash.get(id)?.item;
      if (!item) return '';
      url = `data:image/svg+xml,${encodeURIComponent(drawScene(item.scene, item.seed))}`;
      if (drawings.size > 1500) drawings.delete(drawings.keys().next().value!);
      drawings.set(id, url);
    }
    return url;
  };

  return {
    async call(method, params) {
      if (o.latency > 0) await new Promise((r) => setTimeout(r, o.latency));
      if (o.fail.includes(method)) throw new BackendError('internal', 'The pretend backend was told to fail here.');
      return table[method](params);
    },
    on(event, handler) {
      const set = handlers.get(event) ?? new Set();
      handlers.set(event, set);
      set.add(handler as (payload: never) => void);
      return () => set.delete(handler as (payload: never) => void);
    },
    thumbUrl: ({ id }) => draw(id),
    mediaUrl: ({ id }) => (byId.get(id)?.kind === 'video' ? clipUrl : draw(id)),
  };
}
