import { Clock, Folder, FolderX, Heart, Images, MonitorSmartphone, Plus, Settings, SquareStack, Trash2, Video, type LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { backend, type View } from '@/backend';
import { APP_NAME } from '@/brand';
import { useNewAlbum } from '@/features/shared/albumDialog';
import { Thumb } from '@/features/shared/Thumb';
import { number } from '@/lib/format';
import { attempt, useApp, type Page } from '@/state';
import { IconButton } from '@/ui';
import s from './app.module.css';
import { IndexStatus } from './IndexStatus';
import { Logo } from './Logo';

const same = (a: Page, b: Page) =>
  a.name === b.name && (a.name !== 'items' || b.name !== 'items' || JSON.stringify(a.view) === JSON.stringify(b.view));

function Link({ to, icon: Icon, picture, children, total }: { to: Page; icon: LucideIcon; picture?: ReactNode; children: string; total?: number }) {
  const { page, search, go } = useApp();
  const here = same(page, to) && !search.trim();
  return (
    <li>
      <button type="button" className={s.link} title={children} aria-current={here ? 'page' : undefined} onClick={() => go(to)}>
        {picture ?? <Icon size={18} aria-hidden />}
        <span>{children}</span>
        {total !== undefined && total > 0 && <small>{number(total)}</small>}
      </button>
    </li>
  );
}

const items = (view: View): Page => ({ name: 'items', view });

export function Sidebar() {
  const { albums, folders, trashCount } = useApp();
  const addFolder = async () => {
    const path = await attempt(() => backend.call('folders.pick', {}));
    if (path) await attempt(() => backend.call('folders.add', { paths: [path] }));
  };
  return (
    <nav className={s.sidebar} aria-label="Library">
      <div className={s.brand}><Logo /><span>{APP_NAME}</span></div>
      <div className={s.lists}>
        <ul>
          <Link to={items({ type: 'all' })} icon={Images}>All pictures</Link>
          <Link to={items({ type: 'recent' })} icon={Clock}>Recently added</Link>
          <Link to={items({ type: 'favourites' })} icon={Heart}>Favourites</Link>
          <Link to={items({ type: 'screenshots' })} icon={MonitorSmartphone}>Screenshots</Link>
          <Link to={items({ type: 'videos' })} icon={Video}>Videos</Link>
        </ul>
        <div className={s.group}>
          <div className={s.groupTitle}>
            <h2>Albums</h2>
            <IconButton icon={Plus} label="New album" onClick={() => useNewAlbum.getState().ask([])} />
          </div>
          <ul>
            <Link to={{ name: 'albums' }} icon={SquareStack}>All albums</Link>
            {albums.slice(0, 8).map((a) => (
              <Link key={a.id} to={items({ type: 'album', id: a.id })} icon={SquareStack} total={a.itemCount} picture={a.cover && <Thumb item={a.cover} className={s.cover} />}>{a.name}</Link>
            ))}
          </ul>
        </div>
        <div className={s.group}>
          <div className={s.groupTitle}>
            <h2>Folders</h2>
            <IconButton icon={Plus} label="Add a folder" onClick={() => void addFolder()} />
          </div>
          <ul>
            {folders.filter((f) => f.enabled).map((f) => (
              <Link key={f.id} to={items({ type: 'folder', id: f.id })} icon={f.status === 'unavailable' ? FolderX : Folder} total={f.itemCount}>{f.name}</Link>
            ))}
          </ul>
          {!folders.length && <p className={s.hint}>No folders yet</p>}
        </div>
      </div>
      <div className={s.foot}>
        <IndexStatus />
        <ul>
          <Link to={{ name: 'trash' }} icon={Trash2} total={trashCount}>Recently Deleted</Link>
          <Link to={{ name: 'settings', section: 'folders' }} icon={Settings}>Settings</Link>
        </ul>
      </div>
    </nav>
  );
}
