export interface Link {
  from: number;
  /** Not included. */
  to: number;
  kind: 'web' | 'mail' | 'phone';
  /** The address to open, or the number to copy. */
  target: string;
}

const LINKS = /(https?:\/\/[^\s<>"]+|www\.[^\s<>"]+\.[^\s<>"]+)|([\w.+-]+@[\w-]+(?:\.[\w-]+)+)|((?<![\w.,/-])\+?\(?\d[\d ()-]{7,}\d(?!\w))/gi;

/** Web addresses, email addresses and phone numbers in a line of text. */
export function findLinks(text: string): Link[] {
  return [...text.matchAll(LINKS)].flatMap((m): Link[] => {
    const [whole, web, mail] = m;
    const at = { from: m.index, to: m.index + whole.length };
    if (web) {
      // A full stop or bracket after an address belongs to the sentence.
      const address = web.replace(/[.,;:!?)\]}'’”»]+$/, '');
      return [{ from: at.from, to: at.from + address.length, kind: 'web', target: /^http/i.test(address) ? address : `https://${address}` }];
    }
    if (mail) return [{ ...at, kind: 'mail', target: `mailto:${mail}` }];
    // Shorter numbers are mostly dates and prices, longer ones are cards and orders.
    const digits = whole.replace(/\D/g, '').length;
    return digits >= 10 && digits <= 13 ? [{ ...at, kind: 'phone', target: whole.trim() }] : [];
  });
}
