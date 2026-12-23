import type { ButtonHTMLAttributes } from 'react';
import { Link, type LinkProps } from 'react-router';
import { cx } from '../lib/cx.ts';
import ui from './ui.module.css';

type Look = 'primary' | 'secondary' | 'danger' | 'text';

interface Props extends ButtonHTMLAttributes<HTMLButtonElement> {
  look?: Look;
  /** While true the label changes and the button can't be pressed again. */
  busy?: boolean;
  busyLabel?: string;
}

export function Button({ look = 'secondary', busy, busyLabel, children, ...rest }: Props) {
  return (
    <button
      type="button"
      {...rest}
      disabled={busy || rest.disabled}
      className={cx(ui.button, ui[look], rest.className)}
    >
      {busy ? (busyLabel ?? 'Saving…') : children}
    </button>
  );
}

export function ButtonLink({ look = 'secondary', ...rest }: LinkProps & { look?: Look }) {
  return <Link {...rest} className={cx(ui.button, ui[look])} />;
}
