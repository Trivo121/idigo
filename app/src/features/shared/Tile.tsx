import { Check, Cloud, FileImage, FileWarning, Heart, ImageOff, Play } from 'lucide-react';
import { memo, type ReactNode } from 'react';
import type { ItemSummary } from '@/backend';
import { duration, longDate } from '@/lib/format';
import s from './grid.module.css';
import { Thumb } from './Thumb';

const KIND = { photo: 'Photo', screenshot: 'Screenshot', video: 'Video' };
const STATUS = { ok: '', missing: ', file missing', cloud: ', only online', unreadable: ', cannot be opened', needsExtension: ', needs an add-on for Windows' };

const describe = (i: ItemSummary) => `${KIND[i.kind]}, ${longDate(i.date)}, ${i.name}${i.favourite ? ', favourite' : ''}${STATUS[i.status]}${i.durationMs ? `, ${duration(i.durationMs)}` : ''}`;

interface TileProps {
  item: ItemSummary | undefined;
  index: number;
  column: number;
  size: number;
  fit: 'fill' | 'whole';
  selected: boolean;
  focusable: boolean;
  caption: ReactNode;
  captionText: string | undefined;
}

/** One picture in a grid. Clicks are handled by the grid, using the data attributes. */
export const Tile = memo(function Tile({ item, index, column, size, fit, selected, focusable, caption, captionText }: TileProps) {
  const shared = { role: 'gridcell', className: s.tile, 'data-index': index, 'aria-colindex': column + 1, tabIndex: focusable ? 0 : -1 } as const;
  if (!item)
    return (
      <div {...shared} aria-label="Loading" aria-selected={false} style={{ width: size }}>
        <div className={s.picture} style={{ height: size, background: 'var(--hover)' }} />
      </div>
    );
  return (
    <div {...shared} aria-label={captionText ? `${describe(item)}, ${captionText}` : describe(item)} aria-selected={selected} style={{ width: size }} data-fit={fit} data-dim={item.status === 'missing' || item.status === 'cloud' || undefined} draggable={item.status === 'ok'}>
      <div className={s.picture} style={{ height: size, background: item.colour }}>
        {item.status === 'unreadable' ? (
          <div className={s.broken}><FileWarning size={28} strokeWidth={1.4} aria-hidden /></div>
        ) : item.status === 'needsExtension' ? (
          <div className={s.broken}><FileImage size={28} strokeWidth={1.4} aria-hidden /></div>
        ) : (
          <Thumb item={item} decoding="async" />
        )}
        <button type="button" className={s.pick} tabIndex={-1} data-do="pick" aria-label={selected ? 'Unselect' : 'Select'}><Check size={16} strokeWidth={2.6} aria-hidden /></button>
        <button type="button" className={s.heart} tabIndex={-1} data-do="heart" aria-pressed={item.favourite} aria-label="Favourite"><Heart size={16} aria-hidden fill={item.favourite ? 'currentColor' : 'none'} /></button>
        {item.kind === 'video' && item.status === 'ok' && <span className={s.badge} aria-hidden><Play size={10} fill="currentColor" aria-hidden />{duration(item.durationMs ?? 0)}</span>}
        {item.status === 'cloud' && <span className={s.badge} aria-hidden><Cloud size={12} aria-hidden />Online</span>}
        {item.status === 'missing' && <span className={s.badge} aria-hidden><ImageOff size={12} aria-hidden />Missing</span>}
        {item.status === 'needsExtension' && <span className={s.badge} aria-hidden>{item.name.split('.').pop()?.toUpperCase()}</span>}
      </div>
      {/* The space keeps a badge and the caption apart when they are read as one text. */}{' '}
      {caption && <div className={s.caption}>{caption}</div>}
    </div>
  );
});
