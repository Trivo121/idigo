import { ArrowLeft, Copy, Ellipsis, FolderPlus, Heart, Highlighter, Info, Maximize, TextSelect, Trash2, ZoomIn, ZoomOut } from 'lucide-react';
import { Dialog } from 'radix-ui';
import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { backend, type ItemDetails, type ItemSummary, type Mark } from '@/backend';
import { albumEntries, itemMenu } from '@/features/shared/itemMenu';
import { count, duration, fileSize, longDate, number, place, time } from '@/lib/format';
import { attempt, copyPicture, copyText, copyWords, deleteItems, ListSource, openFile, setFavourite, TimelineSource, useApp, useSource, useViewer, type ItemSource } from '@/state';
import { Button, DropMenu, IconButton, Note } from '@/ui';
import { FoundText } from './FoundText';
import { Stage, type StageHandle } from './Stage';
import { Strip } from './Strip';
import s from './viewer.module.css';

export function Viewer() {
  const open = useViewer((v) => v.open);
  return open && <OpenViewer source={open.source} index={open.index} id={open.id} />;
}

/** Follows the open item when the list changes, and moves on when it was deleted. */
function useCurrent(source: ItemSource, index: number, id: number): ItemSummary | undefined {
  const version = useSource(source).version();
  const last = useRef<ItemSummary | undefined>(undefined);
  useEffect(() => {
    const now = source.positionOf(id, index);
    if (now === index) return;
    if (now >= 0) return useViewer.setState({ open: { source, index: now, id } });
    if (!source.total) return useViewer.getState().close();
    const at = Math.min(index, source.total - 1);
    const item = source.at(at);
    if (item) useViewer.setState({ open: { source, index: at, id: item.id } });
    else source.need(at, at + 1);
  }, [source, index, id, version]);
  const position = source.positionOf(id, index);
  const item = position >= 0 ? source.at(position) : undefined;
  useEffect(() => {
    last.current = item ?? last.current;
  }, [item]);
  return item;
}

function useDetails(id: number, version: number): ItemDetails | undefined {
  const [details, setDetails] = useState<ItemDetails>();
  useEffect(() => {
    let current = true;
    backend.call('items.get', { id }).then((d) => current && setDetails(d), () => undefined);
    return () => {
      current = false;
    };
  }, [id, version]);
  return details?.id === id ? details : undefined;
}

const NOTHING: Mark[] = [];

/** Where the words of the search are, when the picture was opened from one. */
function useMarks(source: ItemSource, id: number, version: number): Mark[] {
  const [found, setFound] = useState<{ id: number; marks: Mark[] }>();
  useEffect(() => {
    if (!(source instanceof ListSource) || !source.search) return;
    let current = true;
    backend.call('search.marks', { id, ...source.search }).then((marks) => current && setFound({ id, marks }), () => undefined);
    return () => {
      current = false;
    };
  }, [source, id, version]);
  return found?.id === id ? found.marks : NOTHING;
}

function Problem({ item }: { item: ItemSummary }) {
  if (item.status === 'missing') return <Note tone="warning">This file can’t be found. It was moved, deleted, or its drive isn’t connected. This is a saved preview.</Note>;
  if (item.status === 'cloud') return <Note action={<Button onClick={() => openFile(item.id)}>Download and open</Button>}>This file is only online. This is a saved preview.</Note>;
  if (item.status === 'unreadable') return <Note tone="warning" action={<Button onClick={() => openFile(item.id)}>Try another app</Button>}>This file is damaged, or it isn’t really a picture.</Note>;
  if (item.status === 'needsExtension') return <Note action={<Button onClick={() => void attempt(() => backend.call('app.openStore', {}))}>Open Microsoft Store</Button>}>Windows needs an add-on from Microsoft to show this kind of photo. It may cost a small amount. The photo itself is fine.</Note>;
  return null;
}

function OpenViewer({ source, index, id }: { source: ItemSource; index: number; id: number }) {
  const { details: showDetails, toggleDetails, marks: showMarks, toggleMarks, move, close } = useViewer();
  const found = useCurrent(source, index, id);
  const [item, setItem] = useState(found);
  if (found && found !== item) setItem(found);
  const details = useDetails(id, source.version());
  const stage = useRef<StageHandle>(null);
  const [percent, setPercent] = useState(100);
  const [selecting, setSelecting] = useState(false);
  const lines = details?.text.lines ?? [];
  const marks = useMarks(source, id, source.version());

  // Makes the neighbours ready, so moving to them is instant.
  useEffect(() => {
    for (const n of [index + 1, index - 1, index + 2]) {
      const next = source.at(n);
      if (next?.status === 'ok' && next.kind !== 'video') new Image().src = backend.mediaUrl(next);
    }
  }, [source, index]);

  const step = useCallback((by: number) => { setSelecting(false); move(by); }, [move]);
  if (!item) return null;
  const usable = item.status === 'ok';

  const onKeyDown = (e: KeyboardEvent) => {
    const ctrl = e.ctrlKey || e.metaKey;
    const key = e.key.toLowerCase();
    if ((e.target as HTMLElement).closest('[role="menu"]')) return;
    let used = true;
    if (e.key === 'ArrowLeft') step(-1);
    else if (e.key === 'ArrowRight') step(1);
    else if (ctrl && e.shiftKey && key === 't') void copyText(item.id);
    else if (ctrl && key === 'c') {
      if (window.getSelection()?.toString()) return;
      void copyPicture(item);
    } else if (ctrl) used = false;
    else if (key === '+' || key === '=') stage.current?.zoomBy(1.4);
    else if (key === '-') stage.current?.zoomBy(1 / 1.4);
    else if (key === '0') stage.current?.fit();
    else if (key === '1') stage.current?.actual();
    else if (key === 'i') toggleDetails();
    else if (key === 't' && lines.length) setSelecting((v) => !v);
    else if (key === 'm' && marks.length) toggleMarks();
    else if (key === 'f') void setFavourite([item.id], !item.favourite);
    else if (e.key === 'Delete') void deleteItems([item.id]);
    else used = false;
    if (used) {
      e.preventDefault();
      e.stopPropagation();
    }
  };

  return (
    <Dialog.Root open onOpenChange={(o) => !o && close()}>
      <Dialog.Portal>
        <Dialog.Content
          className={s.viewer}
          aria-describedby={undefined}
          onKeyDown={onKeyDown}
          onOpenAutoFocus={(e) => { e.preventDefault(); (e.currentTarget as HTMLElement).focus(); }}
          onCloseAutoFocus={(e) => e.preventDefault()}
          onInteractOutside={(e) => e.preventDefault()}
        >
          <div className={s.top}>
            <IconButton icon={ArrowLeft} label="Back" keys="Esc" onClick={close} />
            <div className={s.name}>
              <Dialog.Title asChild><h1>{item.name}</h1></Dialog.Title>
              <p>{longDate(item.date)}, {time(item.date)} · {number(index + 1)} of {number(source.total)}</p>
            </div>
            {item.kind !== 'video' && (
              <>
                <IconButton icon={ZoomOut} label="Zoom out" keys="−" onClick={() => stage.current?.zoomBy(1 / 1.4)} />
                <span className={s.zoomValue}>{percent}%</span>
                <IconButton icon={ZoomIn} label="Zoom in" keys="+" onClick={() => stage.current?.zoomBy(1.4)} />
                <IconButton icon={Maximize} label="Fit to window" keys="0" onClick={() => stage.current?.fit()} />
                <i className={s.gap} />
                <IconButton icon={TextSelect} label="Select text" keys="T" aria-pressed={selecting} disabled={!lines.length} onClick={() => setSelecting(!selecting)} />
                {marks.length > 0 && <IconButton icon={Highlighter} label="Mark the words you searched for" keys="M" aria-pressed={showMarks} onClick={toggleMarks} />}
              </>
            )}
            <IconButton icon={Copy} label={item.kind === 'video' ? 'Copy video' : 'Copy picture'} keys="Ctrl+C" disabled={!usable} onClick={() => void copyPicture(item)} />
            <IconButton icon={Heart} label="Favourite" keys="F" filled={item.favourite} aria-pressed={item.favourite} onClick={() => void setFavourite([item.id], !item.favourite)} />
            <DropMenu trigger={<IconButton icon={FolderPlus} label="Add to album" />} entries={albumEntries([item.id])} />
            <IconButton icon={Trash2} label="Delete" keys="Delete" onClick={() => void deleteItems([item.id])} />
            <DropMenu trigger={<IconButton icon={Ellipsis} label="More" />} entries={itemMenu([item.id], item, source instanceof TimelineSource ? { view: source.filter.view } : {})} />
            <i className={s.gap} />
            <IconButton icon={Info} label="Details" keys="I" aria-pressed={showDetails} onClick={toggleDetails} />
          </div>
          <div className={s.body}>
            <Stage item={item} handle={stage} lines={lines} selecting={selecting} marks={showMarks ? marks : NOTHING} onZoom={setPercent} onStep={step} hasPrevious={index > 0} hasNext={index < source.total - 1} problem={item.status === 'ok' ? null : <Problem item={item} />} />
            {showDetails && <Details item={item} details={details} marks={marks} />}
          </div>
          {source.total > 1 && <Strip source={source} index={index} version={source.version()} onStep={step} />}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

const NO_TEXT = { waiting: 'Not read yet.', none: 'No text in this picture.', skipped: 'Text in videos isn’t read.', done: '' };

function Details({ item, details, marks }: { item: ItemSummary; details: ItemDetails | undefined; marks: Mark[] }) {
  const albums = useApp((a) => a.albums);
  return (
    <aside className={s.details} aria-label="Details">
      <h2>Details</h2>
      {details && (
        <>
          <dl>
            <div><dt>{details.dateSource === 'taken' ? 'Taken' : 'Last changed'}</dt><dd>{longDate(item.date)}, {time(item.date)}</dd></div>
            <div><dt>Size</dt><dd>{number(item.width)} × {number(item.height)}, {fileSize(details.sizeBytes)}{item.durationMs ? `, ${duration(item.durationMs)}` : ''}</dd></div>
            {details.camera && <div><dt>Camera</dt><dd>{details.camera}</dd></div>}
            {details.location && (
              <div>
                <dt>Where it was taken</dt>
                <dd className={s.place}>
                  {place(details.location)}
                  <Button look="quiet" icon={Copy} onClick={() => void copyWords(`${details.location!.latitude}, ${details.location!.longitude}`, 'Place copied. Paste it into any map.')}>Copy</Button>
                </dd>
              </div>
            )}
            <div><dt>Location on this PC</dt><dd>{details.path}</dd></div>
            {details.albumIds.length > 0 && <div><dt>{count(details.albumIds.length, 'album').replace(/^\d+ /, '').replace(/^a/, 'A')}</dt><dd>{details.albumIds.map((a) => albums.find((x) => x.id === a)?.name).filter(Boolean).join(', ')}</dd></div>}
          </dl>
          <div className={s.textHead}>
            <h2>Text in this picture</h2>
            {details.text.lines.length > 0 && <Button look="quiet" icon={Copy} onClick={() => void copyText(item.id)}>Copy</Button>}
          </div>
          {details.text.lines.length ? <div className={s.text}>{details.text.lines.map((l, i) => <FoundText key={i} text={l.text} ranges={marks.find((m) => m.line === i)?.ranges ?? []} />)}</div> : <p>{NO_TEXT[details.text.status]}</p>}
        </>
      )}
    </aside>
  );
}
