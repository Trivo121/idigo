import { ArrowLeft, ArrowLeftToLine, ArrowRight, Ellipsis, Plus, SquareStack } from 'lucide-react';
import { useRef, useState, type PointerEvent } from 'react';
import type { AlbumId } from '@/backend';
import { useNewAlbum } from '@/features/shared/albumDialog';
import { Thumb } from '@/features/shared/Thumb';
import { count } from '@/lib/format';
import { moved } from '@/lib/results';
import { reorderAlbums, useApp } from '@/state';
import { Button, DropMenu, EmptyState, IconButton, RightClickMenu, type MenuEntry } from '@/ui';
import s from './albums.module.css';

export function AlbumsPage() {
  const { albums, go } = useApp();
  const create = () => useNewAlbum.getState().ask([]);
  const pressed = useRef<{ id: AlbumId; x: number; y: number } | null>(null);
  /** The new order while an album is dragged. */
  const [dragged, setDragged] = useState<{ id: AlbumId; order: AlbumId[] } | null>(null);
  const saved = albums.map((a) => a.id);
  const order = dragged?.order ?? saved;

  // Windows gives real file dragging to the shell, so moving an album is done with the pointer alone.
  const onPointerDown = (e: PointerEvent) => {
    const id = Number((e.target as HTMLElement).closest<HTMLElement>('[data-album]')?.dataset.album);
    if (id && e.button === 0 && e.pointerType === 'mouse' && !(e.target as HTMLElement).closest('[data-menu]')) pressed.current = { id, x: e.clientX, y: e.clientY };
  };
  const onPointerMove = (e: PointerEvent) => {
    const from = pressed.current;
    if (!from || (!dragged && Math.hypot(e.clientX - from.x, e.clientY - from.y) < 8)) return;
    if (!dragged) e.currentTarget.setPointerCapture(e.pointerId);
    const over = Number(document.elementFromPoint(e.clientX, e.clientY)?.closest<HTMLElement>('[data-album]')?.dataset.album);
    setDragged({ id: from.id, order: over ? moved(order, from.id, order.indexOf(over)) : order });
  };
  const onPointerUp = async () => {
    pressed.current = null;
    if (!dragged) return;
    if (dragged.order.join() !== saved.join()) await reorderAlbums(dragged.order);
    setDragged(null);
  };

  const menu = (id: AlbumId): MenuEntry[] => {
    const at = saved.indexOf(id);
    const move = (to: number) => void reorderAlbums(moved(saved, id, to));
    return [
      { label: 'Move to the front', icon: ArrowLeftToLine, disabled: at === 0, onSelect: () => move(0) },
      { label: 'Move earlier', icon: ArrowLeft, disabled: at === 0, onSelect: () => move(at - 1) },
      { label: 'Move later', icon: ArrowRight, disabled: at === saved.length - 1, onSelect: () => move(at + 1) },
    ];
  };

  return (
    <div className={s.page}>
      <div className={s.head}>
        <h1>Albums</h1>
        {albums.length > 0 && <Button icon={Plus} onClick={create}>New album</Button>}
      </div>
      {albums.length === 0 ? (
        <EmptyState icon={SquareStack} title="No albums yet" actions={<Button look="primary" icon={Plus} onClick={create}>New album</Button>}>Albums group pictures from any folder. Your files stay where they are.</EmptyState>
      ) : (
        <ul className={s.list} data-moving={dragged ? true : undefined} onPointerDown={onPointerDown} onPointerMove={onPointerMove} onPointerUp={() => void onPointerUp()} onPointerCancel={() => { pressed.current = null; setDragged(null); }}>
          {order.map((id) => {
            const a = albums.find((x) => x.id === id);
            return a && (
              <RightClickMenu key={id} entries={menu(id)}>
                <li data-album={id} data-dragged={dragged?.id === id || undefined}>
                  <button type="button" className={s.album} onClick={() => go({ name: 'items', view: { type: 'album', id } })}>
                    <div className={s.cover}>{a.cover ? <Thumb item={a.cover} className={s.picture} /> : <SquareStack size={32} strokeWidth={1.4} aria-hidden />}</div>
                    <strong>{a.name}</strong>
                    <small>{count(a.itemCount, 'item')}</small>
                  </button>
                  {albums.length > 1 && <div className={s.more} data-menu><DropMenu trigger={<IconButton icon={Ellipsis} look="plain" label={`Move ${a.name}`} />} entries={menu(id)} /></div>}
                </li>
              </RightClickMenu>
            );
          })}
        </ul>
      )}
    </div>
  );
}
