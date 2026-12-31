import type { TextLine } from '../types';
import { between, pick, seeded, whole, type Random } from './random';

/**
 * Made-up pictures drawn as SVG. They stand in for real photos, so the screens can be built,
 * tested and shown to people without using anyone's pictures.
 */
export interface Scene {
  /** Words that describe the picture. The mock's description search uses them. */
  tags: string[];
  kind: 'photo' | 'screenshot';
  sizes: [number, number][];
  colour: (r: Random) => string;
  draw: (r: Random, w: number, h: number, colour: string) => string;
  lines?: (r: Random) => string[];
}

const hsl = (h: number, s: number, l: number) => {
  const a = (s / 100) * Math.min(l / 100, 1 - l / 100);
  const f = (n: number) => {
    const k = (n + h / 30) % 12;
    const c = l / 100 - a * Math.max(-1, Math.min(k - 3, 9 - k, 1));
    return Math.round(255 * c).toString(16).padStart(2, '0');
  };
  return `#${f(0)}${f(8)}${f(4)}`;
};

const rect = (x: number, y: number, w: number, h: number, fill: string, extra = '') =>
  `<rect x="${x.toFixed(1)}" y="${y.toFixed(1)}" width="${w.toFixed(1)}" height="${h.toFixed(1)}" fill="${fill}" ${extra}/>`;
const circle = (x: number, y: number, r: number, fill: string, extra = '') =>
  `<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r.toFixed(1)}" fill="${fill}" ${extra}/>`;
const path = (d: string, fill: string, extra = '') => `<path d="${d}" fill="${fill}" ${extra}/>`;
const sky = (id: string, stops: string[], w: number, h: number) =>
  `<defs><linearGradient id="${id}" x1="0" y1="0" x2="0" y2="1">${stops
    .map((c, i) => `<stop offset="${(i / (stops.length - 1)).toFixed(2)}" stop-color="${c}"/>`)
    .join('')}</linearGradient></defs>${rect(0, 0, w, h, `url(#${id})`)}`;

/** A ridge line across the picture, used for mountains, hills, dunes and waves. */
function ridge(r: Random, w: number, h: number, base: number, rise: number, steps: number, smooth: boolean) {
  const pts: [number, number][] = [];
  for (let i = 0; i <= steps; i++) pts.push([(i / steps) * w, h * (base - r() * rise)]);
  let d = `M0 ${h} L${pts[0]![0]} ${pts[0]![1].toFixed(1)}`;
  for (let i = 1; i < pts.length; i++) {
    const [x, y] = pts[i]!;
    const [px, py] = pts[i - 1]!;
    d += smooth
      ? ` C${(px + w / steps / 2).toFixed(1)} ${py.toFixed(1)} ${(x - w / steps / 2).toFixed(1)} ${y.toFixed(1)} ${x.toFixed(1)} ${y.toFixed(1)}`
      : ` L${x.toFixed(1)} ${y.toFixed(1)}`;
  }
  return `${d} L${w} ${h} Z`;
}

const LANDSCAPE: [number, number][] = [
  [4000, 3000],
  [4032, 3024],
  [4608, 3456],
  [3000, 4000],
  [1600, 1200],
];

const photos: Scene[] = [
  {
    tags: ['mountain', 'mountains', 'snow', 'hike', 'hiking', 'trek', 'nature', 'landscape', 'peak', 'sky'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: (r) => hsl(between(r, 205, 225), 35, 62),
    draw: (r, w, h) => {
      const hue = between(r, 200, 230);
      return (
        sky('s', [hsl(hue, 55, 70), hsl(hue - 10, 45, 88)], w, h) +
        circle(w * between(r, 0.15, 0.85), h * 0.22, h * 0.06, '#fff6dc', 'opacity=".9"') +
        path(ridge(r, w, h, 0.6, 0.32, 6, false), hsl(hue, 26, 66)) +
        path(ridge(r, w, h, 0.74, 0.3, 5, false), hsl(hue, 28, 48)) +
        path(ridge(r, w, h, 0.92, 0.18, 7, true), hsl(hue - 70, 28, 30))
      );
    },
  },
  {
    tags: ['beach', 'sea', 'ocean', 'sand', 'sun', 'sunny', 'holiday', 'vacation', 'water', 'waves', 'goa'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: (r) => hsl(between(r, 185, 200), 48, 64),
    draw: (r, w, h) => {
      const line = h * between(r, 0.4, 0.5);
      const hue = between(r, 184, 202);
      const u = w * between(r, 0.2, 0.75);
      return (
        sky('s', [hsl(hue + 10, 62, 74), hsl(hue, 50, 92)], w, h) +
        circle(w * between(r, 0.1, 0.9), h * 0.16, h * 0.055, '#fff3c4') +
        rect(0, line, w, h * 0.3, hsl(hue, 52, 46)) +
        rect(0, line + h * 0.12, w, h * 0.2, hsl(hue, 48, 58), 'opacity=".8"') +
        path(ridge(r, w, h, 0.76, 0.07, 5, true), '#fbfaf4', 'opacity=".8"') +
        path(ridge(r, w, h, 0.8, 0.05, 5, true), hsl(40, 48, 78)) +
        path(`M${u} ${h * 0.92} L${u + w * 0.012} ${h * 0.66}`, 'none', `stroke="#7b5b3a" stroke-width="${w * 0.006}"`) +
        path(`M${u - w * 0.09} ${h * 0.7} Q${u + w * 0.012} ${h * 0.54} ${u + w * 0.12} ${h * 0.7} Z`, hsl(between(r, 0, 30), 68, 58))
      );
    },
  },
  {
    tags: ['sunset', 'evening', 'dusk', 'orange', 'sky', 'sun', 'sea', 'lake', 'water', 'nature'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: (r) => hsl(between(r, 15, 32), 62, 58),
    draw: (r, w, h) => {
      const x = w * between(r, 0.3, 0.7);
      const line = h * 0.62;
      const hue = between(r, 10, 32);
      return (
        sky('s', [hsl(hue + 235, 32, 36), hsl(hue - 8, 58, 58), hsl(hue + 18, 84, 72), hsl(hue + 12, 74, 62)], w, h) +
        circle(x, line - h * 0.05, h * 0.09, '#fff0c2') +
        rect(0, line, w, h - line, hsl(hue + 235, 28, 26)) +
        [0, 1, 2, 3, 4].map((i) => rect(x - w * (0.1 - i * 0.014), line + h * (0.03 + i * 0.055), w * (0.2 - i * 0.028), h * 0.012, '#ffd99a', 'opacity=".65" rx="4"')).join('') +
        path(ridge(r, w, line * 1.001, 1, 0.12, 4, true), hsl(hue + 235, 26, 19))
      );
    },
  },
  {
    tags: ['forest', 'trees', 'tree', 'green', 'park', 'walk', 'nature', 'woods'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: (r) => hsl(between(r, 105, 140), 26, 44),
    draw: (r, w, h) => {
      const hue = between(r, 95, 145);
      let out = sky('s', [hsl(hue, 28, 86), hsl(hue, 30, 68)], w, h);
      for (let layer = 0; layer < 3; layer++) {
        const base = h * (0.68 + layer * 0.14);
        for (let i = 0; i < 9; i++) {
          const x = (i + r()) * (w / 8.5) - w * 0.04;
          const t = h * between(r, 0.28, 0.46);
          out += path(`M${x - t * 0.24} ${base} L${x} ${base - t} L${x + t * 0.24} ${base} Z`, hsl(hue, 30, 52 - layer * 13));
        }
        out += rect(0, base - 1, w, h - base + 1, hsl(hue, 30, 50 - layer * 13));
      }
      return out;
    },
  },
  {
    tags: ['city', 'night', 'lights', 'buildings', 'skyline', 'street', 'urban', 'dark'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: (r) => hsl(between(r, 225, 255), 34, 27),
    draw: (r, w, h) => {
      const hue = between(r, 220, 262);
      let out = sky('s', [hsl(hue, 44, 13), hsl(hue + 22, 40, 34)], w, h);
      out += circle(w * between(r, 0.1, 0.9), h * 0.17, h * 0.045, '#f1ecd9');
      for (let x = 0; x < w; ) {
        const bw = w * between(r, 0.06, 0.12);
        const bh = h * between(r, 0.26, 0.64);
        out += rect(x, h - bh, bw + 1, bh, hsl(hue, 30, between(r, 9, 17)));
        for (let k = 0; k < 9; k++)
          if (r() > 0.35) out += rect(x + bw * between(r, 0.1, 0.8), h - bh * between(r, 0.08, 0.93), bw * 0.1, bw * 0.13, pick(r, ['#ffd98a', '#ffe9bd', '#a9cdf5']), 'opacity=".9"');
        x += bw;
      }
      return out;
    },
  },
  {
    tags: ['pizza', 'food', 'dinner', 'lunch', 'restaurant', 'cheese', 'meal', 'plate'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: () => '#c98a4b',
    draw: (r, w, h) => {
      const cx = w * between(r, 0.42, 0.58);
      const cy = h * between(r, 0.46, 0.54);
      const s = Math.min(w, h) * 0.4;
      let out = rect(0, 0, w, h, hsl(between(r, 20, 34), 26, between(r, 26, 38)));
      out += circle(cx, cy, s * 1.1, '#f1ede6') + circle(cx, cy, s, '#d08e45') + circle(cx, cy, s * 0.89, '#f2c260');
      for (let i = 0; i < 13; i++) {
        const a = r() * 6.28;
        const d = s * 0.76 * Math.sqrt(r());
        out += circle(cx + Math.cos(a) * d, cy + Math.sin(a) * d, s * 0.1, i % 4 ? '#b8402e' : '#5b7d3a');
      }
      for (let i = 0; i < 4; i++) {
        const a = (i / 4) * 3.14 + 0.3;
        out += path(`M${cx - Math.cos(a) * s} ${cy - Math.sin(a) * s} L${cx + Math.cos(a) * s} ${cy + Math.sin(a) * s}`, 'none', `stroke="#b97a37" stroke-width="${s * 0.017}"`);
      }
      return out;
    },
  },
  {
    tags: ['coffee', 'cup', 'cafe', 'table', 'morning', 'drink', 'food', 'breakfast'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: () => '#b49a80',
    draw: (r, w, h) => {
      const cx = w * between(r, 0.38, 0.6);
      const cy = h * between(r, 0.44, 0.56);
      const s = Math.min(w, h) * 0.24;
      return (
        rect(0, 0, w, h, hsl(between(r, 24, 38), 24, between(r, 58, 72))) +
        rect(w * 0.7, h * 0.08, w * 0.24, h * 0.5, '#f7f4ee', 'transform="rotate(8)" opacity=".85"') +
        circle(cx, cy, s * 1.5, '#ece7df') +
        path(`M${cx + s * 0.8} ${cy - s * 0.3} q${s * 0.75} 0 ${s * 0.55} ${s * 0.6} t${-s * 0.75} ${s * 0.1}`, 'none', `stroke="#fdfcfa" stroke-width="${s * 0.16}"`) +
        circle(cx, cy, s, '#fdfcfa') +
        circle(cx, cy, s * 0.84, '#6d4630') +
        path(`M${cx - s * 0.36} ${cy} q${s * 0.18} ${-s * 0.42} ${s * 0.36} 0 q${s * 0.18} ${-s * 0.42} ${s * 0.36} 0 q0 ${s * 0.34} ${-s * 0.36} ${s * 0.52} q${-s * 0.36} ${-s * 0.18} ${-s * 0.36} ${-s * 0.52}`, '#ecd9c0')
      );
    },
  },
  {
    tags: ['dog', 'puppy', 'pet', 'animal', 'grass', 'park', 'cute'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: () => '#9db07a',
    draw: (r, w, h) => {
      const fur = pick(r, ['#c78d52', '#8a5a37', '#e3cda6', '#5d4a3d']);
      const s = Math.min(w, h) * 0.24;
      const x = w * between(r, 0.38, 0.62);
      const y = h * 0.46;
      return (
        sky('s', [hsl(196, 46, 84), hsl(88, 34, 70)], w, h) +
        path(ridge(r, w, h, 0.68, 0.06, 6, true), hsl(between(r, 84, 104), 34, 50)) +
        path(`M${x - s * 0.8} ${h} Q${x - s * 0.9} ${y + s * 0.6} ${x} ${y + s * 0.5} Q${x + s * 0.9} ${y + s * 0.6} ${x + s * 0.8} ${h} Z`, fur) +
        circle(x, y, s * 0.82, fur) +
        path(`M${x - s * 0.72} ${y - s * 0.5} q${-s * 0.55} ${s * 0.2} ${-s * 0.3} ${s * 1.05} q${s * 0.4} 0 ${s * 0.5} ${-s * 0.7} Z M${x + s * 0.72} ${y - s * 0.5} q${s * 0.55} ${s * 0.2} ${s * 0.3} ${s * 1.05} q${-s * 0.4} 0 ${-s * 0.5} ${-s * 0.7} Z`, fur, 'stroke="#0003"') +
        `<ellipse cx="${x}" cy="${y + s * 0.32}" rx="${s * 0.4}" ry="${s * 0.3}" fill="#fff" opacity=".55"/>` +
        circle(x - s * 0.3, y - s * 0.1, s * 0.09, '#231a14') +
        circle(x + s * 0.3, y - s * 0.1, s * 0.09, '#231a14') +
        `<ellipse cx="${x}" cy="${y + s * 0.2}" rx="${s * 0.15}" ry="${s * 0.1}" fill="#231a14"/>`
      );
    },
  },
  {
    tags: ['flower', 'flowers', 'garden', 'bloom', 'spring', 'plant', 'nature', 'pink'],
    kind: 'photo',
    sizes: LANDSCAPE,
    colour: (r) => hsl(between(r, 320, 350), 44, 68),
    draw: (r, w, h) => {
      const hue = between(r, 285, 400) % 360;
      let out = sky('s', [hsl(110, 26, 48), hsl(120, 28, 30)], w, h);
      for (let i = 0; i < 6; i++) {
        const x = w * between(r, 0.06, 0.94);
        const y = h * between(r, 0.12, 0.85);
        const s = Math.min(w, h) * between(r, 0.07, 0.17);
        for (let p = 0; p < 7; p++) {
          const a = (p / 7) * 360;
          out += `<ellipse cx="${x}" cy="${y - s * 0.72}" rx="${s * 0.34}" ry="${s * 0.66}" fill="${hsl(hue, 62, 70)}" stroke="${hsl(hue, 50, 60)}" stroke-width="${s * 0.03}" transform="rotate(${a} ${x} ${y})"/>`;
        }
        out += circle(x, y, s * 0.3, '#f4cf5c');
      }
      return out;
    },
  },
  {
    tags: ['whiteboard', 'lecture', 'class', 'notes', 'college', 'diagram', 'board', 'maths'],
    kind: 'photo',
    sizes: [[4000, 3000], [4032, 3024]],
    colour: () => '#dfe3e6',
    lines: (r) => pick(r, [
      ['Lecture 7: Linked lists', 'insert O(1)', 'search O(n)', 'Quiz on Friday'],
      ['Unit 3 Thermodynamics', 'dU = dQ - dW', 'Entropy always increases', 'Assignment due Monday'],
      ['Normalisation', '1NF 2NF 3NF BCNF', 'Remove partial dependency', 'Read chapter 14'],
    ]),
    draw: (r, w, h) => rect(0, 0, w, h, '#b9bec2') + rect(w * 0.04, h * 0.06, w * 0.92, h * 0.84, '#f5f7f8', `stroke="#8d959b" stroke-width="${w * 0.008}"`) +
      circle(w * 0.78, h * 0.62, h * 0.09, 'none', `stroke="${pick(r, ['#2f62b5', '#b3392f'])}" stroke-width="${w * 0.005}"`) +
      path(`M${w * 0.6} ${h * 0.62} h${w * 0.11}`, 'none', `stroke="#2f62b5" stroke-width="${w * 0.005}"`),
  },
];

const PHONE: [number, number][] = [[1080, 2400], [1080, 2340]];
const DESKTOP: [number, number][] = [[1920, 1080], [1366, 768], [2560, 1440]];
const AMOUNTS = ['249.00', '1,180.00', '499.00', '86.50', '3,420.00', '725.00'];

const screenshots: Scene[] = [
  {
    tags: ['chat', 'message', 'messages', 'conversation', 'phone', 'talk'],
    kind: 'screenshot',
    sizes: PHONE,
    colour: () => '#e6ebe3',
    lines: (r) => pick(r, [
      ['Are we still meeting at 6?', 'Yes, outside the library', 'Bring the project report', 'Will do, see you there'],
      ['Did you get the exam timetable?', 'Physics is on 14 March', 'Room 204, 9:30 am', 'Thanks, saved it'],
      ['The wifi password is maple-river-42', 'Got it, thank you', 'Printer is on the second floor', 'Perfect'],
      ['Train is running 20 minutes late', 'No problem, I will wait', 'Platform 4', 'On my way'],
    ]),
    draw: (r, w, h) => {
      const hue = pick(r, [140, 210, 265]);
      let out = rect(0, 0, w, h, hsl(hue, 18, 93)) + rect(0, 0, w, h * 0.09, hsl(hue, 34, 34)) + circle(w * 0.11, h * 0.055, h * 0.02, hsl(hue, 26, 72));
      for (let i = 0; i < 4; i++) out += rect(w * (i % 2 ? 0.2 : 0.04), h * (0.15 + i * 0.12), w * 0.76, h * 0.075, i % 2 ? hsl(hue, 44, 82) : '#ffffff', `rx="${w * 0.03}"`);
      return out + rect(w * 0.04, h * 0.93, w * 0.92, h * 0.045, '#fff', `rx="${h * 0.022}"`);
    },
  },
  {
    tags: ['receipt', 'bill', 'payment', 'invoice', 'shopping', 'order', 'money'],
    kind: 'screenshot',
    sizes: PHONE,
    colour: () => '#f1f1ee',
    lines: (r) => {
      const shop = pick(r, ['Corner Pizza', 'City Books', 'Fresh Mart', 'Quick Print']);
      const item = { 'Corner Pizza': 'Margherita pizza', 'City Books': 'Notebook, 200 pages', 'Fresh Mart': 'Groceries', 'Quick Print': 'Colour printing' }[shop];
      const amount = pick(r, AMOUNTS);
      return [shop, 'Payment receipt', `${item}  x${whole(r, 1, 3)}`, `Total paid  Rs ${amount}`, `Order number ${whole(r, 100000, 999999)}`, 'Thank you for your order'];
    },
    draw: (r, w, h) => rect(0, 0, w, h, '#e4e6ea') + rect(w * 0.06, h * 0.09, w * 0.88, h * 0.8, '#ffffff', `rx="${w * 0.03}"`) + circle(w * 0.5, h * 0.16, h * 0.028, pick(r, ['#2f9161', '#3a5fc8', '#c2572f'])) + rect(w * 0.12, h * 0.68, w * 0.76, h * 0.002, '#cbd0d6'),
  },
  {
    tags: ['code', 'programming', 'editor', 'python', 'developer', 'terminal', 'dark'],
    kind: 'screenshot',
    sizes: DESKTOP,
    colour: () => '#1f2430',
    lines: (r) => pick(r, [
      ['def binary_search(items, target):', 'low, high = 0, len(items) - 1', 'while low <= high:', 'mid = (low + high) // 2', 'return -1'],
      ['import pandas as pd', 'sales = pd.read_csv("sales.csv")', 'by_month = sales.groupby("month").sum()', 'print(by_month.head())'],
      ['npm run build', 'error: Cannot find module react', 'Build failed in 2.4s', 'Try npm install and run again'],
      ['SELECT name, total FROM orders', 'WHERE total > 1000', 'ORDER BY total DESC', '42 rows returned'],
    ]),
    draw: (_r, w, h) => rect(0, 0, w, h, '#1f2430') + rect(0, 0, w * 0.17, h, '#191d27') + rect(0, 0, w, h * 0.045, '#151821') +
      [0, 1, 2, 3, 4, 5, 6].map((i) => rect(w * 0.02, h * (0.09 + i * 0.05), w * (0.07 + ((i * 7) % 5) * 0.012), h * 0.014, '#3a4256', 'rx="3"')).join(''),
  },
  {
    tags: ['error', 'dialog', 'problem', 'crash', 'windows', 'warning', 'computer'],
    kind: 'screenshot',
    sizes: DESKTOP,
    colour: () => '#5b86b5',
    lines: (r) => pick(r, [
      ['Printer not responding', 'Check the cable and try again', 'Error code 0x0042', 'Close'],
      ['Could not save the file', 'The disk is full', 'Free some space and try again', 'Close'],
      ['Connection timed out', 'The server took too long to reply', 'Error 504', 'Retry'],
    ]),
    draw: (r, w, h) => sky('s', [hsl(between(r, 200, 230), 42, 54), hsl(230, 38, 34)], w, h) + rect(w * 0.27, h * 0.27, w * 0.46, h * 0.44, '#fbfbfc', `rx="${w * 0.008}"`) + rect(w * 0.27, h * 0.27, w * 0.46, h * 0.05, '#e9ecf0') + rect(0, h * 0.95, w, h * 0.05, '#e9edf3'),
  },
  {
    tags: ['timetable', 'schedule', 'calendar', 'exam', 'table', 'college', 'dates'],
    kind: 'screenshot',
    sizes: DESKTOP,
    colour: () => '#f3f5fb',
    lines: () => ['Semester exam timetable', 'Physics   14 March   9:30 am   Room 204', 'Maths   17 March   9:30 am   Room 110', 'Databases   20 March   2:00 pm   Lab 3', 'English   24 March   9:30 am   Room 204'],
    draw: (_r, w, h) => rect(0, 0, w, h, '#ffffff') + rect(0, 0, w, h * 0.06, '#eceff6') + [1, 2, 3, 4].map((i) => rect(w * 0.06, h * (0.12 + i * 0.13), w * 0.88, h * 0.1, i % 2 ? '#edf1fb' : '#f8f9fd')).join(''),
  },
  {
    tags: ['ticket', 'flight', 'travel', 'booking', 'trip', 'airport', 'boarding'],
    kind: 'screenshot',
    sizes: PHONE,
    colour: () => '#3e63b8',
    lines: (r) => {
      const [a, b] = pick(r, [['Mumbai', 'Delhi'], ['Chennai', 'Kochi'], ['Pune', 'Jaipur'], ['London', 'Lisbon']] as const);
      return ['Boarding pass', `${a} to ${b}`, 'Questions? help@airline.example', 'www.airline.example/check-in', 'Phone 040 2345 6789', `Seat ${whole(r, 2, 31)}${pick(r, ['A', 'C', 'F'])}   Gate ${whole(r, 1, 48)}`, `Boarding ${whole(r, 5, 22)}:${pick(r, ['05', '20', '40'])}`, 'Booking confirmed'];
    },
    draw: (r, w, h) => {
      const hue = pick(r, [222, 262, 178]);
      let out = rect(0, 0, w, h, hsl(hue, 48, 46)) + rect(w * 0.06, h * 0.12, w * 0.88, h * 0.72, '#ffffff', `rx="${w * 0.04}"`);
      const q = w * 0.03;
      for (let y = 0; y < 9; y++) for (let x = 0; x < 9; x++) if (r() > 0.45) out += rect(w * 0.365 + x * q, h * 0.64 + y * q, q, q, '#1c2230');
      return out;
    },
  },
  {
    tags: ['chart', 'graph', 'report', 'presentation', 'slide', 'sales', 'data', 'work'],
    kind: 'screenshot',
    sizes: DESKTOP,
    colour: () => '#f5f2ec',
    lines: (r) => pick(r, [
      ['Quarterly sales report', 'Online orders grew 18 percent', 'Returns fell in every region'],
      ['Survey results', '64 percent prefer evening classes', 'Sample size 1,240 students'],
    ]),
    draw: (r, w, h) => {
      let out = rect(0, 0, w, h, '#f8f6f1') + rect(w * 0.08, h * 0.86, w * 0.84, h * 0.004, '#8b8780');
      const hue = pick(r, [235, 170, 20]);
      for (let i = 0; i < 7; i++) {
        const bh = h * (0.08 + i * 0.03 + r() * 0.12);
        out += rect(w * (0.11 + i * 0.115), h * 0.86 - bh, w * 0.075, bh, hsl(hue, 46, 74 - i * 5), 'rx="4"');
      }
      return out;
    },
  },
];

export const SCENES: Scene[] = [...photos, ...screenshots];

const FONT = 'font-family="Segoe UI, Inter, sans-serif"';
const escape = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/"/g, '&quot;');

/** Where each line of text sits, as fractions of the picture. Shared by the drawing and by text selection. */
export function placeLines(scene: Scene, lines: string[], w: number, h: number): TextLine[] {
  const phone = h > w;
  const code = scene.tags.includes('code');
  const chat = scene.tags.includes('chat');
  const dialog = scene.tags.includes('dialog');
  const table = scene.tags.includes('timetable');
  return lines.map((text, i) => {
    let size = phone ? 0.019 : 0.036;
    let x = phone ? 0.12 : 0.1;
    let y = phone ? 0.22 + i * 0.065 : 0.14 + i * 0.13;
    if (chat) {
      size = 0.0165;
      x = i % 2 ? 0.23 : 0.07;
      y = 0.178 + i * 0.12;
    } else if (code) {
      x = 0.2 + (i === 0 ? 0 : 0.02);
      y = 0.12 + i * 0.07;
      size = 0.028;
    } else if (dialog) {
      x = 0.3;
      y = 0.36 + i * 0.085;
      size = i === 0 ? 0.036 : 0.026;
    } else if (table) {
      x = 0.08;
      y = i === 0 ? 0.15 : 0.15 + i * 0.13;
      size = i === 0 ? 0.04 : 0.03;
    }
    // The drawing squeezes each line to exactly this width, so selection lines up.
    const width = Math.min(text.length * size * 0.52 * (h / w), 0.96 - x);
    return { text, box: [x, y, width, size * 1.25] };
  });
}

const cache = new Map<number, { colour: string; lines: string[]; size: [number, number] }>();

/** The fixed facts about picture number `seed` of a scene, without drawing it. */
export function sceneFacts(sceneIndex: number, seed: number) {
  const key = sceneIndex * 100003 + (seed % 100003);
  const known = cache.get(key);
  if (known) return known;
  const scene = SCENES[sceneIndex]!;
  const r = seeded(seed + 11);
  const facts = { size: pick(r, scene.sizes), colour: scene.colour(r), lines: scene.lines?.(r) ?? [] };
  if (cache.size < 20000) cache.set(key, facts);
  return facts;
}

export function drawScene(sceneIndex: number, seed: number): string {
  const scene = SCENES[sceneIndex]!;
  const { size, colour, lines } = sceneFacts(sceneIndex, seed);
  const scale = 1000 / Math.max(...size);
  const w = Math.round(size[0] * scale);
  const h = Math.round(size[1] * scale);
  const dark = scene.tags.includes('code');
  const text = placeLines(scene, lines, w, h)
    .map(({ text: line, box: [x, y, bw, bh] }, i) => {
      const fill = dark ? ['#8fb8f0', '#d9dfe8', '#d8a7e8', '#a9d59b', '#e8c48a'][i % 5]! : '#1d232c';
      return `<text x="${(x * w).toFixed(1)}" y="${((y + bh * 0.78) * h).toFixed(1)}" font-size="${((bh / 1.25) * h).toFixed(1)}" textLength="${(bw * w).toFixed(1)}" lengthAdjust="spacingAndGlyphs" fill="${fill}" ${FONT}>${escape(line)}</text>`;
    })
    .join('');
  const body = scene.draw(seeded(seed + 29), w, h, colour);
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">${body}${text}</svg>`;
}
