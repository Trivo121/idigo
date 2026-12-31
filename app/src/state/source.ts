import { useEffect, useMemo, useSyncExternalStore } from 'react';
import { backend, type GroupBy, type ItemFilter, type ItemId, type ItemSummary } from '@/backend';
import type { GridSection } from '@/lib/grid';
import { messageOf } from './app';

const PAGE = 200;
const KEEP_PAGES = 40;

/** A long list of items that the grid and the viewer read by position. */
export interface ItemSource {
  readonly sections: GridSection[];
  readonly total: number;
  readonly state: 'loading' | 'ready' | 'failed';
  readonly failure: string;
  /** Undefined until that part of the list has arrived. */
  at(index: number): ItemSummary | undefined;
  /** Asks for a part of the list. `to` is not included. */
  need(from: number, to: number): void;
  idsBetween(from: number, to: number): Promise<ItemId[]>;
  /** Finds an item that may have moved, looking near where it was. */
  positionOf(id: ItemId, near: number): number;
  subscribe(listener: () => void): () => void;
  /** Goes up on every change, so React knows when to redraw. */
  version(): number;
}

abstract class Observable {
  private listeners = new Set<() => void>();
  private count = 0;
  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => void this.listeners.delete(listener);
  };
  version = () => this.count;
  protected notify() {
    this.count++;
    this.listeners.forEach((l) => l());
  }
}

/** The timeline. Knows the count of each group at once, and loads items in pages when needed. */
export class TimelineSource extends Observable implements ItemSource {
  sections: GridSection[] = [];
  total = 0;
  state: ItemSource['state'] = 'loading';
  failure = '';
  private pages = new Map<number, ItemSummary[]>();
  private loading = new Map<number, number>();
  /** Goes up when the library changes. Older answers are ignored, but shown until new ones arrive. */
  private round = 0;
  private fresh = new Set<number>();
  private wanted: [number, number] = [0, 0];
  private timer: ReturnType<typeof setTimeout> | undefined;
  private stop: (() => void) | undefined;
  private groupBy: GroupBy = 'month';

  constructor(readonly filter: ItemFilter) {
    super();
  }

  /** Starts listening for changes. Returns a function that stops. */
  open(groupBy: GroupBy) {
    this.groupBy = groupBy;
    this.stop = backend.on('library.changed', ({ reason }) => {
      // Indexing can report many new files a second. Waiting a little avoids constant reloading.
      if (reason === 'added') this.timer ??= setTimeout(() => { this.timer = undefined; void this.reload(); }, 400);
      else void this.reload();
    });
    void this.reload();
    return () => {
      this.stop?.();
      clearTimeout(this.timer);
      this.timer = undefined;
    };
  }

  reload = async () => {
    const round = ++this.round;
    this.fresh.clear();
    this.loading.clear();
    try {
      const { total, groups } = await backend.call('timeline.get', { filter: this.filter, groupBy: this.groupBy });
      if (round !== this.round) return;
      // Fetch what is on screen before showing the new layout, so tiles do not flash.
      const [from, to] = this.wanted;
      const first = Math.floor(from / PAGE);
      const last = Math.floor(Math.max(from, Math.min(to, total) - 1) / PAGE);
      const pages = await Promise.all(Array.from({ length: total ? last - first + 1 : 0 }, async (_, i) => [first + i, await this.fetch(first + i)] as const));
      if (round !== this.round) return;
      this.pages = new Map(pages);
      this.fresh = new Set(pages.map(([n]) => n));
      this.total = total;
      this.sections = groups;
      this.state = 'ready';
    } catch (error) {
      if (round !== this.round) return;
      this.state = 'failed';
      this.failure = messageOf(error);
    }
    this.notify();
  };

  private fetch = (page: number) => backend.call('items.list', { filter: this.filter, offset: page * PAGE, limit: PAGE });

  at = (index: number) => this.pages.get(Math.floor(index / PAGE))?.[index % PAGE];

  need = (from: number, to: number) => {
    this.wanted = [from, to];
    if (this.state !== 'ready') return;
    for (let page = Math.floor(Math.max(0, from) / PAGE); page * PAGE < Math.min(to, this.total); page++) {
      if (this.fresh.has(page) || this.loading.get(page) === this.round) continue;
      const round = this.round;
      this.loading.set(page, round);
      this.fetch(page).then(
        (items) => {
          if (round !== this.round) return;
          this.pages.set(page, items);
          this.fresh.add(page);
          this.loading.delete(page);
          this.dropFarPages();
          this.notify();
        },
        () => this.loading.delete(page),
      );
    }
  };

  private dropFarPages() {
    if (this.pages.size <= KEEP_PAGES) return;
    const middle = (this.wanted[0] + this.wanted[1]) / 2 / PAGE;
    const far = [...this.pages.keys()].sort((a, b) => Math.abs(b - middle) - Math.abs(a - middle));
    for (const page of far.slice(0, this.pages.size - KEEP_PAGES)) {
      this.pages.delete(page);
      this.fresh.delete(page);
    }
  }

  idsBetween = (from: number, to: number) => backend.call('items.ids', { filter: this.filter, from, to });

  positionOf = (id: ItemId, near: number) => {
    if (this.at(near)?.id === id) return near;
    for (const [page, items] of this.pages) {
      const i = items.findIndex((item) => item.id === id);
      if (i >= 0) return page * PAGE + i;
    }
    return -1;
  };
}

/** A short list that is already in memory: search results and Recently Deleted. */
export class ListSource extends Observable implements ItemSource {
  /** The search that found these items, so that the viewer can mark its words. */
  search: { text: string; ignoredChips: string[] } | undefined;
  readonly state = 'ready';
  readonly failure = '';
  private items: ItemSummary[] = [];
  sections: GridSection[] = [];
  get total() {
    return this.items.length;
  }
  replace(items: ItemSummary[]) {
    this.items = items;
    this.sections = items.length ? [{ key: 'results', count: items.length }] : [];
    this.notify();
  }
  /** Takes items out at once, without waiting for the next answer. */
  remove(ids: ItemId[]) {
    this.replace(this.items.filter((i) => !ids.includes(i.id)));
  }
  at = (index: number) => this.items[index];
  need = () => undefined;
  idsBetween = (from: number, to: number) => Promise.resolve(this.items.slice(from, to).map((i) => i.id));
  positionOf = (id: ItemId) => this.items.findIndex((i) => i.id === id);
}

/** Redraws the component whenever the source changes. */
export function useSource<S extends ItemSource>(source: S): S {
  useSyncExternalStore(source.subscribe, source.version);
  return source;
}

export function useTimeline(filter: ItemFilter, groupBy: GroupBy): TimelineSource {
  const key = JSON.stringify(filter);
  const source = useMemo(() => new TimelineSource(JSON.parse(key) as ItemFilter), [key]);
  useEffect(() => source.open(groupBy), [source, groupBy]);
  return useSource(source);
}
