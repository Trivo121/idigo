import { Clock, Ellipsis, FolderPlus, Heart, ImageOff, Images, MonitorSmartphone, Pencil, SquareStack, Trash2, Video, type LucideIcon } from 'lucide-react';
import { useEffect, useState } from 'react';
import { backend, type View } from '@/backend';
import { FilterChips } from '@/features/shared/FilterChips';
import { ItemGrid } from '@/features/shared/ItemGrid';
import { itemMenu } from '@/features/shared/itemMenu';
import { SelectionBar } from '@/features/shared/SelectionBar';
import { useViewName } from '@/features/shared/useViewName';
import { count } from '@/lib/format';
import { attempt, useApp, useSelection, useTimeline, useViewer } from '@/state';
import { Button, ConfirmDialog, DropMenu, EmptyState, IconButton, Note, PromptDialog, toast } from '@/ui';
import { FirstSearch } from './FirstSearch';
import s from './library.module.css';

const EMPTY: Record<Exclude<View['type'], 'all'>, { icon: LucideIcon; title: string; text: string }> = {
  recent: { icon: Clock, title: 'Nothing new', text: 'Pictures and videos that arrived in your folders in the last 30 days show up here.' },
  favourites: { icon: Heart, title: 'No favourites yet', text: 'Press F on a picture, or use the heart on it, to keep it here.' },
  screenshots: { icon: MonitorSmartphone, title: 'No screenshots found', text: 'Add the folder your screenshots are saved in, and they will show up here.' },
  videos: { icon: Video, title: 'No videos found', text: 'MP4 and MOV files in your folders show up here.' },
  album: { icon: SquareStack, title: 'This album is empty', text: 'Select pictures anywhere in your library, then choose Add to album.' },
  folder: { icon: Images, title: 'Nothing in this folder', text: 'New pictures show up here within a few seconds of being added.' },
};

export function LibraryPage({ view }: { view: View }) {
  const { filter, setFilter, albums, folders, index, go, settings } = useApp();
  // New pictures span a few weeks at most, so months would say nothing.
  const source = useTimeline({ view, ...filter }, view.type === 'recent' ? 'day' : settings.groupBy);
  const choosing = useSelection((x) => x.ids.size > 0);
  const [dialog, setDialog] = useState<'rename' | 'delete' | null>(null);
  const album = view.type === 'album' ? albums.find((a) => a.id === view.id) : undefined;
  const folder = view.type === 'folder' ? folders.find((f) => f.id === view.id) : undefined;
  const title = useViewName(view);
  const key = JSON.stringify([view, filter]);

  useEffect(() => useSelection.getState().clear(), [key]);

  const addFolder = async () => {
    const path = await attempt(() => backend.call('folders.pick', {}));
    if (path) await attempt(() => backend.call('folders.add', { paths: [path] }));
  };

  const empty = () => {
    if (Object.keys(filter).length)
      return <EmptyState icon={ImageOff} title="Nothing matches these filters" actions={<Button onClick={() => setFilter({})}>Clear filters</Button>}>Try a wider date range, or fewer types.</EmptyState>;
    if (!folders.length)
      return <EmptyState icon={FolderPlus} title="Choose a folder to start" actions={<Button look="primary" icon={FolderPlus} onClick={() => void addFolder()}>Add a folder</Button>}>Pictures stay where they are. Nothing is changed or uploaded.</EmptyState>;
    if (view.type === 'all')
      return index.state === 'scanning' ? (
        <EmptyState icon={Images} title="Finding your pictures…">They appear here as soon as they are found.</EmptyState>
      ) : (
        <EmptyState icon={ImageOff} title="No pictures found" actions={<Button look="primary" icon={FolderPlus} onClick={() => void addFolder()}>Add another folder</Button>}>The folders you chose have no pictures or videos in them.</EmptyState>
      );
    const e = EMPTY[view.type];
    return <EmptyState icon={e.icon} title={e.title}>{e.text}</EmptyState>;
  };

  return (
    <div className={s.body}>
      <div className={s.head}>
        {choosing ? (
          <SelectionBar view={view} />
        ) : (
          <>
            <h1>{title}</h1>
            {source.state === 'ready' && <span>{count(source.total, 'item')}</span>}
            {album && (
              <DropMenu
                align="start"
                trigger={<IconButton icon={Ellipsis} label="Album options" />}
                entries={[
                  { label: 'Rename', icon: Pencil, onSelect: () => setDialog('rename') },
                  { label: 'Delete album', icon: Trash2, danger: true, onSelect: () => setDialog('delete') },
                ]}
              />
            )}
          </>
        )}
      </div>
      <FilterChips />
      {view.type === 'all' && !choosing && <div className={s.notes}><FirstSearch /></div>}
      {folder?.status === 'unavailable' && (
        <div className={s.notes}><Note tone="warning">This folder can’t be reached. It was last seen at {folder.path}. Connect the drive to open its pictures.</Note></div>
      )}
      {source.state === 'failed' ? (
        <EmptyState icon={ImageOff} title="Couldn’t load your pictures" actions={<Button look="primary" onClick={() => void source.reload()}>Try again</Button>}>{source.failure}</EmptyState>
      ) : source.state === 'ready' && source.total === 0 ? (
        empty()
      ) : (
        <ItemGrid key={key} source={source} label={title} headings menu={(ids, item) => itemMenu(ids, item, { view, onOpen: () => useViewer.getState().show(source, source.positionOf(item.id, 0)) })} />
      )}
      {album && dialog === 'rename' && (
        <PromptDialog open onClose={() => setDialog(null)} title="Rename album" label="Album name" initial={album.name} confirm="Rename" onSubmit={async (name) => { await backend.call('albums.rename', { id: album.id, name }); }} />
      )}
      {album && (
        <ConfirmDialog
          open={dialog === 'delete'}
          onClose={() => setDialog(null)}
          title={`Delete “${album.name}”?`}
          text="Only the album is deleted. The pictures in it stay in your library and on your PC."
          confirm="Delete album"
          danger
          onConfirm={() => void attempt(() => backend.call('albums.delete', { id: album.id })).then((ok) => { if (ok !== undefined) { toast(`${album.name} deleted. Its pictures were kept.`); go({ name: 'albums' }); } })}
        />
      )}
    </div>
  );
}
