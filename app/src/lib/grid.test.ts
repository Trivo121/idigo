import { describe, expect, it } from 'vitest';
import { layoutGrid, moveFocus, rowOf, scrollToShow, visibleRows } from './grid';

const sections = [
  { key: '2026-12', count: 7 },
  { key: '2026-11', count: 3 },
  { key: '2026-10', count: 10 },
];
// Four columns of 100 px with 10 px gaps.
const g = layoutGrid(sections, { width: 430, minTile: 100, gap: 10, heading: 40 });

describe('grid layout', () => {
  it('fits columns and adds up heights', () => {
    expect(g).toMatchObject({ columns: 4, tile: 100, rowHeight: 110, total: 20, rowCount: 2 + 1 + 3 });
    expect(g.height).toBe(3 * 40 + 6 * 110);
  });

  it('always has at least one column', () => {
    expect(layoutGrid(sections, { width: 20, minTile: 100, gap: 10, heading: 40 }).columns).toBe(1);
    expect(layoutGrid(sections, { width: 0, minTile: 100, gap: 10, heading: 40 }).tile).toBeGreaterThan(0);
  });

  it('finds the row of any item', () => {
    expect(rowOf(g, 0)).toMatchObject({ section: 0, row: 0, start: 0, end: 4, top: 40 });
    expect(rowOf(g, 6)).toMatchObject({ section: 0, row: 1, start: 4, end: 7 });
    expect(rowOf(g, 7)).toMatchObject({ section: 1, row: 2, start: 7, end: 10 });
    expect(rowOf(g, 19)).toMatchObject({ section: 2, row: 5, start: 18, end: 20 });
  });

  it('draws only rows near the view, and every item exactly once over a full scroll', () => {
    expect(visibleRows(g, 0, 150, 0).rows.map((r) => r.row)).toEqual([0]);
    const seen = new Set<number>();
    for (let y = 0; y < g.height; y += 50) for (const r of visibleRows(g, y, 100, 0).rows) for (let i = r.start; i < r.end; i++) seen.add(i);
    expect(seen.size).toBe(20);
  });

  it('handles an empty library', () => {
    const empty = layoutGrid([], { width: 400, minTile: 100, gap: 10, heading: 40 });
    expect(empty.height).toBe(0);
    expect(visibleRows(empty, 0, 500, 100).rows).toEqual([]);
    expect(moveFocus(empty, 0, 'down', 500)).toBe(-1);
  });
});

describe('moving with the keyboard', () => {
  it('moves by column across months, stopping at short rows', () => {
    expect(moveFocus(g, 1, 'down', 500)).toBe(5);
    expect(moveFocus(g, 5, 'down', 500)).toBe(8);
    expect(moveFocus(g, 3, 'down', 500)).toBe(6);
    expect(moveFocus(g, 8, 'up', 500)).toBe(5);
  });
  it('stays put at the edges', () => {
    expect(moveFocus(g, 2, 'up', 500)).toBe(2);
    expect(moveFocus(g, 19, 'down', 500)).toBe(19);
    expect(moveFocus(g, 0, 'left', 500)).toBe(0);
    expect(moveFocus(g, 19, 'right', 500)).toBe(19);
  });
  it('jumps to the ends', () => {
    expect(moveFocus(g, 9, 'first', 500)).toBe(0);
    expect(moveFocus(g, 9, 'last', 500)).toBe(19);
    expect(moveFocus(g, 1, 'pageDown', 5000)).toBe(19);
  });
  it('scrolls only when needed', () => {
    expect(scrollToShow(g, 0, 0, 400)).toBe(0);
    expect(scrollToShow(g, 19, 0, 400)).toBeGreaterThan(0);
    expect(scrollToShow(g, 0, 300, 400)).toBe(0);
  });
});

it('lays out 100,000 items quickly', () => {
  const big = Array.from({ length: 120 }, (_, i) => ({ key: String(i), count: 834 }));
  const start = performance.now();
  for (let i = 0; i < 100; i++) {
    const l = layoutGrid(big, { width: 1400, minTile: 160, gap: 6, heading: 48 });
    visibleRows(l, l.height / 2, 900, 600);
  }
  expect((performance.now() - start) / 100).toBeLessThan(2);
});
