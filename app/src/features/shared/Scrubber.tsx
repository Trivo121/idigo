import { useMemo, useState, type KeyboardEvent, type PointerEvent } from 'react';
import { groupName } from '@/lib/format';
import { sectionAt, type GridLayout } from '@/lib/grid';
import s from './grid.module.css';

interface ScrubberProps {
  layout: GridLayout;
  top: number;
  viewHeight: number;
  onScroll: (top: number) => void;
}

/** The date strip on the right. Drag or click it to jump through the years. */
export function Scrubber({ layout, top, viewHeight, onScroll }: ScrubberProps) {
  const [dragging, setDragging] = useState(false);
  const [hover, setHover] = useState<number | null>(null);
  const range = Math.max(1, layout.height - viewHeight);
  const share = Math.min(1, top / range);

  const marks = useMemo(() => {
    const years: { year: string; at: number }[] = [];
    const ticks: number[] = [];
    let month = '';
    layout.sections.forEach((section, i) => {
      const at = Math.min(1, layout.tops[i]! / range);
      const year = section.key.slice(0, 4);
      if (years.at(-1)?.year !== year) {
        // Skip a year that would overlap the one above it.
        if (!years.length || at - years.at(-1)!.at > 0.035) years.push({ year, at });
      } else if (section.key.slice(0, 7) !== month) ticks.push(at);
      month = section.key.slice(0, 7);
    });
    // Elements that stay the same are not compared again on every scroll step.
    return (
      <>
        {ticks.map((at) => <i key={at} className={s.tick} style={{ top: `${at * 100}%` }} />)}
        {years.map(({ year, at }) => <span key={year} className={s.year} style={{ top: `${1.5 + at * 97}%`, background: 'var(--bg)' }} aria-hidden>{year}</span>)}
      </>
    );
  }, [layout, range]);

  if (layout.sections.length < 2) return null;
  // Keeps its room when everything fits. Otherwise the tiles would change size, and with them the answer.
  if (layout.height <= viewHeight) return <div className={s.scrubber} />;

  const shareAt = (e: PointerEvent) => {
    const box = e.currentTarget.getBoundingClientRect();
    return Math.max(0, Math.min(1, (e.clientY - box.top) / box.height));
  };
  const nameAt = (at: number) => groupName(layout.sections[sectionAt(layout, at * range + 1)]!.key);
  const shown = dragging || hover === null ? share : hover;

  const step = (e: KeyboardEvent) => {
    const here = sectionAt(layout, top + 1);
    const target = { ArrowUp: here - 1, ArrowDown: here + 1, PageUp: here - 12, PageDown: here + 12, Home: 0, End: layout.sections.length - 1 }[e.key];
    if (target === undefined) return;
    e.preventDefault();
    e.stopPropagation();
    onScroll(layout.tops[Math.max(0, Math.min(layout.sections.length - 1, target))]!);
  };

  return (
    <div
      className={s.scrubber}
      role="slider"
      tabIndex={0}
      aria-label="Jump to a date"
      aria-orientation="vertical"
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={Math.round(share * 100)}
      aria-valuetext={nameAt(share)}
      data-dragging={dragging || undefined}
      onKeyDown={step}
      onPointerDown={(e) => {
        e.currentTarget.setPointerCapture(e.pointerId);
        setDragging(true);
        onScroll(shareAt(e) * range);
      }}
      onPointerMove={(e) => {
        const at = shareAt(e);
        setHover(at);
        if (dragging) onScroll(at * range);
      }}
      onPointerUp={() => setDragging(false)}
      onPointerCancel={() => setDragging(false)}
      onPointerLeave={() => setHover(null)}
    >
      {marks}
      <i className={s.cursor} style={{ top: `${share * 100}%` }} />
      <span className={s.bubble} style={{ top: `${Math.max(2, Math.min(98, shown * 100))}%` }} aria-hidden>{nameAt(shown)}</span>
    </div>
  );
}
