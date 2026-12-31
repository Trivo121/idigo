import { beforeEach, describe, expect, it } from 'vitest';
import { createMockBackend } from './mock';
import { CONTRACT_VERSION, type Backend, type ItemFilter } from './types';

/**
 * What every backend must do. Today it runs against the mock. The real engine must pass the
 * same list, by passing its own factory to `describeContract`.
 */
export function describeContract(name: string, create: () => Backend) {
  describe(`${name} follows the contract`, () => {
    const all: ItemFilter = { view: { type: 'all' } };
    let b: Backend;
    beforeEach(() => {
      b = create();
    });
    const first = async (n: number, filter = all) => b.call('items.list', { filter, offset: 0, limit: n });

    it('states its contract version', async () => {
      expect((await b.call('app.getState', {})).contractVersion).toBe(CONTRACT_VERSION);
    });

    it('gives a timeline that matches the items, newest first', async () => {
      const { total } = await b.call('timeline.get', { filter: all, groupBy: 'month' });
      const items = await first(total);
      expect(items).toHaveLength(total);
      const dates = items.map((i) => i.date);
      expect(dates).toEqual([...dates].sort().reverse());
      for (const [groupBy, length] of [['day', 10], ['month', 7], ['year', 4]] as const) {
        const { groups } = await b.call('timeline.get', { filter: all, groupBy });
        let at = 0;
        for (const { key, count } of groups) {
          expect(key).toHaveLength(length);
          expect(items.slice(at, at + count).every((i) => i.date.startsWith(key))).toBe(true);
          at += count;
        }
        expect(at).toBe(total);
      }
    });

    it('lists recent arrivals by the day they arrived', async () => {
      const recent: ItemFilter = { view: { type: 'recent' } };
      const { total, groups } = await b.call('timeline.get', { filter: recent, groupBy: 'day' });
      expect(total).toBeGreaterThan(0);
      expect(total).toBeLessThan((await b.call('timeline.get', { filter: all, groupBy: 'day' })).total);
      expect(groups.map((g) => g.key)).toEqual(groups.map((g) => g.key).sort().reverse());
      const items = await first(total, recent);
      expect(items).toHaveLength(total);
      expect(items.some((i) => i.date < groups.at(-1)!.key)).toBe(true);
    });

    it('pages without gaps or repeats, and ids match items', async () => {
      const whole = await first(100);
      const paged = [...(await first(40)), ...(await b.call('items.list', { filter: all, offset: 40, limit: 60 }))];
      expect(paged.map((i) => i.id)).toEqual(whole.map((i) => i.id));
      expect(await b.call('items.ids', { filter: all, from: 10, to: 20 })).toEqual(whole.slice(10, 20).map((i) => i.id));
    });

    it('combines filters', async () => {
      const filter: ItemFilter = { view: { type: 'all' }, kinds: ['screenshot'], from: '2025-01-01', to: '2025-12-31' };
      const items = await first(1000, filter);
      expect(items.length).toBeGreaterThan(0);
      expect(items.every((i) => i.kind === 'screenshot' && i.date.startsWith('2025'))).toBe(true);
    });

    it('remembers favourites', async () => {
      const [item] = await first(1);
      await b.call('items.setFavourite', { ids: [item!.id], value: true });
      expect((await b.call('items.get', { id: item!.id })).favourite).toBe(true);
      expect((await first(1000, { view: { type: 'favourites' } })).some((i) => i.id === item!.id)).toBe(true);
    });

    it('deletes and restores without losing anything', async () => {
      const before = (await b.call('timeline.get', { filter: all, groupBy: 'month' })).total;
      const ids = (await first(3)).map((i) => i.id);
      const album = await b.call('albums.create', { name: 'Keep', itemIds: ids });
      const { done, failed } = await b.call('items.delete', { ids });
      expect([done.length, failed.length]).toEqual([3, 0]);
      expect((await b.call('timeline.get', { filter: all, groupBy: 'month' })).total).toBe(before - 3);
      const held = await b.call('trash.list', {});
      expect(ids.every((id) => held.some((h) => h.item.id === id && h.daysLeft === 30))).toBe(true);
      await b.call('trash.restore', { ids });
      expect((await b.call('timeline.get', { filter: all, groupBy: 'month' })).total).toBe(before);
      expect((await b.call('albums.list', {})).find((a) => a.id === album.id)?.itemCount).toBe(3);
    });

    it('keeps files that have no Recycle Bin until the user decides', async () => {
      const waiting = (await b.call('trash.list', {})).filter((d) => d.daysLeft === 0);
      expect(waiting.every((d) => !d.recycleBin)).toBe(true);
    });

    it('reports items it could not delete instead of failing the whole request', async () => {
      const items = await first(100000);
      const cloud = items.find((i) => i.status === 'cloud')!;
      const result = await b.call('items.delete', { ids: [items[0]!.id, cloud.id] });
      expect(result.done).toEqual([items[0]!.id]);
      expect(result.failed).toMatchObject([{ id: cloud.id, reason: 'cloudOnly' }]);
    });

    it('refuses two albums with the same name', async () => {
      await b.call('albums.create', { name: 'Trip' });
      await expect(b.call('albums.create', { name: ' trip ' })).rejects.toMatchObject({ code: 'nameTaken' });
      await expect(b.call('albums.create', { name: '  ' })).rejects.toThrow();
    });

    it('keeps the order and the covers that the user chose', async () => {
      const ids = (await first(3)).map((i) => i.id);
      const a = await b.call('albums.create', { name: 'One', itemIds: ids });
      const c = await b.call('albums.create', { name: 'Two' });
      const names = async () => (await b.call('albums.list', {})).map((x) => x.name);
      expect((await names()).slice(0, 2)).toEqual(['Two', 'One']);
      const order = (await b.call('albums.list', {})).map((x) => x.id);
      await b.call('albums.reorder', { ids: [a.id, ...order.filter((id) => id !== a.id)] });
      expect((await names()).slice(0, 2)).toEqual(['One', 'Two']);
      expect((await b.call('albums.setCover', { id: a.id, itemId: ids[2]! })).cover?.id).toBe(ids[2]);
      expect((await b.call('albums.removeItems', { id: a.id, itemIds: [ids[2]!] })).cover?.id).toBe(ids[0]);
      await expect(b.call('albums.setCover', { id: c.id, itemId: ids[0]! })).rejects.toMatchObject({ code: 'notFound' });
    });

    it('deleting an album keeps its pictures', async () => {
      const ids = (await first(2)).map((i) => i.id);
      const album = await b.call('albums.create', { name: 'Short-lived', itemIds: ids });
      await b.call('albums.delete', { id: album.id });
      expect((await b.call('items.get', { id: ids[0]! })).id).toBe(ids[0]);
    });

    it('answers unknown items with notFound', async () => {
      await expect(b.call('items.get', { id: 99999999 })).rejects.toMatchObject({ code: 'notFound' });
    });

    it('tells listeners when the library changes, until they stop listening', async () => {
      let calls = 0;
      const stop = b.on('library.changed', () => calls++);
      const [item] = await first(1);
      await b.call('items.setFavourite', { ids: [item!.id], value: true });
      expect(calls).toBe(1);
      stop();
      await b.call('items.setFavourite', { ids: [item!.id], value: false });
      expect(calls).toBe(1);
    });

    const run = (text: string, mode: 'fast' | 'full' = 'full', ignoredChips: string[] = []) => b.call('search.run', { text, mode, ignoredChips, filter: all, limit: 100 });

    it('finds words inside pictures and marks where they are', async () => {
      const { hits } = await run('exam timetable');
      expect(hits.length).toBeGreaterThan(0);
      const { snippet } = hits[0]!;
      expect(snippet!.ranges.map(([a, z]) => snippet!.text.slice(a, z).toLowerCase())).toContain('exam');
    });

    it('says where the words are in a picture', async () => {
      const { hits } = await run('exam timetable');
      const { id } = hits[0]!.item;
      const { lines } = (await b.call('items.get', { id })).text;
      const marks = await b.call('search.marks', { id, text: 'exam timetable', ignoredChips: [] });
      const words = marks.flatMap(({ line, ranges }) => ranges.map(([from, to]) => lines[line]!.text.slice(from, to).toLowerCase()));
      expect(new Set(words)).toEqual(new Set(['exam', 'timetable']));
      expect(await b.call('search.marks', { id, text: 'exam giraffe', ignoredChips: [] })).toEqual([]);
    });

    it('remembers the last searches, each once, until they are cleared', async () => {
      await b.call('search.clearRecent', {});
      for (const text of ['pizza', ' exam ', 'x', 'PIZZA']) await b.call('search.remember', { text });
      expect(await b.call('search.recent', {})).toEqual(['PIZZA', 'exam']);
      for (let i = 0; i < 12; i++) await b.call('search.remember', { text: `word ${i}` });
      expect(await b.call('search.recent', {})).toHaveLength(8);
      await b.call('search.clearRecent', {});
      expect(await b.call('search.recent', {})).toEqual([]);
    });

    it('opens only web and email addresses', async () => {
      for (const url of ['file:///C:/Windows/notepad.exe', 'ms-settings:privacy', 'javascript:alert(1)', 'www.example.com'])
        await expect(b.call('app.openLink', { url })).rejects.toMatchObject({ code: 'notSupported' });
    });

    it('uses picture content only in full mode', async () => {
      expect((await run('beach', 'fast')).hits.some((h) => h.reason === 'picture')).toBe(false);
      const full = await run('beach');
      expect(full.pictureSearch).toBe('used');
      expect(full.hits.some((h) => h.reason === 'picture')).toBe(true);
    });

    it('turns a month into a chip, and into a word when the chip is removed', async () => {
      const { chips, hits } = await run('receipt march');
      expect(chips).toMatchObject([{ id: 'date:month-3', kind: 'date' }]);
      expect(hits.every((h) => h.item.date.slice(5, 7) === '03')).toBe(true);
      expect((await run('receipt march', 'full', ['date:month-3'])).chips).toEqual([]);
    });

    it('returns nothing for something that is not there', async () => {
      expect((await run('zebra crossing helicopter')).hits).toEqual([]);
    });
  });
}

describeContract('The mock', () => createMockBackend({ items: 900, setup: 'done', scenario: 'normal', latency: 0, fail: [] }));
