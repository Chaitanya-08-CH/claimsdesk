import type { UseQueryResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { messageOf } from '../api/errors.ts';
import { Alert } from './Alert.tsx';
import { Button } from './Button.tsx';
import ui from './ui.module.css';

export const Loading = ({ rows = 6 }: { rows?: number }) => (
  <div className={ui.loading} role="status">
    <span className="visually-hidden">Loading</span>
    {Array.from({ length: rows }, (_, row) => (
      <div key={row} className={ui.bar} />
    ))}
  </div>
);

export const Empty = ({ message, children }: { message: string; children?: ReactNode }) => (
  <div className={ui.state}>
    <p>{message}</p>
    {children}
  </div>
);

interface QueryViewProps<T> {
  query: UseQueryResult<T>;
  rows?: number;
  children: (data: T) => ReactNode;
}

/** Loading, error and success for one query. Data that is already there stays visible on error. */
export function QueryView<T>({ query, rows, children }: QueryViewProps<T>) {
  const retry = (
    <Button onClick={() => void query.refetch()} busy={query.isFetching} busyLabel="Trying…">
      Try again
    </Button>
  );
  if (query.data !== undefined) {
    return (
      <>
        {query.isError && <Alert message={messageOf(query.error)}>{retry}</Alert>}
        {children(query.data)}
      </>
    );
  }
  if (query.isError) return <Alert message={messageOf(query.error)}>{retry}</Alert>;
  return <Loading {...(rows ? { rows } : {})} />;
}
