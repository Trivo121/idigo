import type { ImgHTMLAttributes } from 'react';
import { backend, type ItemId } from '@/backend';

interface ThumbProps extends Omit<ImgHTMLAttributes<HTMLImageElement>, 'src' | 'onError'> {
  item: { id: ItemId; thumbVersion: number; colour: string };
}

/**
 * A preview of an item. New items are listed before their preview exists, so this shows the
 * item's plain colour until there is one, and never a broken-image icon.
 */
export function Thumb({ item, style, alt = '', ...rest }: ThumbProps) {
  const box = { background: item.colour, ...style };
  if (!item.thumbVersion) return <span {...rest} style={{ display: 'block', ...box }} />;
  // The key makes a new version start fresh after an old one failed.
  return <img key={`${item.id}:${item.thumbVersion}`} {...rest} src={backend.thumbUrl(item)} alt={alt} style={box} draggable={false} onError={(e) => { e.currentTarget.style.opacity = '0'; }} />;
}
