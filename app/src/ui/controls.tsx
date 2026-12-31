import { Checkbox as RadixCheckbox, Popover as RadixPopover, RadioGroup, Switch as RadixSwitch } from 'radix-ui';
import { Check, CircleAlert, Info, X, type LucideIcon } from 'lucide-react';
import { useId, type ReactNode } from 'react';
import s from './ui.module.css';

export function Switch({ label, checked, disabled, onChange }: { label: string; checked: boolean; disabled?: boolean; onChange: (value: boolean) => void }) {
  return (
    <RadixSwitch.Root className={s.switch} aria-label={label} checked={checked} disabled={disabled} onCheckedChange={onChange}>
      <RadixSwitch.Thumb className={s.thumb} />
    </RadixSwitch.Root>
  );
}

export function Checkbox({ checked, onChange, children }: { checked: boolean; onChange: (value: boolean) => void; children: ReactNode }) {
  const id = useId();
  return (
    <div className={s.checkRow}>
      <RadixCheckbox.Root id={id} className={s.checkbox} checked={checked} onCheckedChange={(v) => onChange(v === true)}>
        <RadixCheckbox.Indicator>
          <Check size={13} strokeWidth={3} aria-hidden style={{ display: 'block' }} />
        </RadixCheckbox.Indicator>
      </RadixCheckbox.Root>
      <label htmlFor={id} style={{ flex: 1 }}>{children}</label>
    </div>
  );
}

export function Segments<T extends string>({ label, value, options, onChange }: { label: string; value: T; options: { value: T; label: string }[]; onChange: (value: T) => void }) {
  return (
    <RadioGroup.Root className={s.segments} aria-label={label} orientation="horizontal" value={value} onValueChange={(v) => onChange(v as T)}>
      {options.map((o) => (
        <RadioGroup.Item key={o.value} value={o.value} className={s.segment}>{o.label}</RadioGroup.Item>
      ))}
    </RadioGroup.Root>
  );
}

export function Progress({ label, value }: { label: string; value: number }) {
  const percent = Math.round(Math.max(0, Math.min(1, value)) * 100);
  return (
    <div className={s.progress} role="progressbar" aria-label={label} aria-valuenow={percent} aria-valuemin={0} aria-valuemax={100}>
      <div className={s.bar} style={{ width: `${percent}%` }} />
    </div>
  );
}

export function Chip({ children, removeLabel, onRemove }: { children: ReactNode; removeLabel: string; onRemove: () => void }) {
  return (
    <span className={s.chip}>
      {children}
      <button type="button" aria-label={removeLabel} title={removeLabel} onClick={onRemove}><X size={13} aria-hidden /></button>
    </span>
  );
}

export function Popover({ trigger, label, children, align = 'end', open, onOpenChange }: { trigger: ReactNode; label: string; children: ReactNode; align?: 'start' | 'end'; open?: boolean; onOpenChange?: (open: boolean) => void }) {
  return (
    <RadixPopover.Root {...(open === undefined ? {} : { open })} {...(onOpenChange ? { onOpenChange } : {})}>
      <RadixPopover.Trigger asChild>{trigger}</RadixPopover.Trigger>
      <RadixPopover.Portal>
        <RadixPopover.Content className={s.popover} aria-label={label} align={align} sideOffset={6} collisionPadding={8}>{children}</RadixPopover.Content>
      </RadixPopover.Portal>
    </RadixPopover.Root>
  );
}

export function EmptyState({ icon: Icon, title, children, actions }: { icon: LucideIcon; title: string; children?: ReactNode; actions?: ReactNode }) {
  return (
    <div className={s.empty}>
      <Icon size={40} strokeWidth={1.4} className={s.emptyIcon} aria-hidden />
      <h2>{title}</h2>
      {children && <p>{children}</p>}
      {actions && <div className={s.emptyActions}>{actions}</div>}
    </div>
  );
}

export function Note({ tone = 'info', children, action }: { tone?: 'info' | 'warning' | 'danger'; children: ReactNode; action?: ReactNode }) {
  const Icon = tone === 'info' ? Info : CircleAlert;
  return (
    <div className={s.note} data-tone={tone}>
      <Icon size={16} aria-hidden />
      <div>{children}</div>
      {action}
    </div>
  );
}
