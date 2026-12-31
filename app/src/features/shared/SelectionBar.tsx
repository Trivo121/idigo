import { Copy, FolderPlus, Heart, ImageMinus, Trash2, X } from 'lucide-react';
import type { View } from '@/backend';
import { count } from '@/lib/format';
import { copyItems, deleteItems, removeFromAlbum, setFavourite, useApp, useSelection } from '@/state';
import { Button, DropMenu, IconButton } from '@/ui';
import s from './grid.module.css';
import { albumEntries } from './itemMenu';

/** Takes the place of the page title while something is selected. */
export function SelectionBar({ view }: { view?: View }) {
  const ids = [...useSelection((x) => x.ids)];
  const clear = useSelection((x) => x.clear);
  useApp((a) => a.albums);
  return (
    <div className={s.bar} role="toolbar" aria-label="Selected items">
      <IconButton icon={X} label="Clear selection" keys="Esc" onClick={clear} />
      <strong aria-live="polite">{count(ids.length, 'item')} selected</strong>
      <Button look="quiet" icon={Heart} onClick={() => void setFavourite(ids, true)}>Favourite</Button>
      <DropMenu align="start" trigger={<Button look="quiet" icon={FolderPlus}>Add to album</Button>} entries={albumEntries(ids)} />
      <Button look="quiet" icon={Copy} onClick={() => void copyItems(ids)}>Copy</Button>
      {view?.type === 'album' && <Button look="quiet" icon={ImageMinus} onClick={() => void removeFromAlbum(view.id, ids)}>Remove from album</Button>}
      <Button look="danger" icon={Trash2} style={{ border: 0, background: 'none' }} onClick={() => void deleteItems(ids)}>Delete</Button>
    </div>
  );
}
