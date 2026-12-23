import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { usersQuery } from '../../api/queries.ts';
import type { Schemas } from '../../api/client.ts';
import { Badge } from '../../components/Badge.tsx';
import { Button } from '../../components/Button.tsx';
import { DataTable, Pages } from '../../components/DataTable.tsx';
import { Money } from '../../components/Money.tsx';
import { Page } from '../../components/Page.tsx';
import { QueryView } from '../../components/States.tsx';
import ui from '../../components/ui.module.css';
import { UserDialog } from './UserDialog.tsx';

type User = Schemas['UserView'];

export function UsersPage() {
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<User | 'new' | null>(null);
  const query = useQuery(usersQuery(page));
  return (
    <Page
      title="Users"
      aside={
        <Button look="primary" onClick={() => setOpen('new')}>
          Add user
        </Button>
      }
    >
      <div className={ui.panel}>
        <QueryView query={query}>
          {(data) => (
            <>
              <DataTable
                caption="Users"
                rows={data.items}
                rowKey={(user) => user.id}
                columns={[
                  { header: 'Name', cell: (user) => user.displayName },
                  { header: 'Email', cell: (user) => user.email },
                  { header: 'Role', cell: (user) => user.role },
                  {
                    header: 'Payment limit',
                    align: 'right',
                    cell: (user) =>
                      user.role === 'Adjuster' ? (
                        <Money amount={user.paymentLimit} />
                      ) : (
                        <span className="muted">None</span>
                      ),
                  },
                  {
                    header: 'Account',
                    cell: (user) =>
                      user.isActive ? (
                        <Badge tone="good" label="Active" />
                      ) : (
                        <Badge tone="plain" label="Deactivated" />
                      ),
                  },
                  {
                    header: 'Change',
                    cell: (user) => (
                      <Button onClick={() => setOpen(user)} aria-label={`Edit ${user.displayName}`}>
                        Edit
                      </Button>
                    ),
                  },
                ]}
              />
              <Pages
                page={data.page}
                pageSize={data.pageSize}
                total={data.total}
                onChange={setPage}
              />
            </>
          )}
        </QueryView>
      </div>
      {open && <UserDialog user={open === 'new' ? null : open} onClose={() => setOpen(null)} />}
    </Page>
  );
}
