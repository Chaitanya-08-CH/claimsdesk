import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { overviewQuery } from '../../api/queries.ts';
import { ClaimBadge } from '../../components/Badge.tsx';
import { DataTable } from '../../components/DataTable.tsx';
import { Page } from '../../components/Page.tsx';
import { Panel } from '../../components/Panel.tsx';
import { Empty, QueryView } from '../../components/States.tsx';
import { plural } from '../../lib/format.ts';
import { claimColumns } from '../claims/claimColumns.tsx';
import css from './overview.module.css';

export function OverviewPage() {
  const query = useQuery(overviewQuery);
  return (
    <Page title="Overview">
      <QueryView query={query} rows={10}>
        {(data) => (
          <>
            <dl className={css.figures}>
              <div>
                <dt>Open claims</dt>
                <dd>{data.openClaims.toLocaleString('en-US')}</dd>
              </div>
              <div>
                <dt>Open for more than 30 days</dt>
                <dd>{data.openOver30Days.toLocaleString('en-US')}</dd>
              </div>
              <div>
                <dt>Payments waiting for approval</dt>
                <dd>
                  <Link to="/approvals">{data.paymentsWaiting.toLocaleString('en-US')}</Link>
                </dd>
              </div>
            </dl>
            <div className={css.columns}>
              <Panel title="Open claims by status">
                <ul className={css.statuses}>
                  {data.openByStatus.map(({ status, count }) => (
                    <li key={status}>
                      <ClaimBadge status={status} />
                      <Link to={`/claims?status=${status}`}>{plural(count, 'claim')}</Link>
                    </li>
                  ))}
                </ul>
              </Panel>
              <Panel title="Oldest open claims">
                {data.oldestOpen.length === 0 ? (
                  <Empty message="No claims are open." />
                ) : (
                  <DataTable
                    caption="Oldest open claims"
                    rows={data.oldestOpen}
                    rowKey={(claim) => claim.id}
                    columns={claimColumns()}
                  />
                )}
              </Panel>
            </div>
          </>
        )}
      </QueryView>
    </Page>
  );
}
