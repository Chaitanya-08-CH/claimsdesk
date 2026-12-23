import type { ReactNode } from 'react';
import { cx } from '../lib/cx.ts';
import { Button } from './Button.tsx';
import ui from './ui.module.css';

export interface Column<T> {
  header: string;
  cell: (row: T) => ReactNode;
  align?: 'right';
  /** Present on a column that can be sorted. */
  sort?: { direction: 'ascending' | 'descending'; onToggle: () => void };
}

interface Props<T> {
  caption: string;
  columns: Column<T>[];
  rows: T[];
  rowKey: (row: T) => string;
}

/**
 * A table that turns into labelled cards below 640 px. The roles are written out because
 * browsers drop table semantics when the display changes.
 */
export function DataTable<T>({ caption, columns, rows, rowKey }: Props<T>) {
  return (
    <table className={ui.table} role="table">
      <caption className="visually-hidden">{caption}</caption>
      <thead role="rowgroup">
        <tr role="row">
          {columns.map(({ header, align, sort }) => (
            <th
              key={header}
              role="columnheader"
              scope="col"
              className={cx(align && ui.right)}
              aria-sort={sort?.direction}
            >
              {sort ? (
                <button type="button" className={ui.sort} onClick={sort.onToggle}>
                  {header} {sort.direction === 'ascending' ? '▲' : '▼'}
                </button>
              ) : (
                header
              )}
            </th>
          ))}
        </tr>
      </thead>
      <tbody role="rowgroup">
        {rows.map((row) => (
          <tr key={rowKey(row)} role="row">
            {columns.map(({ header, align, cell }) => (
              <td key={header} role="cell" data-label={header} className={cx(align && ui.right)}>
                <div>{cell(row)}</div>
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  );
}

interface PagesProps {
  page: number;
  pageSize: number;
  total: number;
  onChange: (page: number) => void;
}

export function Pages({ page, pageSize, total, onChange }: PagesProps) {
  const last = Math.max(1, Math.ceil(total / pageSize));
  if (last === 1 && page === 1) return null;
  return (
    <nav className={ui.pages} aria-label="Pages">
      <Button disabled={page <= 1} onClick={() => onChange(Math.min(page - 1, last))}>
        Previous
      </Button>
      <span>
        Page {page} of {last}
      </span>
      <Button disabled={page >= last} onClick={() => onChange(page + 1)}>
        Next
      </Button>
    </nav>
  );
}
