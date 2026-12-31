import type { View } from '@/backend';
import { useApp } from '@/state';

export function useViewName(view: View): string {
  const { albums, folders } = useApp();
  switch (view.type) {
    case 'all': return 'All pictures';
    case 'recent': return 'Recently added';
    case 'favourites': return 'Favourites';
    case 'screenshots': return 'Screenshots';
    case 'videos': return 'Videos';
    case 'album': return albums.find((a) => a.id === view.id)?.name ?? 'Album';
    case 'folder': return folders.find((f) => f.id === view.id)?.name ?? 'Folder';
  }
}
