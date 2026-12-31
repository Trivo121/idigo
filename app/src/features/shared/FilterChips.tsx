import type { ReactNode } from 'react';
import type { ItemKind, View } from '@/backend';
import { shortDate } from '@/lib/format';
import { useApp } from '@/state';
import { Chip } from '@/ui';
import s from './grid.module.css';
import { useViewName } from './useViewName';

const KIND: Record<ItemKind, string> = { photo: 'Photos', screenshot: 'Screenshots', video: 'Videos' };

function dates(from: string | undefined, to: string | undefined) {
  if (from && to) return from === to ? shortDate(from) : `${shortDate(from)} – ${shortDate(to)}`;
  return from ? `From ${shortDate(from)}` : `Until ${shortDate(to!)}`;
}

/**
 * Everything that narrows the list right now, one chip each. Without them, pictures that are only
 * filtered out look lost. `searchedIn` is the album or folder that a search is limited to.
 */
export function FilterChips({ searchedIn, children }: { searchedIn?: View; children?: ReactNode }) {
  const { filter, changeFilter, searchAll, folders } = useApp();
  const { kinds = [], folderIds = [], from, to, favourite } = filter;
  const place = useViewName(searchedIn ?? { type: 'all' });
  const limited = searchedIn !== undefined && searchedIn.type !== 'all';
  if (!limited && !children && !Object.keys(filter).length) return null;
  return (
    <div className={s.chips} role="group" aria-label="Filters in use">
      {limited && <Chip removeLabel="Search all pictures" onRemove={searchAll}>In {place}</Chip>}
      {children}
      {kinds.map((k) => <Chip key={k} removeLabel={`Remove filter: ${KIND[k]}`} onRemove={() => changeFilter({ kinds: kinds.filter((x) => x !== k) })}>{KIND[k]}</Chip>)}
      {favourite && <Chip removeLabel="Remove filter: Favourites" onRemove={() => changeFilter({ favourite: undefined })}>Favourites</Chip>}
      {(from || to) && <Chip removeLabel={`Remove filter: ${dates(from, to)}`} onRemove={() => changeFilter({ from: undefined, to: undefined })}>{dates(from, to)}</Chip>}
      {folders.filter((f) => folderIds.includes(f.id)).map((f) => <Chip key={f.id} removeLabel={`Remove filter: ${f.name}`} onRemove={() => changeFilter({ folderIds: folderIds.filter((x) => x !== f.id) })}>{f.name}</Chip>)}
    </div>
  );
}
