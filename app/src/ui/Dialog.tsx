import { Dialog as Radix } from 'radix-ui';
import { useId, useState, type FormEvent, type ReactNode } from 'react';
import { Button } from './Button';
import { cx } from './cx';
import s from './ui.module.css';

interface DialogProps {
  open: boolean;
  onClose: () => void;
  title: string;
  text?: ReactNode;
  wide?: boolean;
  children?: ReactNode;
  actions?: ReactNode;
}

export function Dialog({ open, onClose, title, text, wide, children, actions }: DialogProps) {
  return (
    <Radix.Root open={open} onOpenChange={(next) => !next && onClose()}>
      <Radix.Portal>
        <Radix.Overlay className={s.overlay} />
        <Radix.Content className={cx(s.dialog, wide && s.wide)} {...(text ? {} : { 'aria-describedby': undefined })}>
          <Radix.Title className={s.dialogTitle}>{title}</Radix.Title>
          {text && <Radix.Description className={s.dialogText}>{text}</Radix.Description>}
          {children && <div className={s.dialogBody}>{children}</div>}
          {actions && <div className={s.dialogActions}>{actions}</div>}
        </Radix.Content>
      </Radix.Portal>
    </Radix.Root>
  );
}

export function ConfirmDialog({ confirm, danger, onConfirm, onClose, ...rest }: Omit<DialogProps, 'actions'> & { confirm: string; danger?: boolean; onConfirm: () => void }) {
  return (
    <Dialog
      {...rest}
      onClose={onClose}
      actions={
        <>
          <Button onClick={onClose}>Cancel</Button>
          <Button look={danger ? 'danger' : 'primary'} onClick={() => { onConfirm(); onClose(); }}>{confirm}</Button>
        </>
      }
    />
  );
}

/** Asks for one line of text. Stays open and shows the message if `onSubmit` fails. */
export function PromptDialog({ label, initial = '', confirm, onSubmit, onClose, ...rest }: Omit<DialogProps, 'actions' | 'children'> & { label: string; initial?: string; confirm: string; onSubmit: (value: string) => Promise<void> }) {
  const id = useId();
  const [value, setValue] = useState(initial);
  const [error, setError] = useState('');
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    try {
      await onSubmit(value);
      onClose();
    } catch (problem) {
      setError(problem instanceof Error ? problem.message : String(problem));
    }
  };
  return (
    <Dialog {...rest} onClose={onClose}>
      <form onSubmit={(e) => void submit(e)}>
        <label className={s.fieldLabel} htmlFor={id}>{label}</label>
        <input id={id} className={s.field} value={value} maxLength={80} autoComplete="off" onFocus={(e) => e.target.select()} aria-invalid={Boolean(error)} aria-describedby={error ? `${id}-error` : undefined} onChange={(e) => { setValue(e.target.value); setError(''); }} />
        {error && <p id={`${id}-error`} role="alert" className={s.fieldError}>{error}</p>}
        <div className={s.dialogActions}>
          <Button onClick={onClose}>Cancel</Button>
          <Button look="primary" type="submit" disabled={!value.trim()}>{confirm}</Button>
        </div>
      </form>
    </Dialog>
  );
}
