import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router';
import { adjustersQuery, claimsQuery } from '../../api/queries.ts';
import { useMe } from '../../app/session.tsx';
import { Button, ButtonLink } from '../../components/Button.tsx';
import { DataTable, Pages } from '../../components/DataTable.tsx';
import { SelectField, TextField } from '../../components/Field.tsx';
import { Page } from '../../components/Page.tsx';
import { Empty, QueryView } from '../../components/States.tsx';
import ui from '../../components/ui.module.css';
import { plural } from '../../lib/format.ts';
import { claimStatus } from '../../lib/labels.ts';
import { claimColumns } from './claimColumns.tsx';
import css from './claims.module.css';

const FILTERS = ['status', 'type', 'assignedTo', 'search'] as const;
const OLDEST_FIRST = 'registeredAt';

export function ClaimsPage() {
  const me = useMe();
  const [params, setParams] = useSearchParams();
  const adjusters = useQuery({ ...adjustersQuery, enabled: me.role === 'Manager' });
  const page = Math.max(1, Number.parseInt(params.get('page') ?? '1', 10) || 1);
  const oldestFirst = params.get('sort') === OLDEST_FIRST;
  const filters = Object.fromEntries(
    [...FILTERS, 'sort'].flatMap((name) => {
      const value = params.get(name);
      return value ? [[name, value]] : [];
    }),
  );
  const query = useQuery(claimsQuery({ ...filters, page }));

  /** Changing a filter goes back to the first page. Empty values leave the address. */
  const update = (changes: Record<string, string>, replace = false) =>
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.delete('page');
        for (const [name, value] of Object.entries(changes)) {
          if (value) next.set(name, value);
          else next.delete(name);
        }
        return next;
      },
      { replace },
    );
  const bind = (name: string) => ({
    value: params.get(name) ?? '',
    error: undefined,
    onChange: (value: string) => update({ [name]: value }),
    onBlur: () => undefined,
  });
  const clear = () => update(Object.fromEntries(FILTERS.map((name) => [name, ''])));

  const owners = [
    { value: '', label: 'Anyone' },
    ...(me.role === 'Adjuster' ? [{ value: 'me', label: 'Me' }] : []),
    { value: 'none', label: 'No owner' },
    ...(adjusters.data ?? []).map((p) => ({ value: p.id, label: p.displayName })),
  ];

  return (
    <Page
      title="Claims"
      aside={
        <ButtonLink look="primary" to="/claims/new">
          New claim
        </ButtonLink>
      }
    >
      <div className={css.filters} role="search" aria-label="Filter claims">
        <SearchBox
          value={params.get('search') ?? ''}
          onSearch={(s) => update({ search: s }, true)}
        />
        <SelectField
          label="Status"
          field={bind('status')}
          options={[
            { value: '', label: 'Any' },
            ...Object.entries(claimStatus).map(([value, { label }]) => ({ value, label })),
          ]}
        />
        <SelectField
          label="Type"
          field={bind('type')}
          options={[
            { value: '', label: 'Any' },
            { value: 'Auto', label: 'Auto' },
            { value: 'Property', label: 'Property' },
          ]}
        />
        <SelectField label="Owner" field={bind('assignedTo')} options={owners} />
      </div>
      <div className={ui.panel}>
        <QueryView query={query} rows={10}>
          {(data) =>
            data.total === 0 ? (
              <Empty message="No claims match these filters.">
                <Button onClick={clear}>Clear filters</Button>
              </Empty>
            ) : (
              <>
                <p className={css.count} role="status">
                  {plural(data.total, 'claim')}
                </p>
                <DataTable
                  caption="Claims"
                  rows={data.items}
                  rowKey={(claim) => claim.id}
                  columns={claimColumns({
                    // The oldest claim has the greatest age.
                    direction: oldestFirst ? 'descending' : 'ascending',
                    onToggle: () => update({ sort: oldestFirst ? '' : OLDEST_FIRST }),
                  })}
                />
                <Pages
                  page={data.page}
                  pageSize={data.pageSize}
                  total={data.total}
                  onChange={(next) =>
                    setParams((current) => {
                      const copy = new URLSearchParams(current);
                      copy.set('page', String(next));
                      return copy;
                    })
                  }
                />
              </>
            )
          }
        </QueryView>
      </div>
    </Page>
  );
}

/** Searches 300 ms after the last key, so each letter isn't a request. */
function SearchBox({ value, onSearch }: { value: string; onSearch: (text: string) => void }) {
  const [text, setText] = useState(value);
  const [shown, setShown] = useState(value);
  if (shown !== value) {
    // The address changed from outside, by the back button or Clear filters.
    setShown(value);
    setText(value);
  }

  useEffect(() => {
    if (text.trim() === value) return;
    const timer = setTimeout(() => onSearch(text.trim()), 300);
    return () => clearTimeout(timer);
  }, [text, value, onSearch]);

  return (
    <TextField
      label="Claim number or policyholder"
      type="search"
      maxLength={100}
      field={{ value: text, error: undefined, onChange: setText, onBlur: () => undefined }}
    />
  );
}
