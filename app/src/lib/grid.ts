/**
 * Works out where every tile goes, without drawing any of them.
 *
 * The input is only the number of items in each section, so a library of 100,000 pictures costs
 * a few hundred numbers. Tiles are square and the same size, so a position is plain arithmetic.
 */
export interface GridSection {
  key: string;
  count: number;
}

export interface GridOptions {
  width: number;
  /** Smallest tile size. Tiles grow a little to fill the row. */
  minTile: number;
  gap: number;
  /** Height of a section heading. Zero hides headings. */
  heading: number;
  /** Space under each tile for text. */
  caption?: number;
}

export interface GridLayout {
  columns: number;
  tile: number;
  gap: number;
  rowHeight: number;
  height: number;
  total: number;
  heading: number;
  /** One entry per section. */
  tops: number[];
  firstItem: number[];
  firstRow: number[];
  sections: GridSection[];
  rowCount: number;
}

export interface GridRow {
  section: number;
  /** Row number across the whole grid, starting at 0. */
  row: number;
  top: number;
  start: number;
  /** Not included. */
  end: number;
}

export function layoutGrid(sections: GridSection[], { width, minTile, gap, heading, caption = 0 }: GridOptions): GridLayout {
  const columns = Math.max(1, Math.floor((width + gap) / (minTile + gap)));
  const tile = Math.max(1, Math.floor((width - gap * (columns - 1)) / columns));
  const rowHeight = tile + caption + gap;
  const tops: number[] = [];
  const firstItem: number[] = [];
  const firstRow: number[] = [];
  let top = 0;
  let item = 0;
  let row = 0;
  for (const { count } of sections) {
    tops.push(top);
    firstItem.push(item);
    firstRow.push(row);
    const rows = Math.ceil(count / columns);
    top += heading + rows * rowHeight;
    item += count;
    row += rows;
  }
  return { columns, tile, gap, rowHeight, height: top, total: item, heading, tops, firstItem, firstRow, sections, rowCount: row };
}

/** Index of the last entry that is not greater than `value`. */
function lastAtMost(sorted: number[], value: number): number {
  let low = 0;
  let high = sorted.length - 1;
  while (low < high) {
    const mid = (low + high + 1) >> 1;
    if (sorted[mid]! <= value) low = mid;
    else high = mid - 1;
  }
  return low;
}

export const sectionAt = (g: GridLayout, y: number) => lastAtMost(g.tops, Math.max(0, y));
export const sectionOf = (g: GridLayout, item: number) => lastAtMost(g.firstItem, item);

function makeRow(g: GridLayout, section: number, rowInSection: number): GridRow {
  const first = g.firstItem[section]!;
  const start = first + rowInSection * g.columns;
  return {
    section,
    row: g.firstRow[section]! + rowInSection,
    top: g.tops[section]! + g.heading + rowInSection * g.rowHeight,
    start,
    end: Math.min(start + g.columns, first + g.sections[section]!.count),
  };
}

export function rowOf(g: GridLayout, item: number): GridRow {
  const section = sectionOf(g, item);
  return makeRow(g, section, Math.floor((item - g.firstItem[section]!) / g.columns));
}

/** The rows to draw, and the sections whose headings are in view. */
export function visibleRows(g: GridLayout, scrollTop: number, viewHeight: number, extra: number) {
  const rows: GridRow[] = [];
  const headings: number[] = [];
  if (!g.sections.length) return { rows, headings };
  const from = scrollTop - extra;
  const to = scrollTop + viewHeight + extra;
  for (let s = sectionAt(g, from); s < g.sections.length && g.tops[s]! < to; s++) {
    if (g.heading) headings.push(s);
    const rowsHere = Math.ceil(g.sections[s]!.count / g.columns);
    const body = g.tops[s]! + g.heading;
    const first = Math.max(0, Math.floor((from - body) / g.rowHeight));
    const last = Math.min(rowsHere, Math.ceil((to - body) / g.rowHeight));
    for (let r = first; r < last; r++) rows.push(makeRow(g, s, r));
  }
  return { rows, headings };
}

export type Move = 'left' | 'right' | 'up' | 'down' | 'pageUp' | 'pageDown' | 'first' | 'last';

/** Where the keyboard focus goes next. Up and down keep the column across months. */
export function moveFocus(g: GridLayout, item: number, move: Move, viewHeight: number): number {
  if (!g.total) return -1;
  const clamp = (n: number) => Math.max(0, Math.min(g.total - 1, n));
  if (move === 'left') return clamp(item - 1);
  if (move === 'right') return clamp(item + 1);
  if (move === 'first') return 0;
  if (move === 'last') return g.total - 1;
  const here = rowOf(g, item);
  const column = item - here.start;
  const page = Math.max(1, Math.floor(viewHeight / g.rowHeight) - 1);
  const target = here.row + { up: -1, down: 1, pageUp: -page, pageDown: page }[move];
  if (target < 0) return move === 'pageUp' ? column : item;
  if (target >= g.rowCount) return move === 'pageDown' ? g.total - 1 : item;
  const section = lastAtMost(g.firstRow, target);
  const row = makeRow(g, section, target - g.firstRow[section]!);
  return Math.min(row.start + column, row.end - 1);
}

/** Scroll position that brings an item fully into view, or the current one if it already is. */
export function scrollToShow(g: GridLayout, item: number, scrollTop: number, viewHeight: number, margin = 8): number {
  const { top, section, start } = rowOf(g, item);
  const firstInSection = start === g.firstItem[section];
  const upper = (firstInSection ? top - g.heading : top) - margin;
  if (upper < scrollTop) return Math.max(0, upper);
  const lower = top + g.rowHeight - g.gap + margin;
  return lower > scrollTop + viewHeight ? lower - viewHeight : scrollTop;
}
