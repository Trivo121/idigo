import { X } from 'lucide-react';
import { useEffect, useRef, useSyncExternalStore } from 'react';
import s from './ui.module.css';

interface Toast {
  id: number;
  message: string;
  action?: { label: string; run: () => void };
}

let toasts: Toast[] = [];
let nextId = 1;
const listeners = new Set<() => void>();
const update = (next: Toast[]) => {
  toasts = next;
  listeners.forEach((l) => l());
};

/** Shows a short message at the bottom. One at a time, so a new message replaces the old one. */
export function toast(message: string, action?: Toast['action']) {
  update([{ id: nextId++, message, ...(action ? { action } : {}) }]);
}
export const dismissToast = () => update([]);

function ToastView({ toast: t }: { toast: Toast }) {
  const hovered = useRef(false);
  useEffect(() => {
    // Longer when there is something to press. Waits while the pointer or focus is on it.
    let left = t.action ? 8000 : 4500;
    const timer = setInterval(() => {
      if (!hovered.current && (left -= 250) <= 0) update(toasts.filter((x) => x.id !== t.id));
    }, 250);
    return () => clearInterval(timer);
  }, [t]);
  const hold = () => { hovered.current = true; };
  const release = () => { hovered.current = false; };
  return (
    <div className={s.toast} onPointerEnter={hold} onPointerLeave={release} onFocus={hold} onBlur={release}>
      <span>{t.message}</span>
      {t.action && <button type="button" onClick={() => { update([]); t.action!.run(); }}>{t.action.label}</button>}
      <button type="button" className={s.close} aria-label="Dismiss" onClick={dismissToast}><X size={16} aria-hidden /></button>
    </div>
  );
}

export function Toasts() {
  const list = useSyncExternalStore((l) => (listeners.add(l), () => void listeners.delete(l)), () => toasts);
  return (
    <div className={s.toasts} role="status" aria-live="polite">
      {list.map((t) => <ToastView key={t.id} toast={t} />)}
    </div>
  );
}
