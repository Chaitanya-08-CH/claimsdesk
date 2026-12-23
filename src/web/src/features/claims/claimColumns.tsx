import { Link } from 'react-router';
import type { Schemas } from '../../api/client.ts';
import { Badge, ClaimBadge } from '../../components/Badge.tsx';
import type { Column } from '../../components/DataTable.tsx';
import { formatDays } from '../../lib/format.ts';
import { personName } from '../../lib/labels.ts';

type Claim = Schemas['ClaimListItem'];

const isAgeing = (claim: Claim) =>
  claim.ageDays >= 30 && (claim.status === 'New' || claim.status === 'InReview');

/** Shared by the claims list and the overview. */
export const claimColumns = (ageSort?: Column<Claim>['sort']): Column<Claim>[] => [
  {
    header: 'Claim',
    cell: (claim) => (
      <Link className="mono" to={`/claims/${claim.id}`}>
        {claim.claimNumber}
      </Link>
    ),
  },
  { header: 'Policyholder', cell: (claim) => claim.policyholderName },
  { header: 'Type', cell: (claim) => claim.type },
  { header: 'Status', cell: (claim) => <ClaimBadge status={claim.status} /> },
  {
    header: 'Owner',
    cell: (claim) =>
      claim.owner ? personName(claim.owner) : <span className="muted">No owner</span>,
  },
  {
    header: 'Age',
    align: 'right',
    ...(ageSort ? { sort: ageSort } : {}),
    cell: (claim) =>
      isAgeing(claim) ? (
        <Badge tone="warn" label={formatDays(claim.ageDays)} />
      ) : (
        formatDays(claim.ageDays)
      ),
  },
];
