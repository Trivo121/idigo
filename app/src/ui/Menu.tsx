import { ContextMenu as RadixContext, DropdownMenu as RadixDropdown } from 'radix-ui';
import { ChevronRight, type LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { cx } from './cx';
import s from './ui.module.css';

/** One line of a menu. The same list can be shown as a drop-down or on right-click. */
export type MenuEntry =
  | 'line'
  | { label: string; icon?: LucideIcon; keys?: string; danger?: boolean; disabled?: boolean; onSelect: () => void }
  | { label: string; icon?: LucideIcon; disabled?: boolean; items: MenuEntry[] };

type Parts = typeof RadixDropdown | typeof RadixContext;

function Entries({ parts: P, entries }: { parts: Parts; entries: MenuEntry[] }) {
  return entries.map((e, i) => {
    if (e === 'line') return <P.Separator key={i} className={s.menuLine} />;
    const Icon = e.icon;
    const icon = <span className={s.menuIcon}>{Icon && <Icon size={16} aria-hidden />}</span>;
    if ('items' in e)
      return (
        <P.Sub key={e.label}>
          <P.SubTrigger className={s.menuItem} disabled={e.disabled}>
            {icon}
            {e.label}
            <ChevronRight size={14} className={s.menuKeys} aria-hidden style={{ padding: 0 }} />
          </P.SubTrigger>
          <P.Portal>
            <P.SubContent className={s.menu} sideOffset={4}>
              <Entries parts={P} entries={e.items} />
            </P.SubContent>
          </P.Portal>
        </P.Sub>
      );
    return (
      <P.Item key={e.label} className={cx(s.menuItem, e.danger && s.danger)} disabled={e.disabled} onSelect={e.onSelect}>
        {icon}
        {e.label}
        {e.keys && <span className={s.menuKeys} aria-hidden>{e.keys}</span>}
      </P.Item>
    );
  });
}

export function DropMenu({ trigger, entries, align = 'end' }: { trigger: ReactNode; entries: MenuEntry[]; align?: 'start' | 'end' }) {
  return (
    <RadixDropdown.Root>
      <RadixDropdown.Trigger asChild>{trigger}</RadixDropdown.Trigger>
      <RadixDropdown.Portal>
        <RadixDropdown.Content className={s.menu} align={align} sideOffset={6} collisionPadding={8}>
          <Entries parts={RadixDropdown} entries={entries} />
        </RadixDropdown.Content>
      </RadixDropdown.Portal>
    </RadixDropdown.Root>
  );
}

export function RightClickMenu({ children, entries }: { children: ReactNode; entries: MenuEntry[] }) {
  return (
    <RadixContext.Root>
      <RadixContext.Trigger asChild>{children}</RadixContext.Trigger>
      {entries.length > 0 && (
        <RadixContext.Portal>
          <RadixContext.Content className={s.menu} collisionPadding={8}>
            <Entries parts={RadixContext} entries={entries} />
          </RadixContext.Content>
        </RadixContext.Portal>
      )}
    </RadixContext.Root>
  );
}
