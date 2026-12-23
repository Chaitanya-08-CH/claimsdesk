import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router';
import { api, unwrap, type Schemas } from '../../api/client.ts';
import { approvalsQuery, useChange } from '../../api/queries.ts';
import { useAnnounce } from '../../app/notices.ts';
import { useMe } from '../../app/session.tsx';
import { Alert } from '../../components/Alert.tsx';
import { Button } from '../../components/Button.tsx';
import { DataTable, Pages } from '../../components/DataTable.tsx';
import { Dialog } from '../../components/Dialog.tsx';
import { Money } from '../../components/Money.tsx';
import { Page } from '../../components/Page.tsx';
import { ReasonForm } from '../../components/ReasonForm.tsx';
import { Empty, QueryView } from '../../components/States.tsx';
import ui from '../../components/ui.module.css';
import { daysSince, formatDays, formatMoney } from '../../lib/format.ts';
import { personName } from '../../lib/labels.ts';
import { formError } from '../../lib/useFields.ts';

type Item = Schemas['ApprovalItem'];
type Decision = { item: Item; kind: 'approve' | 'reject' };

export function ApprovalsPage() {
  const me = useMe();
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<Decision | null>(null);
  const query = useQuery(approvalsQuery(page));

  return (
    <Page title="Approvals">
      <div className={ui.panel}>
        <QueryView query={query}>
          {(data) => (
            <>
              {data.total === 0 ? (
                <Empty message="No payments are waiting." />
              ) : (
                <DataTable
                  caption="Payments waiting for approval, oldest first"
                  rows={data.items}
                  rowKey={(item) => item.id}
                  columns={[
                    {
                      header: 'Claim',
                      cell: (item) => (
                        <Link className="mono" to={`/claims/${item.claimId}`}>
                          {item.claimNumber}
                        </Link>
                      ),
                    },
                    {
                      header: 'Payment',
                      cell: (item) => (
                        <>
                          {item.payee}
                          <br />
                          <span className="muted">{item.reason}</span>
                        </>
                      ),
                    },
                    { header: 'Requested by', cell: (item) => personName(item.requestedBy) },
                    {
                      header: 'Amount',
                      align: 'right',
                      cell: (item) => <Money amount={item.amount} />,
                    },
                    {
                      header: 'Their limit',
                      align: 'right',
                      cell: (item) => <Money amount={item.requesterLimit} />,
                    },
                    {
                      header: 'Waiting',
                      align: 'right',
                      cell: (item) => formatDays(daysSince(item.requestedAt)),
                    },
                    {
                      header: 'Decide',
                      cell: (item) =>
                        item.requestedBy.id === me.id ? (
                          'You requested this, so another manager must decide.'
                        ) : (
                          <div className={ui.buttons}>
                            <Button
                              onClick={() => setOpen({ item, kind: 'approve' })}
                              aria-label={`Approve ${formatMoney(item.amount)} on ${item.claimNumber}`}
                            >
                              Approve
                            </Button>
                            <Button
                              onClick={() => setOpen({ item, kind: 'reject' })}
                              aria-label={`Reject ${formatMoney(item.amount)} on ${item.claimNumber}`}
                            >
                              Reject
                            </Button>
                          </div>
                        ),
                    },
                  ]}
                />
              )}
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
      {open && <DecisionDialog decision={open} onClose={() => setOpen(null)} />}
    </Page>
  );
}

function DecisionDialog({
  decision: { item, kind },
  onClose,
}: {
  decision: Decision;
  onClose: () => void;
}) {
  const announce = useAnnounce();
  const params = { path: { id: item.id } };
  const decide = useChange((reason: string) =>
    kind === 'approve'
      ? unwrap(api.POST('/api/v1/payments/{id}/approve', { params }))
      : unwrap(api.POST('/api/v1/payments/{id}/reject', { params, body: { reason } })),
  );
  const send = (reason: string) =>
    decide.mutate(reason, {
      onSuccess: () => {
        announce(
          `Payment of ${formatMoney(item.amount)} ${kind === 'approve' ? 'approved' : 'rejected'}.`,
        );
        onClose();
      },
    });
  const alert = <Alert message={formError(decide.error)} />;
  const summary = `${formatMoney(item.amount)} to ${item.payee}, on ${item.claimNumber}.`;

  return (
    <Dialog title={kind === 'approve' ? 'Approve payment' : 'Reject payment'} onClose={onClose}>
      {kind === 'approve' ? (
        <div className={ui.form}>
          {alert}
          <p>{summary} This can't be undone.</p>
          <div className={ui.buttons}>
            <Button look="primary" busy={decide.isPending} onClick={() => send('')}>
              Approve payment
            </Button>
            <Button onClick={onClose}>Cancel</Button>
          </div>
        </div>
      ) : (
        <ReasonForm
          help={`${summary} The adjuster sees your reason.`}
          action="Reject payment"
          look="danger"
          busy={decide.isPending}
          error={decide.error}
          alert={alert}
          onCancel={onClose}
          onSend={send}
        />
      )}
    </Dialog>
  );
}
