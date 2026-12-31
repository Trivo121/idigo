import { Dialog } from '@/ui';
import s from './app.module.css';

const KEYS: [string, string][] = [
  ['Search', 'Ctrl+F'],
  ['Move through pictures', 'Arrow keys'],
  ['Open', 'Enter'],
  ['Select', 'Space'],
  ['Select a range', 'Shift+Arrow'],
  ['Select everything', 'Ctrl+A'],
  ['Favourite', 'F'],
  ['Copy', 'Ctrl+C'],
  ['Copy text in picture', 'Ctrl+Shift+T'],
  ['Delete', 'Delete'],
  ['Previous or next, while viewing', '← →'],
  ['Zoom in, out, fit, actual size', '+  −  0  1'],
  ['Details, while viewing', 'I'],
  ['Select text, while viewing', 'T'],
  ['Show or hide the words you searched for', 'M'],
  ['Go back', 'Esc'],
  ['Show this list', '?'],
];

export function Shortcuts({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Dialog open={open} onClose={onClose} title="Keyboard shortcuts">
      <dl className={s.keys}>
        {KEYS.map(([what, key]) => [<dt key={what}>{what}</dt>, <dd key={key}><kbd>{key}</kbd></dd>])}
      </dl>
    </Dialog>
  );
}
