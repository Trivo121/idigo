import { ChevronLeft, ChevronRight } from 'lucide-react';
import { useEffect, useImperativeHandle, useLayoutEffect, useRef, useState, type CSSProperties, type PointerEvent, type ReactNode, type Ref } from 'react';
import { backend, type ItemSummary, type Mark, type TextLine } from '@/backend';
import { Thumb } from '@/features/shared/Thumb';
import { letterWidth, wordPlaces } from '@/lib/marks';
import { FIT, fitSize, pan, zoomTo, type Zoom } from '@/lib/zoom';
import { cx } from '@/ui';
import s from './viewer.module.css';

export interface StageHandle {
  zoomBy: (factor: number) => void;
  fit: () => void;
  actual: () => void;
}

interface StageProps {
  item: ItemSummary;
  handle: Ref<StageHandle>;
  /** The text in the picture. */
  lines: TextLine[];
  /** Lays the text over the picture, so that it can be selected. */
  selecting: boolean;
  /** Words to mark. */
  marks: Mark[];
  onZoom: (percent: number) => void;
  onStep: (step: number) => void;
  hasPrevious: boolean;
  hasNext: boolean;
  problem: ReactNode;
}

const placeOf = ({ box: [x, y, w, h], tilt }: TextLine): CSSProperties => ({ left: `${x * 100}%`, top: `${y * 100}%`, width: `${w * 100}%`, height: `${h * 100}%`, rotate: tilt ? `${tilt}deg` : undefined });

export function Stage({ item, handle, lines, selecting, marks, onZoom, onStep, hasPrevious, hasNext, problem }: StageProps) {
  const stage = useRef<HTMLDivElement>(null);
  const [view, setView] = useState({ width: 1, height: 1 });
  const [zoom, setZoom] = useState<Zoom>(FIT);
  // The last picture stays until the next one can be drawn, so there is never a blank frame.
  const [shown, setShown] = useState(item);
  const [ready, setReady] = useState(0);

  useLayoutEffect(() => {
    const el = stage.current!;
    const measure = () => setView({ width: el.clientWidth, height: el.clientHeight });
    measure();
    const watch = new ResizeObserver(measure);
    watch.observe(el);
    return () => watch.disconnect();
  }, []);

  useEffect(() => {
    let current = true;
    const thumb = new Image();
    thumb.src = backend.thumbUrl(item);
    void thumb.decode().catch(() => undefined).then(() => {
      if (!current) return;
      setShown(item);
      setZoom(FIT);
    });
    return () => {
      current = false;
    };
  }, [item]);

  const picture = fitSize(shown, view);
  const sizes = { view, fitted: picture, actual: picture.actual };
  useEffect(() => onZoom(Math.round((zoom.scale / picture.actual) * 100)), [zoom.scale, picture.actual, onZoom]);

  const zoomAt = (scale: (z: Zoom) => number, point = { x: 0, y: 0 }) => setZoom((z) => zoomTo(z, scale(z), point, sizes));
  useImperativeHandle(handle, () => ({
    zoomBy: (factor) => zoomAt((z) => z.scale * factor),
    fit: () => setZoom(FIT),
    actual: () => zoomAt(() => picture.actual),
  }));

  const fromCentre = (e: { clientX: number; clientY: number }) => {
    const box = stage.current!.getBoundingClientRect();
    return { x: e.clientX - box.left - box.width / 2, y: e.clientY - box.top - box.height / 2 };
  };

  // React listens for wheel passively, which would let the page scroll too.
  const onWheel = useRef<(e: WheelEvent) => void>(() => undefined);
  useEffect(() => {
    onWheel.current = (e) => {
      if (shown.kind === 'video') return;
      e.preventDefault();
      zoomAt((z) => z.scale * Math.exp(-e.deltaY * 0.0016), fromCentre(e));
    };
  });
  useEffect(() => {
    const el = stage.current!;
    const listen = (e: WheelEvent) => onWheel.current(e);
    el.addEventListener('wheel', listen, { passive: false });
    return () => el.removeEventListener('wheel', listen);
  }, []);

  const drag = useRef<{ x: number; y: number } | null>(null);
  const onPointerDown = (e: PointerEvent) => {
    if (zoom.scale === 1 || selecting || e.button !== 0 || (e.target as HTMLElement).closest('button')) return;
    drag.current = { x: e.clientX, y: e.clientY };
    e.currentTarget.setPointerCapture(e.pointerId);
  };
  const onPointerMove = (e: PointerEvent) => {
    if (!drag.current) return;
    const { x, y } = drag.current;
    drag.current = { x: e.clientX, y: e.clientY };
    setZoom((z) => pan(z, e.clientX - x, e.clientY - y, sizes));
  };

  const playable = shown.kind === 'video' && shown.status === 'ok';
  return (
    <div
      ref={stage}
      className={s.stage}
      data-zoomed={zoom.scale > 1 || undefined}
      data-text={selecting || undefined}
      onPointerDown={onPointerDown}
      onPointerMove={onPointerMove}
      onPointerUp={() => (drag.current = null)}
      onPointerCancel={() => (drag.current = null)}
      onDoubleClick={(e) => { if (!selecting && !playable && !(e.target as HTMLElement).closest('button')) { if (zoom.scale > 1) setZoom(FIT); else zoomAt(() => Math.max(2, picture.actual), fromCentre(e)); } }}
    >
      {playable ? (
        <video key={shown.id} src={backend.mediaUrl(shown)} poster={backend.thumbUrl(shown)} controls autoPlay aria-label={shown.name} />
      ) : (
        <div className={cx(s.frame, shown.status !== 'ok' && s.faded)} data-testid="picture" data-id={shown.id} style={{ width: picture.width, height: picture.height, transform: `translate(${zoom.x}px, ${zoom.y}px) scale(${zoom.scale})`, background: shown.colour, '--zoom': zoom.scale } as CSSProperties}>
          {shown.status !== 'unreadable' && shown.status !== 'needsExtension' && <Thumb item={shown} alt={shown.name} />}
          {shown.status === 'ok' && <img key={shown.id} className={s.full} data-ready={ready === shown.id || undefined} src={backend.mediaUrl(shown)} alt="" draggable={false} onLoad={() => setReady(shown.id)} onError={(e) => { e.currentTarget.hidden = true; }} />}
          {marks.length > 0 && shown.id === item.id && (
            <div className={s.marks} data-testid="marks">
              {marks.map(({ line, ranges }) => {
                const found = lines[line];
                return found && <div key={line} style={placeOf(found)}>{wordPlaces(found.text, ranges, letterWidth).map((p) => <i key={p.left} style={{ left: `${p.left * 100}%`, width: `${p.width * 100}%` }} />)}</div>;
              })}
            </div>
          )}
          {selecting && shown.id === item.id && (
            <div className={s.words}>
              {lines.map((line, i) => <span key={i} style={{ ...placeOf(line), fontSize: `${(line.box[3] / 1.25) * 100}cqh` }}>{line.text}</span>)}
            </div>
          )}
        </div>
      )}
      {problem && <div className={s.problem}>{problem}</div>}
      <button type="button" className={cx(s.side, s.previous)} aria-label="Previous" disabled={!hasPrevious} onClick={() => onStep(-1)}><ChevronLeft size={24} aria-hidden /></button>
      <button type="button" className={cx(s.side, s.next)} aria-label="Next" disabled={!hasNext} onClick={() => onStep(1)}><ChevronRight size={24} aria-hidden /></button>
    </div>
  );
}
