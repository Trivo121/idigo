import { Ban, Ellipsis, FolderPlus, FolderX, Keyboard, RefreshCw } from 'lucide-react';
import { useEffect, useState, type KeyboardEvent, type ReactNode } from 'react';
import { backend, type Folder, type SkippedFile, type StorageUse } from '@/backend';
import { APP_NAME } from '@/brand';
import { GROUP_BY } from '@/features/shared/groupBy';
import { HotkeyField } from '@/features/shared/HotkeyField';
import { ModelDownload } from '@/features/shared/ModelDownload';
import { count, fileSize, shortDate, time } from '@/lib/format';
import { attempt, useApp, type SettingsSection } from '@/state';
import { Button, ConfirmDialog, Dialog, DropMenu, EmptyState, IconButton, Segments, Switch, toast } from '@/ui';
import s from './settings.module.css';

const SECTIONS: { id: SettingsSection; label: string }[] = [
  { id: 'folders', label: 'Folders' },
  { id: 'indexing', label: 'Indexing' },
  { id: 'search', label: 'Search' },
  { id: 'quick', label: 'Quick search' },
  { id: 'look', label: 'Appearance' },
  { id: 'skipped', label: 'Skipped files' },
  { id: 'storage', label: 'Storage and privacy' },
  { id: 'help', label: 'Help' },
];

function Row({ title, text, warning, children }: { title: string; text?: ReactNode; warning?: boolean; children?: ReactNode }) {
  return (
    <div className={s.row}>
      <div><strong>{title}</strong>{text && <p data-tone={warning ? 'warning' : undefined}>{text}</p>}</div>
      {children && <div>{children}</div>}
    </div>
  );
}

function FoldersSection() {
  const folders = useApp((a) => a.folders);
  const [removing, setRemoving] = useState<Folder | null>(null);
  const add = async () => {
    const path = await attempt(() => backend.call('folders.pick', {}));
    if (path) await attempt(() => backend.call('folders.add', { paths: [path] }));
  };
  const exclude = async (f: Folder) => {
    const path = await attempt(() => backend.call('folders.pick', {}));
    if (!path) return;
    if (!path.toLowerCase().startsWith(`${f.path.toLowerCase()}\\`)) return toast(`Choose a folder inside ${f.name}.`);
    await attempt(() => backend.call('folders.update', { id: f.id, excluded: [...new Set([...f.excluded, path])] }));
  };
  return (
    <>
      <h2>Folders</h2>
      <p className={s.lead}>Pictures in these folders, and in folders inside them, can be searched. Files stay where they are, and only move when you delete them.</p>
      {folders.length > 0 && (
        <div className={s.rows}>
          {folders.map((f) => (
              <Row
                key={f.id}
                title={f.name}
                warning={f.status === 'unavailable'}
                text={f.status === 'unavailable' ? `Can’t be reached. Last seen at ${f.path}` : <>{f.path}<br />{count(f.itemCount, 'item')}{f.lastScan ? `, checked ${shortDate(f.lastScan)} at ${time(f.lastScan)}` : ''}</>}
              >
                <Switch label={`Search ${f.name}`} checked={f.enabled} onChange={(enabled) => void attempt(() => backend.call('folders.update', { id: f.id, enabled }))} />
                <DropMenu
                  trigger={<IconButton icon={Ellipsis} label={`Options for ${f.name}`} />}
                  entries={[
                    { label: 'Leave out a folder inside…', icon: Ban, onSelect: () => void exclude(f) },
                    ...f.excluded.map((path) => ({ label: `Include ${path.split('\\').pop()} again`, icon: RefreshCw, onSelect: () => void attempt(() => backend.call('folders.update', { id: f.id, excluded: f.excluded.filter((x) => x !== path) })) })),
                    'line',
                    { label: 'Remove from library', icon: FolderX, danger: true, onSelect: () => setRemoving(f) },
                  ]}
                />
              </Row>
          ))}
        </div>
      )}
      <div><Button icon={FolderPlus} onClick={() => void add()}>Add a folder</Button></div>
      <ConfirmDialog
        open={removing !== null}
        onClose={() => setRemoving(null)}
        title={`Remove ${removing?.name}?`}
        text={`Its pictures leave your library and albums, but the files stay on your PC. Adding the folder again brings the pictures back, though not their album places.`}
        confirm="Remove"
        danger
        onConfirm={() => removing && void attempt(() => backend.call('folders.remove', { id: removing.id }))}
      />
    </>
  );
}

function IndexingSection() {
  const { settings, changeSettings, index } = useApp();
  const paused = index.state === 'paused' && index.pausedBy === 'user';
  return (
    <>
      <h2>Indexing</h2>
      <p className={s.lead}>Indexing reads your pictures so they can be searched. It runs in the background and gives way to your other apps.</p>
      <div className={s.rows}>
        <Row title="Speed" text={{ quiet: 'Uses very little power. Best for older laptops.', normal: 'A balance of speed and quiet.', fast: 'Works faster while plugged in and idle. Fans may be louder.' }[settings.indexSpeed]}>
          <Segments label="Indexing speed" value={settings.indexSpeed} onChange={(indexSpeed) => void changeSettings({ indexSpeed })} options={[{ value: 'quiet', label: 'Quiet' }, { value: 'normal', label: 'Normal' }, { value: 'fast', label: 'Fast' }]} />
        </Row>
        <Row title="Index on battery" text="When off, indexing waits until the laptop is plugged in.">
          <Switch label="Index on battery" checked={settings.indexOnBattery} onChange={(indexOnBattery) => void changeSettings({ indexOnBattery })} />
        </Row>
        <Row title="Pause indexing" text="Searching and browsing keep working.">
          <Switch label="Pause indexing" checked={paused} onChange={(value) => void attempt(() => backend.call('index.setPaused', { paused: value }))} />
        </Row>
      </div>
    </>
  );
}

function SearchSection() {
  const { settings, changeSettings, model } = useApp();
  return (
    <>
      <h2>Search</h2>
      <div className={s.rows}>
        <Row title="Search words in pictures" text="Reads English text in screenshots and photos."><span className={s.value}>Always on</span></Row>
        <Row title="Search by description" text="Finds pictures by what they show, such as “dog on the beach”. Turning it off saves power on slow PCs.">
          <Switch label="Search by description" checked={settings.pictureSearch} onChange={(pictureSearch) => void changeSettings({ pictureSearch })} />
        </Row>
      </div>
      <h2>Search model</h2>
      <p className={s.lead}>Needed for search by description. It runs on this PC and works offline.</p>
      <ModelDownload className={s.download} />
      {model.state === 'ready' && <div><Button look="danger" onClick={() => void attempt(() => backend.call('model.remove', {}))}>Remove model</Button></div>}
    </>
  );
}

function QuickSection() {
  const { settings, changeSettings } = useApp();
  return (
    <>
      <h2>Quick search</h2>
      <p className={s.lead}>A small search box that opens over any app. Copy a result, or drag it into what you are working on.</p>
      <div className={s.rows}>
        <Row title="Keys" text="Press the button, then the new keys."><HotkeyField /></Row>
        <Row title="Start with Windows" text={`Runs ${APP_NAME} in the background, so the keys always work.`}>
          <Switch label="Start with Windows" checked={settings.startWithWindows} onChange={(startWithWindows) => void changeSettings({ startWithWindows })} />
        </Row>
      </div>
    </>
  );
}

function LookSection() {
  const { settings, changeSettings } = useApp();
  return (
    <>
      <h2>Appearance</h2>
      <div className={s.rows}>
        <Row title="Theme"><Segments label="Theme" value={settings.theme} onChange={(theme) => void changeSettings({ theme })} options={[{ value: 'system', label: 'Same as Windows' }, { value: 'light', label: 'Light' }, { value: 'dark', label: 'Dark' }]} /></Row>
        <Row title="Picture size"><Segments label="Picture size" value={settings.tileSize} onChange={(tileSize) => void changeSettings({ tileSize })} options={[{ value: 'small', label: 'Small' }, { value: 'medium', label: 'Medium' }, { value: 'large', label: 'Large' }]} /></Row>
        <Row title="Shape"><Segments label="Shape" value={settings.tileFit} onChange={(tileFit) => void changeSettings({ tileFit })} options={[{ value: 'fill', label: 'Fill square' }, { value: 'whole', label: 'Whole picture' }]} /></Row>
        <Row title="Group by"><Segments label="Group by" value={settings.groupBy} onChange={(groupBy) => void changeSettings({ groupBy })} options={GROUP_BY} /></Row>
      </div>
    </>
  );
}

const STAGE = { read: 'Couldn’t be opened', thumbnail: 'Couldn’t make a preview', picture: 'Couldn’t be prepared for description search', text: 'Couldn’t read its text' };

function SkippedSection() {
  const [files, setFiles] = useState<SkippedFile[] | null>(null);
  useEffect(() => void attempt(() => backend.call('index.listSkipped', {})).then((list) => list && setFiles(list)), []);
  const retry = async () => {
    if ((await attempt(() => backend.call('index.retrySkipped', {}))) !== undefined) toast('Trying these files again in the background.');
  };
  return (
    <>
      <h2>Skipped files</h2>
      {files?.length === 0 ? (
        <EmptyState icon={RefreshCw} title="No skipped files">Every file in your folders could be read.</EmptyState>
      ) : (
        files && (
          <>
            <p className={s.lead}>Each of these files failed three times, so it is left alone. The files themselves weren’t changed.</p>
            <div><Button icon={RefreshCw} onClick={() => void retry()}>Try all again</Button></div>
            <div className={s.rows}>
              {files.map((f) => (
                <Row key={f.id} title={f.path.split('\\').pop()!} text={<>{STAGE[f.stage]}. {f.message}<br />{f.path}</>}>
                  <Button look="quiet" onClick={() => void attempt(() => backend.call('items.reveal', { id: f.id }))}>Show in folder</Button>
                </Row>
              ))}
            </div>
          </>
        )
      )}
    </>
  );
}

function DeleteAllDialog({ held, onClose }: { held: number; onClose: () => void }) {
  const [heldFiles, setHeldFiles] = useState<'restore' | 'recycle'>('restore');
  const confirm = async () => {
    const ok = await attempt(() => backend.call('app.deleteAllData', { heldFiles }));
    onClose();
    if (ok !== undefined) await useApp.getState().start();
  };
  return (
    <Dialog
      open
      onClose={onClose}
      title={`Delete all ${APP_NAME} data?`}
      text="This deletes the index, previews, search model, albums, favourites and settings. Your pictures stay where they are."
      actions={<><Button onClick={onClose}>Cancel</Button><Button look="danger" onClick={() => void confirm()}>Delete all data</Button></>}
    >
      {held > 0 && (
        <fieldset style={{ border: 0, margin: 0, padding: 0 }}>
          <legend>{count(held, 'picture')} in Recently Deleted. What should happen to {held === 1 ? 'it' : 'them'}?</legend>
          <label className={s.radio}><input type="radio" name="held" checked={heldFiles === 'restore'} onChange={() => setHeldFiles('restore')} /><span>Put back in the original folders</span></label>
          <label className={s.radio}><input type="radio" name="held" checked={heldFiles === 'recycle'} onChange={() => setHeldFiles('recycle')} /><span>Send to the Windows Recycle Bin</span></label>
        </fieldset>
      )}
    </Dialog>
  );
}

function StorageSection() {
  const version = useApp((a) => a.version);
  const [use, setUse] = useState<StorageUse | null>(null);
  const [dialog, setDialog] = useState<'reset' | 'delete' | null>(null);
  useEffect(() => void attempt(() => backend.call('storage.get', {})).then((u) => u && setUse(u)), []);
  return (
    <>
      <h2>Storage and privacy</h2>
      <p className={s.lead}>Your pictures, their text and your searches never leave this PC. The index holds text from your pictures in your Windows user folder. It is not separately encrypted.</p>
      {use && (
        <div className={s.rows}>
          <Row title="Previews"><span className={s.value}>{fileSize(use.thumbnailsBytes)}</span></Row>
          <Row title="Search index"><span className={s.value}>{fileSize(use.indexBytes)}</span></Row>
          <Row title="Search model"><span className={s.value}>{use.modelBytes ? fileSize(use.modelBytes) : 'Not installed'}</span></Row>
          <Row title="Recently Deleted" text={count(use.deletedItemsCount, 'item')}><span className={s.value}>{fileSize(use.deletedItemsBytes)}</span></Row>
        </div>
      )}
      <div className={s.rows}>
        <Row title="Reset the index" text="Reads every picture again. Albums and favourites are kept."><Button onClick={() => setDialog('reset')}>Reset</Button></Row>
        <Row title={`Delete all ${APP_NAME} data`} text="Your pictures are not deleted."><Button look="danger" onClick={() => setDialog('delete')}>Delete all data</Button></Row>
      </div>
      <h3>When {APP_NAME} uses the internet</h3>
      <div className={s.rows}>
        <Row title="Search model" text="Downloaded once, when you choose to. It then works without the internet." />
        <Row title="Files that are only online" text="Windows downloads one when you choose Download and open. Nothing else downloads them." />
        <Row title="Links and Microsoft Store" text="They open in your browser or the Store when you click them." />
      </div>
      <p className={s.lead}>That is all. Nothing about you or your pictures is sent anywhere.</p>
      <p className={s.lead}>{APP_NAME} {version}</p>
      <ConfirmDialog open={dialog === 'reset'} onClose={() => setDialog(null)} title="Reset the index?" text="Search will miss pictures until they have been read again. On a large library that can take several hours." confirm="Reset index" onConfirm={() => void attempt(() => backend.call('index.reset', {}))} />
      {dialog === 'delete' && <DeleteAllDialog held={use?.deletedItemsCount ?? 0} onClose={() => setDialog(null)} />}
    </>
  );
}

function HelpSection() {
  const { settings, model } = useApp();
  return (
    <>
      <h2>Help</h2>
      <h3>Ways to search</h3>
      <div className={s.rows}>
        <Row title="Words in a picture" text="Finds pictures that have all of these words in them, in any order."><kbd>wifi password</kbd></Row>
        <Row title="Exact words" text="Quotes keep the words together."><kbd>“exam timetable”</kbd></Row>
        <Row title="What a picture shows" text={model.state === 'ready' ? 'Describe it in a few words.' : 'Describe it in a few words. This needs the search model, under Search.'}><kbd>dog on a beach</kbd></Row>
        <Row title="When it was taken" text="Add a month, a year, or words such as yesterday and last week."><kbd>receipt march 2026</kbd></Row>
        <Row title="What kind it is" text="Add photos, screenshots, videos or favourites."><kbd>screenshots wifi</kbd></Row>
        <Row title="In one album or folder" text="Open the album or folder first, then search." />
        {settings.hotkey && <Row title="From any other app" text="Opens a small search window over your work."><kbd>{settings.hotkey}</kbd></Row>}
      </div>
      <h3>If a picture doesn’t turn up</h3>
      <div className={s.rows}>
        <Row title="It may not have been read yet" text="The bottom left corner shows how many pictures are ready to search." />
        <Row title="It may be in another folder" text="Only the folders under Settings, Folders are searched." />
        <Row title="Its file may be damaged" text="Look under Skipped files." />
      </div>
      <div><Button icon={Keyboard} onClick={() => useApp.setState({ shortcuts: true })}>Keyboard shortcuts</Button></div>
    </>
  );
}

const BODY: Record<SettingsSection, () => ReactNode> = { folders: FoldersSection, indexing: IndexingSection, search: SearchSection, quick: QuickSection, look: LookSection, skipped: SkippedSection, storage: StorageSection, help: HelpSection };

export function SettingsPage({ section }: { section: SettingsSection }) {
  const go = useApp((a) => a.go);
  const Body = BODY[section];
  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const at = SECTIONS.findIndex((x) => x.id === section);
    const to = { ArrowDown: at + 1, ArrowUp: at - 1, ArrowRight: at + 1, ArrowLeft: at - 1, Home: 0, End: SECTIONS.length - 1 }[e.key];
    const next = to === undefined ? undefined : SECTIONS[to];
    if (!next) return;
    e.preventDefault();
    go({ name: 'settings', section: next.id });
    e.currentTarget.querySelectorAll<HTMLElement>('[role="tab"]')[SECTIONS.indexOf(next)]?.focus();
  };
  return (
    <div className={s.page}>
      <div className={s.nav}>
        <h1>Settings</h1>
        <div role="tablist" aria-label="Settings sections" aria-orientation="vertical" onKeyDown={onKeyDown}>
          {SECTIONS.map((x) => <button key={x.id} type="button" role="tab" id={`tab-${x.id}`} aria-selected={x.id === section} aria-controls="settings-body" tabIndex={x.id === section ? 0 : -1} onClick={() => go({ name: 'settings', section: x.id })}>{x.label}</button>)}
        </div>
        <button type="button" className={s.keys} onClick={() => useApp.setState({ shortcuts: true })}><Keyboard size={16} aria-hidden />Keyboard shortcuts</button>
      </div>
      <div className={s.body} id="settings-body" role="tabpanel" aria-labelledby={`tab-${section}`} tabIndex={0}><div><Body /></div></div>
    </div>
  );
}
