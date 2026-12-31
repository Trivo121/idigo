import { CircleAlert } from 'lucide-react';
import { useEffect, useRef } from 'react';
import { flushSync } from 'react-dom';
import { backend } from '@/backend';
import { AlbumsPage } from '@/features/albums/AlbumsPage';
import { LibraryPage } from '@/features/library/LibraryPage';
import { SearchPage } from '@/features/search/SearchPage';
import { SettingsPage } from '@/features/settings/SettingsPage';
import { SetupPage } from '@/features/setup/SetupPage';
import { NewAlbumDialog } from '@/features/shared/albumDialog';
import { TrashPage } from '@/features/trash/TrashPage';
import { Viewer } from '@/features/viewer/Viewer';
import { ListSource, useApp, useSelection, useViewer } from '@/state';
import { Button, EmptyState, Note, Toasts } from '@/ui';
import s from './app.module.css';
import { Shortcuts } from './Shortcuts';
import { Sidebar } from './Sidebar';
import { TopBar } from './TopBar';

/** Opens one item by its id, for example from quick search. */
async function showItem(id: number) {
  const item = await backend.call('items.get', { id }).catch(() => undefined);
  if (!item) return;
  const source = new ListSource();
  source.replace([item]);
  useViewer.getState().show(source, 0);
}

function Main() {
  const { page, search, engineRunning, shortcuts } = useApp();
  const searchRef = useRef<HTMLInputElement>(null);

  useEffect(
    () =>
      backend.on('main.show', ({ itemId, search: text }) => {
        if (text !== undefined) {
          // Quick search looks everywhere, so this must not stay inside an album or a filter.
          useApp.getState().go({ name: 'items', view: { type: 'all' } });
          useApp.getState().setSearch(text);
        }
        if (itemId !== undefined) void showItem(itemId);
      }),
    [],
  );

  useEffect(() => {
    const onKeyDown = (e: globalThis.KeyboardEvent) => {
      if (e.defaultPrevented || document.querySelector('[role="dialog"], [role="menu"]')) return;
      const typing = (e.target as HTMLElement).closest('input, textarea, select');
      if ((e.ctrlKey && e.key.toLowerCase() === 'f') || (e.key === '/' && !typing)) {
        // Settings has no search box.
        if (!searchRef.current) flushSync(() => useApp.getState().go({ name: 'items', view: { type: 'all' } }));
        searchRef.current?.focus();
        searchRef.current?.select();
      } else if (e.key === '?' && !typing) useApp.setState({ shortcuts: true });
      else if (e.key === 'Escape') {
        if (useSelection.getState().ids.size) useSelection.getState().clear();
        else if (useApp.getState().search) useApp.getState().setSearch('');
        else return;
      } else if (e.key === 'ArrowDown' && e.target === searchRef.current) document.querySelector<HTMLElement>('[role="gridcell"][tabindex="0"]')?.focus();
      else return;
      e.preventDefault();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  const pictures = page.name === 'items' || page.name === 'albums' || page.name === 'trash';
  return (
    <div className={s.shell}>
      <Sidebar />
      <main className={s.main}>
        {pictures && <TopBar searchRef={searchRef} filters={page.name === 'items' || search.trim() !== ''} />}
        {!engineRunning && <div style={{ padding: '0 24px 8px' }}><Note tone="danger" action={<Button onClick={() => void useApp.getState().start()}>Try again</Button>}>The search engine stopped and couldn’t restart. Your pictures are safe.</Note></div>}
        {search.trim() ? <SearchPage /> : page.name === 'items' ? <LibraryPage view={page.view} /> : page.name === 'albums' ? <AlbumsPage /> : page.name === 'trash' ? <TrashPage /> : <SettingsPage section={page.section} />}
      </main>
      <Viewer />
      <NewAlbumDialog />
      <Shortcuts open={shortcuts} onClose={() => useApp.setState({ shortcuts: false })} />
    </div>
  );
}

export function App() {
  const { status, failure, start, settings } = useApp();
  useEffect(() => void start(), [start]);
  useEffect(() => {
    if (settings.theme === 'system') delete document.documentElement.dataset.theme;
    else document.documentElement.dataset.theme = settings.theme;
  }, [settings.theme]);
  return (
    <>
      {status === 'loading' && <main className={s.centre} aria-busy="true"><p className={s.loading}>Opening your library…</p></main>}
      {status === 'failed' && <main className={s.centre}><EmptyState icon={CircleAlert} title="Couldn’t open your library" actions={<Button look="primary" onClick={() => void start()}>Try again</Button>}>{failure}</EmptyState></main>}
      {status === 'setup' && <SetupPage />}
      {status === 'ready' && <Main />}
      <Toasts />
    </>
  );
}
