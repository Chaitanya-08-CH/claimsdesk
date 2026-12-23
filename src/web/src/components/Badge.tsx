import type { Schemas } from '../api/client.ts';
import { claimStatus, paymentStatus, type Tone } from '../lib/labels.ts';
import { cx } from '../lib/cx.ts';
import ui from './ui.module.css';

export const Badge = ({ tone, label }: { tone: Tone; label: string }) => (
  <span className={cx(ui.badge, ui[tone])}>{label}</span>
);

export const ClaimBadge = ({ status }: { status: Schemas['ClaimStatus'] }) => (
  <Badge {...claimStatus[status]} />
);

export const PaymentBadge = ({ status }: { status: Schemas['PaymentStatus'] }) => (
  <Badge {...paymentStatus[status]} />
);
