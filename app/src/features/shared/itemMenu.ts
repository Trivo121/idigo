import { AppWindow, Copy, FolderOpen, FolderPlus, Heart, HeartOff, ImageMinus, ImageUp, Maximize2, Plus, TextSelect, Trash2 } from 'lucide-react';
import type { ItemId, ItemSummary, View } from '@/backend';
import { addToAlbum, copyItems, copyPicture, copyText, deleteItems, openFile, removeFromAlbum, revealFile, setAlbumCover, setFavourite, useApp } from '@/state';
import type { MenuEntry } from '@/ui';
import { useNewAlbum } from './albumDialog';

/** The "Add to album" list, used by menus and the selection bar. */
export function albumEntries(ids: ItemId[]): MenuEntry[] {
  const { albums } = useApp.getState();
  return [
    ...albums.map((a): MenuEntry => ({ label: a.name, onSelect: () => void addToAlbum(a, ids) })),
    ...(albums.length ? (['line'] as const) : []),
    { label: 'New album…', icon: Plus, onSelect: () => useNewAlbum.getState().ask(ids) },
  ];
}

export function itemMenu(ids: ItemId[], item: ItemSummary, options: { view?: View; onOpen?: () => void } = {}): MenuEntry[] {
  const one = ids.length === 1;
  const usable = item.status === 'ok';
  const { view, onOpen } = options;
  return [
    ...(one
      ? ([
          ...(onOpen ? [{ label: 'Open', icon: Maximize2, keys: 'Enter', onSelect: onOpen }] : []),
          { label: item.kind === 'video' ? 'Copy video' : 'Copy picture', icon: Copy, keys: 'Ctrl+C', disabled: !usable, onSelect: () => void copyPicture(item) },
          ...(item.kind === 'video' ? [] : [{ label: 'Copy text', icon: TextSelect, keys: 'Ctrl+Shift+T', onSelect: () => void copyText(item.id) }]),
          'line',
        ] satisfies MenuEntry[])
      : ([{ label: `Copy ${ids.length} items`, icon: Copy, keys: 'Ctrl+C', onSelect: () => void copyItems(ids) }, 'line'] satisfies MenuEntry[])),
    item.favourite
      ? { label: 'Remove from Favourites', icon: HeartOff, keys: 'F', onSelect: () => void setFavourite(ids, false) }
      : { label: 'Add to Favourites', icon: Heart, keys: 'F', onSelect: () => void setFavourite(ids, true) },
    { label: 'Add to album', icon: FolderPlus, items: albumEntries(ids) },
    ...(view?.type === 'album' && one ? ([{ label: 'Use as album cover', icon: ImageUp, onSelect: () => void setAlbumCover(view.id, item.id) }] satisfies MenuEntry[]) : []),
    ...(view?.type === 'album' ? ([{ label: 'Remove from this album', icon: ImageMinus, onSelect: () => void removeFromAlbum(view.id, ids) }] satisfies MenuEntry[]) : []),
    ...(one
      ? ([
          'line',
          { label: 'Show in folder', icon: FolderOpen, disabled: item.status === 'missing', onSelect: () => revealFile(item.id) },
          { label: 'Open in default app', icon: AppWindow, disabled: !usable, onSelect: () => openFile(item.id) },
        ] satisfies MenuEntry[])
      : []),
    'line',
    { label: one ? 'Delete' : `Delete ${ids.length} items`, icon: Trash2, keys: 'Delete', danger: true, onSelect: () => void deleteItems(ids) },
  ];
}
