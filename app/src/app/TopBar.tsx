import { ListFilter, SlidersHorizontal } from 'lucide-react';
import type { RefObject } from 'react';
import type { ItemKind } from '@/backend';
import { GROUP_BY } from '@/features/shared/groupBy';
import { useApp } from '@/state';
import { Button, Checkbox, IconButton, Popover, Segments } from '@/ui';
import s from './app.module.css';
import { SearchBox } from './SearchBox';

const KINDS: { value: ItemKind; label: string }[] = [
  { value: 'photo', label: 'Photos' },
  { value: 'screenshot', label: 'Screenshots' },
  { value: 'video', label: 'Videos' },
];

const toggled = <T,>(list: T[] | undefined, value: T, on: boolean) => {
  const next = (list ?? []).filter((x) => x !== value);
  return on ? [...next, value] : next;
};

function Filters() {
  const { filter, setFilter, changeFilter: change, folders } = useApp();
  const active = Object.keys(filter).length > 0;
  return (
    <Popover label="Filters" trigger={<Button icon={ListFilter}>Filter{active && <span className={s.dot} role="img" aria-label="Filters are on" />}</Button>}>
      <div className={s.stack}>
        <fieldset style={{ border: 0, padding: 0, margin: 0 }}>
          <legend style={{ fontWeight: 600, padding: 0 }}>Type</legend>
          {KINDS.map((k) => <Checkbox key={k.value} checked={filter.kinds?.includes(k.value) ?? false} onChange={(on) => change({ kinds: toggled(filter.kinds, k.value, on) })}>{k.label}</Checkbox>)}
          <Checkbox checked={filter.favourite ?? false} onChange={(on) => change({ favourite: on })}>Favourites only</Checkbox>
        </fieldset>
        <div>
          <h3>Date</h3>
          <div className={s.dates}>
            <label>From<input type="date" value={filter.from ?? ''} max={filter.to} onChange={(e) => change({ from: e.target.value })} /></label>
            <label>To<input type="date" value={filter.to ?? ''} min={filter.from} onChange={(e) => change({ to: e.target.value })} /></label>
          </div>
        </div>
        {folders.length > 1 && (
          <fieldset style={{ border: 0, padding: 0, margin: 0 }}>
            <legend style={{ fontWeight: 600, padding: 0 }}>Folder</legend>
            {folders.filter((f) => f.enabled).map((f) => <Checkbox key={f.id} checked={filter.folderIds?.includes(f.id) ?? false} onChange={(on) => change({ folderIds: toggled(filter.folderIds, f.id, on) })}>{f.name}</Checkbox>)}
          </fieldset>
        )}
        <Button disabled={!active} onClick={() => setFilter({})}>Clear filters</Button>
      </div>
    </Popover>
  );
}

export function TopBar({ searchRef, filters }: { searchRef: RefObject<HTMLInputElement | null>; filters: boolean }) {
  const { settings, changeSettings } = useApp();
  return (
    <header className={s.top}>
      <SearchBox inputRef={searchRef} />
      <div className={s.push} />
      {filters && <Filters />}
      <Popover label="View options" trigger={<IconButton look="plain" icon={SlidersHorizontal} label="View options" />}>
        <div className={s.stack}>
          <div>
            <h3>Picture size</h3>
            <Segments label="Picture size" value={settings.tileSize} onChange={(tileSize) => void changeSettings({ tileSize })} options={[{ value: 'small', label: 'Small' }, { value: 'medium', label: 'Medium' }, { value: 'large', label: 'Large' }]} />
          </div>
          <div>
            <h3>Shape</h3>
            <Segments label="Shape" value={settings.tileFit} onChange={(tileFit) => void changeSettings({ tileFit })} options={[{ value: 'fill', label: 'Fill square' }, { value: 'whole', label: 'Whole picture' }]} />
          </div>
          <div>
            <h3>Group by</h3>
            <Segments label="Group by" value={settings.groupBy} onChange={(groupBy) => void changeSettings({ groupBy })} options={GROUP_BY} />
          </div>
        </div>
      </Popover>
    </header>
  );
}
