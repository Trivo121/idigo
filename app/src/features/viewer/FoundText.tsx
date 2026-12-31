import { copyWords, openLink } from '@/state';
import { findLinks, type Link } from '@/lib/links';
import { splitMatches } from '@/lib/results';
import s from './viewer.module.css';

const use = ({ kind, target }: Link) => {
  if (kind === 'phone') void copyWords(target, 'Number copied.');
  else openLink(target);
};
const HINT = { web: 'Open in your browser', mail: 'Write an email', phone: 'Copy this number' };

/** A line of text from a picture, with the words of the search marked and its links ready to use. */
export function FoundText({ text, ranges }: { text: string; ranges: [number, number][] }) {
  const part = (from: number, to: number) => {
    const inside = ranges.filter(([a, z]) => z > from && a < to).map(([a, z]): [number, number] => [Math.max(a, from) - from, Math.min(z, to) - from]);
    return splitMatches(text.slice(from, to), inside).map((p, i) => (p.match ? <mark key={i}>{p.text}</mark> : p.text));
  };
  const links = findLinks(text);
  return (
    <div>
      {links.map((link, i) => (
        <span key={link.from}>
          {part(links[i - 1]?.to ?? 0, link.from)}
          <button type="button" className={s.link} title={HINT[link.kind]} onClick={() => use(link)}>{part(link.from, link.to)}</button>
        </span>
      ))}
      {part(links.at(-1)?.to ?? 0, text.length)}
    </div>
  );
}
