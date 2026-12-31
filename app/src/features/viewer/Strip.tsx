import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Thumb } from '@/features/shared/Thumb';
import type { ItemSource } from '@/state';
import s from './viewer.module.css';

const TILE = 60;

/**
 * Small pictures of what comes before and after. Only for the mouse: with a keyboard or a screen
 * reader, the arrow keys do the same.
 */
export function Strip({ source, index, version, onStep }: { source: ItemSource; index: number; version: number; onStep: (step: number) => void }) {
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);
  useLayoutEffect(() => {
    const el = box.current!;
    const measure = () => setWidth(el.clientWidth);
    measure();
    const watch = new ResizeObserver(measure);
    watch.observe(el);
    return () => watch.disconnect();
  }, []);

  // The open picture is in the middle, except near both ends of the list.
  const fits = Math.max(9, Math.floor(width / TILE));
  const from = Math.max(0, Math.min(index - Math.floor(fits / 2), source.total - fits));
  const to = Math.min(source.total, from + fits);
  useEffect(() => source.need(from, to), [source, from, to, version]);

  const tiles = [];
  for (let i = from; i < to; i++) {
    const item = source.at(i);
    tiles.push(
      <button key={item?.id ?? `at-${i}`} type="button" tabIndex={-1} title={item?.name} aria-label={item?.name} data-open={i === index || undefined} disabled={!item} onClick={() => onStep(i - index)}>
        {item && <Thumb item={item} />}
      </button>,
    );
  }
  // The keyboard must stay with the viewer, so a click here does not take the focus.
  return <div ref={box} className={s.strip} aria-hidden data-testid="strip" onMouseDown={(e) => e.preventDefault()}>{tiles}</div>;
}
