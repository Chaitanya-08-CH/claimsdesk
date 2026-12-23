import type { Schemas } from '../api/client.ts';

export type Tone = 'info' | 'warn' | 'good' | 'bad' | 'plain';

export const claimStatus: Record<Schemas['ClaimStatus'], { label: string; tone: Tone }> = {
  New: { label: 'New', tone: 'info' },
  InReview: { label: 'In review', tone: 'info' },
  Settled: { label: 'Settled', tone: 'good' },
  Denied: { label: 'Denied', tone: 'bad' },
};

export const paymentStatus: Record<Schemas['PaymentStatus'], { label: string; tone: Tone }> = {
  PendingApproval: { label: 'Waiting for approval', tone: 'warn' },
  Approved: { label: 'Approved', tone: 'good' },
  Rejected: { label: 'Rejected', tone: 'bad' },
};

export const personName = (person: Schemas['Person']) =>
  person.isActive ? person.displayName : `${person.displayName} (deactivated)`;
