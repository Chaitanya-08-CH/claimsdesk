import { useQuery } from '@tanstack/react-query';
import type { Schemas } from '../../api/client.ts';
import { eventsQuery } from '../../api/queries.ts';
import { Panel } from '../../components/Panel.tsx';
import { QueryView } from '../../components/States.tsx';
import { formatDateTime, formatMoney } from '../../lib/format.ts';
import { claimStatus, personName } from '../../lib/labels.ts';
import css from './claims.module.css';

type Entry = Schemas['TimelineEntry'];

/** What happened, in words. The person and time are shown below it. */
export function describe(entry: Entry): string {
  const payment = `${formatMoney(entry.amount ?? '0.00')} to ${entry.payee ?? ''}`;
  switch (entry.type) {
    case 'ClaimRegistered':
      return 'Claim registered';
    case 'Assigned':
      return entry.fromOwner && entry.toOwner
        ? `Owner changed from ${personName(entry.fromOwner)} to ${personName(entry.toOwner)}`
        : `Assigned to ${entry.toOwner ? personName(entry.toOwner) : 'nobody'}`;
    case 'StatusChanged':
      return entry.fromStatus && entry.toStatus
        ? `Status changed from ${claimStatus[entry.fromStatus].label} to ${claimStatus[entry.toStatus].label}`
        : 'Status changed';
    case 'NoteAdded':
      return 'Note added';
    case 'PaymentRequested':
      return `Payment requested: ${payment}`;
    case 'PaymentApproved':
      return entry.automatic
        ? `Payment approved within the adjuster's limit: ${payment}`
        : `Payment approved: ${payment}`;
    case 'PaymentRejected':
      return `Payment rejected: ${payment}`;
  }
}

export function TimelinePanel({ claimId }: { claimId: string }) {
  const events = useQuery(eventsQuery(claimId));
  return (
    <Panel title="History">
      <QueryView query={events}>
        {(entries) => (
          <ol className={css.timeline} aria-label="History, newest first">
            {entries.map((entry) => (
              <li key={entry.id}>
                <p>{describe(entry)}</p>
                {entry.reason && <p className="small">Reason: {entry.reason}</p>}
                <p className="small muted">
                  {personName(entry.actor)}, {formatDateTime(entry.createdAt)}
                </p>
              </li>
            ))}
          </ol>
        )}
      </QueryView>
    </Panel>
  );
}
