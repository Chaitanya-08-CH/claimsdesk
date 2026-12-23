import { useQuery } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { ApiError } from '../../api/errors.ts';
import { claimQuery, type ClaimWithTag } from '../../api/queries.ts';
import { ClaimBadge } from '../../components/Badge.tsx';
import { Page } from '../../components/Page.tsx';
import { Panel } from '../../components/Panel.tsx';
import { QueryView } from '../../components/States.tsx';
import { formatDateTime, formatDay } from '../../lib/format.ts';
import { personName } from '../../lib/labels.ts';
import { ActionPanel } from './ActionPanel.tsx';
import css from './claims.module.css';
import { NotesPanel } from './NotesPanel.tsx';
import { PaymentPanel } from './PaymentPanel.tsx';
import { TimelinePanel } from './TimelinePanel.tsx';

export function ClaimPage() {
  const { id = '' } = useParams();
  const query = useQuery(claimQuery(id));
  if (query.error instanceof ApiError && query.error.status === 404) {
    return (
      <Page title="Claim not found">
        <p>
          No claim has this address. <Link to="/claims">Go to the claims list</Link>
        </p>
      </Page>
    );
  }
  return (
    <QueryView query={query}>{(current) => <ClaimView key={id} current={current} />}</QueryView>
  );
}

function ClaimView({ current }: { current: ClaimWithTag }) {
  const { claim } = current;
  return (
    <Page title={claim.claimNumber} aside={<ClaimBadge status={claim.status} />}>
      <div className={css.columns}>
        <div className={css.work}>
          <ActionPanel current={current} />
          <PaymentPanel claim={claim} />
        </div>
        <div className={css.record}>
          <Panel title="Claim">
            <dl className={css.facts}>
              <dt>Policyholder</dt>
              <dd>{claim.policy.policyholderName}</dd>
              <dt>Policy</dt>
              <dd>
                <span className="mono">{claim.policy.policyNumber}</span>,{' '}
                {claim.type.toLowerCase()}, {formatDay(claim.policy.startsOn)} to{' '}
                {formatDay(claim.policy.endsOn)}
              </dd>
              <dt>Loss date</dt>
              <dd>{formatDay(claim.lossDate)}</dd>
              <dt>What happened</dt>
              <dd className={css.prose}>{claim.description}</dd>
              <dt>Owner</dt>
              <dd>{claim.owner ? personName(claim.owner) : 'No owner yet'}</dd>
              <dt>Registered</dt>
              <dd>
                {formatDateTime(claim.registeredAt)} by {personName(claim.registeredBy)}
              </dd>
              {claim.finishedAt && (
                <>
                  <dt>{claim.status}</dt>
                  <dd>{formatDateTime(claim.finishedAt)}</dd>
                </>
              )}
              {claim.denialReason && (
                <>
                  <dt>Reason denied</dt>
                  <dd className={css.prose}>{claim.denialReason}</dd>
                </>
              )}
            </dl>
          </Panel>
          <NotesPanel claimId={claim.id} />
          <TimelinePanel claimId={claim.id} />
        </div>
      </div>
    </Page>
  );
}
