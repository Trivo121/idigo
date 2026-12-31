import { memo, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from 'react';
import { backend, type ItemId, type ItemSummary } from '@/backend';
import { count, groupName } from '@/lib/format';
import { layoutGrid, moveFocus, rowOf, scrollToShow, visibleRows, type GridRow, type Move } from '@/lib/grid';
import { attempt, copyItems, copyPicture, copyText, deleteItems, setFavourite, useApp, useSelection, useSource, useViewer, type ItemSource } from '@/state';
import { cx, RightClickMenu, type MenuEntry } from '@/ui';
import s from './grid.module.css';
import { Scrubber } from './Scrubber';
import { Tile } from './Tile';

const TILE = { small: 112, medium: 168, large: 252 };
const GAP = 6;
const HEADING = 48;
/** The grid redraws when scrolling passes this many pixels, not on every pixel. */
const STEP = 80;

const MOVES: Record<string, Move> = { ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down', PageUp: 'pageUp', PageDown: 'pageDown', Home: 'first', End: 'last' };

const PERIOD: Record<number, string> = { 4: 'year', 7: 'month', 10: 'day' };

interface ItemGridProps {
  source: ItemSource;
  label: string;
  headings?: boolean;
  /** Text under each tile, how much room it needs, and the same words for screen readers. */
  caption?: { height: number; render: (item: ItemSummary) => ReactNode; text: (item: ItemSummary) => string };
  menu: (ids: ItemId[], item: ItemSummary) => MenuEntry[];
  onOpen?: (index: number) => void;
  onDelete?: (ids: ItemId[]) => void;
  /** Called the first time the user moves through or picks something. */
  onUse?: () => void;
}

export function ItemGrid({ source, label, headings = false, caption, menu, onOpen, onDelete = (ids) => void deleteItems(ids), onUse }: ItemGridProps) {
  useSource(source);
  const { tileSize, tileFit } = useApp((a) => a.settings);
  const selected = useSelection((x) => x.ids);
  const viewer = useViewer((v) => v.open);
  const scroller = useRef<HTMLDivElement>(null);
  const [view, setView] = useState({ width: 0, height: 0 });
  const [top, setTop] = useState(0);
  const [focus, setFocus] = useState(0);
  const [menuEntries, setMenuEntries] = useState<MenuEntry[]>([]);
  /** Set when the keyboard moved the focus, so the tile takes it once it is drawn. */
  const wantsFocus = useRef(false);

  const layout = useMemo(
    () => layoutGrid(source.sections, { width: view.width, minTile: TILE[tileSize], gap: GAP, heading: headings ? HEADING : 0, caption: caption?.height ?? 0 }),
    [source.sections, view.width, tileSize, headings, caption?.height],
  );

  // ------------------------------------------------------------ size and scroll
  useLayoutEffect(() => {
    const el = scroller.current!;
    const measure = () => {
      const style = getComputedStyle(el);
      setView({ width: Math.floor(el.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight)), height: el.clientHeight });
    };
    measure();
    const watch = new ResizeObserver(measure);
    watch.observe(el);
    return () => watch.disconnect();
  }, []);

  // Keeps the same picture at the top when tiles change size, headings change or the window is resized.
  const keep = useRef({ item: 0, offset: 0 });
  const previous = useRef(layout);
  useLayoutEffect(() => {
    const before = previous.current;
    previous.current = layout;
    if (before === layout || !layout.total || !before.total) return;
    // The length of a key says whether the headings are days, months or years.
    const grouping = (g: typeof layout) => g.sections[0]!.key.length;
    if (before.columns === layout.columns && before.tile === layout.tile && grouping(before) === grouping(layout)) return;
    const { item, offset } = keep.current;
    scroller.current!.scrollTop = item === 0 ? offset : rowOf(layout, Math.min(item, layout.total - 1)).top + offset;
  }, [layout]);

  const onScroll = () => {
    const y = scroller.current!.scrollTop;
    setTop(Math.floor(y / STEP) * STEP);
    const row = layout.total ? visibleRows(layout, y, 1, 0).rows[0] : undefined;
    keep.current = row ? { item: row.start, offset: y - row.top } : { item: 0, offset: y };
  };

  const rows = useMemo(() => visibleRows(layout, top, view.height + STEP, 480), [layout, top, view.height]);
  const from = rows.rows[0]?.start ?? 0;
  const to = rows.rows.at(-1)?.end ?? 200;
  const version = source.version();
  useEffect(() => source.need(from, to), [source, from, to, version]);

  // ------------------------------------------------------------ focus
  const current = Math.min(focus, Math.max(0, layout.total - 1));
  const drawn = useMemo(() => {
    if (!layout.total) return [];
    const own = rowOf(layout, current);
    // The focused tile stays drawn when scrolled away, or the keyboard would lose its place.
    // Rows stay in order, because a browser drops the focus of an element that is moved.
    return rows.rows.some((r) => r.row === own.row) ? rows.rows : [...rows.rows, own].sort((a, b) => a.row - b.row);
  }, [rows, layout, current]);

  const reveal = useCallback(
    (index: number) => {
      const el = scroller.current!;
      el.scrollTop = scrollToShow(layout, index, el.scrollTop, el.clientHeight);
    },
    [layout],
  );

  useEffect(() => {
    if (!wantsFocus.current) return;
    wantsFocus.current = false;
    scroller.current!.querySelector<HTMLElement>(`[data-index="${current}"]`)?.focus({ preventScroll: true });
  });

  // When the viewer closes, continue from the picture that was open.
  const lastViewed = useRef<number | null>(null);
  useEffect(() => {
    if (viewer?.source === source) lastViewed.current = viewer.index;
    else if (!viewer && lastViewed.current !== null) {
      const index = lastViewed.current;
      lastViewed.current = null;
      wantsFocus.current = true;
      setFocus(index);
      reveal(index);
    }
  }, [viewer, source, reveal]);

  // ------------------------------------------------------------ selection
  const selectRange = async (a: number, b: number) => {
    const ids = await attempt(() => source.idsBetween(Math.min(a, b), Math.max(a, b) + 1));
    if (ids) useSelection.getState().set(ids);
  };
  /** What an action applies to: the selection if this item is part of it, else only this item. */
  const targets = (item: ItemSummary): ItemId[] => (selected.has(item.id) ? [...selected] : [item.id]);

  const open = (index: number) => {
    if (onOpen) onOpen(index);
    else useViewer.getState().show(source, index);
  };

  const pointed = (e: { target: EventTarget }) => {
    const el = e.target as HTMLElement;
    const index = Number(el.closest<HTMLElement>('[data-index]')?.dataset.index ?? -1);
    return { index, item: source.at(index), what: el.closest<HTMLElement>('[data-do]')?.dataset.do };
  };

  const onClick = (e: MouseEvent) => {
    const { index, item, what } = pointed(e);
    if (!item) return;
    onUse?.();
    setFocus(index);
    const { toggle, anchor } = useSelection.getState();
    if (what === 'heart') void setFavourite([item.id], !item.favourite);
    else if (e.shiftKey) void selectRange(anchor, index);
    else if (what === 'pick' || e.ctrlKey || e.metaKey || selected.size) toggle(item.id, index);
    else open(index);
  };

  const onKeyDown = (e: KeyboardEvent) => {
    if ((e.target as HTMLElement).closest('[data-index]') === null || !layout.total) return;
    const item = source.at(current);
    const ctrl = e.ctrlKey || e.metaKey;
    const move = MOVES[e.key];
    let used = true;
    if (move) {
      const next = moveFocus(layout, current, move, view.height);
      const { anchor, ids } = useSelection.getState();
      if (e.shiftKey) {
        const start = ids.size ? anchor : current;
        useSelection.setState({ anchor: start });
        void selectRange(start, next);
      }
      wantsFocus.current = true;
      setFocus(next);
      reveal(next);
      onUse?.();
    } else if (ctrl && e.key.toLowerCase() === 'a') void selectRange(0, layout.total - 1);
    else if (!item) used = false;
    else if (e.key === 'Enter') open(current);
    else if (e.key === ' ') useSelection.getState().toggle(item.id, current);
    else if (e.key === 'Delete') onDelete(targets(item));
    else if (e.key.toLowerCase() === 'f' && !ctrl) void setFavourite(targets(item), !item.favourite);
    else if (ctrl && e.shiftKey && e.key.toLowerCase() === 't') void copyText(item.id);
    else if (ctrl && e.key.toLowerCase() === 'c') void (targets(item).length > 1 ? copyItems(targets(item)) : copyPicture(item));
    else used = false;
    if (used) e.preventDefault();
  };

  const onContextMenu = (e: MouseEvent) => {
    const { index, item } = pointed(e);
    setMenuEntries(item ? menu(targets(item), item) : []);
    if (item) setFocus(index);
    else e.preventDefault();
  };

  const selectSection = (section: number) => {
    const start = layout.firstItem[section]!;
    void selectRange(start, start + layout.sections[section]!.count - 1);
  };

  return (
    <div className={s.frame}>
      <RightClickMenu entries={menuEntries}>
        <div ref={scroller} className={s.scroll} onScroll={onScroll} onContextMenu={onContextMenu} data-testid="grid-scroll">
          {layout.total > 0 && view.width > 0 && (
            <div
              className={cx(s.canvas, selected.size > 0 && s.choosing)}
              style={{ height: layout.height + 24 }}
              role="grid"
              aria-label={label}
              aria-multiselectable
              aria-rowcount={layout.rowCount}
              aria-colcount={layout.columns}
              onClick={onClick}
              onKeyDown={onKeyDown}
              onFocus={(e) => { const { index } = pointed(e); if (index >= 0) setFocus(index); }}
              onDragStart={(e) => {
                e.preventDefault();
                const { item } = pointed(e);
                if (item) void attempt(() => backend.call('items.drag', { ids: targets(item) }));
              }}
            >
              {[...new Set(drawn.map((r) => r.section))].map((section) => {
                const { key, count: size } = layout.sections[section]!;
                const sectionTop = layout.tops[section]!;
                return (
                  <div key={key} role="rowgroup" className={s.section} style={{ top: sectionTop, height: layout.heading + Math.ceil(size / layout.columns) * layout.rowHeight }}>
                    {headings && (
                      <div role="row" className={s.heading} style={{ height: HEADING }}>
                        <div role="rowheader"><h2>{groupName(key)}</h2></div>
                        <span role="gridcell">{count(size, 'item')}</span>
                        <span role="gridcell"><button type="button" tabIndex={-1} onClick={(e) => { e.stopPropagation(); selectSection(section); }}>Select {PERIOD[key.length]}</button></span>
                      </div>
                    )}
                    {drawn.filter((r) => r.section === section).map((row) => (
                      <Row key={row.row} row={row} offset={row.top - sectionTop} source={source} version={version} tile={layout.tile} fit={tileFit} selected={selected} focus={current >= row.start && current < row.end ? current : -1} caption={caption} />
                    ))}
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </RightClickMenu>
      {headings && <Scrubber layout={layout} top={top} viewHeight={view.height} onScroll={(y) => (scroller.current!.scrollTop = y)} />}
    </div>
  );
}

interface RowProps {
  row: GridRow;
  offset: number;
  source: ItemSource;
  /** Not read. Changing it redraws the row when the source has new items. */
  version: number;
  tile: number;
  fit: 'fill' | 'whole';
  selected: ReadonlySet<ItemId>;
  focus: number;
  caption: ItemGridProps['caption'];
}

const Row = memo(function Row({ row, offset, source, tile, fit, selected, focus, caption }: RowProps) {
  const tiles = [];
  for (let i = row.start; i < row.end; i++) {
    const item = source.at(i);
    tiles.push(<Tile key={i} item={item} index={i} column={i - row.start} size={tile} fit={fit} selected={item !== undefined && selected.has(item.id)} focusable={focus === i} caption={item && caption?.render(item)} captionText={item && caption?.text(item)} />);
  }
  return <div role="row" aria-rowindex={row.row + 1} className={s.row} style={{ top: offset, gap: GAP }}>{tiles}</div>;
}, (a, b) => a.version === b.version && a.source === b.source && a.offset === b.offset && a.row.row === b.row.row && a.row.start === b.row.start && a.row.end === b.row.end && a.tile === b.tile && a.fit === b.fit && a.selected === b.selected && a.focus === b.focus && a.caption === b.caption);
