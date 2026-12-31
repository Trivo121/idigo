import type { SearchHit } from '@/backend';
import { shortDate } from '@/lib/format';
import { splitMatches } from '@/lib/results';
import s from './match.module.css';

const REASON = { text: 'Text match', both: 'Text match', picture: 'Picture match', name: 'Name match' };

const found = ({ reason, snippet, item }: SearchHit, dateShown = false) => snippet?.text ?? (reason === 'name' || dateShown ? item.name : shortDate(item.date));

export const matchText = (hit: SearchHit) => `${REASON[hit.reason]} ${found(hit)}`;

/** Says why a result matched: the words found, or that the picture itself matched. `dateShown` when the date is already beside it. */
export function Match({ hit, dateShown }: { hit: SearchHit; dateShown?: boolean }) {
  const { reason, snippet } = hit;
  return (
    <>
      <span className={s.reason} data-reason={reason}>{REASON[reason]}</span>{' '}
      <span className={s.snippet}>
        {snippet ? splitMatches(snippet.text, snippet.ranges).map((p, i) => (p.match ? <mark key={i}>{p.text}</mark> : p.text)) : found(hit, dateShown)}
      </span>
    </>
  );
}
