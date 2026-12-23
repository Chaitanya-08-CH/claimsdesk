import type { ReactNode } from 'react';
import { cx } from '../lib/cx.ts';
import ui from './ui.module.css';

interface Props {
  tone?: 'bad' | 'warn' | 'good' | 'info';
  message: string | null;
  children?: ReactNode;
}

/** Errors interrupt a screen reader; other messages wait their turn. */
export function Alert({ tone = 'bad', message, children }: Props) {
  if (!message) return null;
  return (
    <div className={cx(ui.alert, ui[tone])} role={tone === 'bad' ? 'alert' : 'status'}>
      <p>{message}</p>
      {children}
    </div>
  );
}
