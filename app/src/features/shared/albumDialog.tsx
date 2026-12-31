import { create } from 'zustand';
import { backend, type ItemId } from '@/backend';
import { count } from '@/lib/format';
import { PromptDialog, toast } from '@/ui';

/** The "New album" window can be opened from menus, the selection bar and the sidebar. */
export const useNewAlbum = create<{ items: ItemId[] | null; ask: (items: ItemId[]) => void; close: () => void }>((set) => ({
  items: null,
  ask: (items) => set({ items }),
  close: () => set({ items: null }),
}));

export function NewAlbumDialog() {
  const { items, close } = useNewAlbum();
  if (!items) return null;
  return (
    <PromptDialog
      open
      onClose={close}
      title="New album"
      text={items.length ? `${count(items.length, 'item')} will be added. Your files stay where they are.` : 'Albums group pictures without moving your files.'}
      label="Album name"
      confirm="Create"
      onSubmit={async (name) => {
        const album = await backend.call('albums.create', { name, itemIds: items });
        toast(items.length ? `${count(items.length, 'item')} added to ${album.name}.` : `${album.name} created.`);
      }}
    />
  );
}
