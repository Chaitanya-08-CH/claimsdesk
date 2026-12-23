import { useId, type ReactNode } from 'react';
import { cx } from '../lib/cx.ts';
import ui from './ui.module.css';

interface Props {
  title: string;
  children: ReactNode;
  className?: string | undefined;
}

export function Panel({ title, children, className }: Props) {
  const id = useId();
  return (
    <section className={cx(ui.panel, className)} aria-labelledby={id}>
      <h2 id={id}>{title}</h2>
      {children}
    </section>
  );
}
