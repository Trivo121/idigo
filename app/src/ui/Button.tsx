import type { LucideIcon } from 'lucide-react';
import type { ComponentProps } from 'react';
import { cx } from './cx';
import s from './ui.module.css';

interface Look {
  look?: 'plain' | 'primary' | 'quiet' | 'danger';
}

export function Button({ look = 'plain', large, icon: Icon, className, children, ...rest }: ComponentProps<'button'> & Look & { large?: boolean; icon?: LucideIcon }) {
  return (
    <button type="button" className={cx(s.button, look !== 'plain' && s[look], large && s.large, className)} {...rest}>
      {Icon && <Icon size={16} aria-hidden />}
      {children}
    </button>
  );
}

/** A button with only an icon. `label` is read aloud and shown on hover. */
export function IconButton({ look = 'quiet', label, keys, icon: Icon, filled, className, ...rest }: Omit<ComponentProps<'button'>, 'children'> & Look & { label: string; keys?: string; icon: LucideIcon; filled?: boolean }) {
  return (
    <button type="button" aria-label={label} title={keys ? `${label} (${keys})` : label} className={cx(s.button, s.icon, look !== 'plain' && s[look], className)} {...rest}>
      <Icon size={18} aria-hidden fill={filled ? 'currentColor' : 'none'} />
    </button>
  );
}
