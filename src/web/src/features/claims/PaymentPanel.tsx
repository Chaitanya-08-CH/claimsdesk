import { useRef, useState } from 'react';
import { Link } from 'react-router';
import { api, unwrap, type Schemas } from '../../api/client.ts';
import { useChange } from '../../api/queries.ts';
import { useAnnounce } from '../../app/notices.ts';
import { useMe } from '../../app/session.tsx';
import { Alert } from '../../components/Alert.tsx';
import { PaymentBadge } from '../../components/Badge.tsx';
import { Button } from '../../components/Button.tsx';
import { TextField } from '../../components/Field.tsx';
import { Money } from '../../components/Money.tsx';
import { Panel } from '../../components/Panel.tsx';
import ui from '../../components/ui.module.css';
import { formatDateTime, formatMoney } from '../../lib/format.ts';
import { personName } from '../../lib/labels.ts';
import { isMoreThan, isZero, parseMoney } from '../../lib/money.ts';
import { formError, lengthError, useFields } from '../../lib/useFields.ts';
import css from './claims.module.css';

type Claim = Schemas['ClaimDetail'];
type Payment = Schemas['PaymentView'];

export function PaymentPanel({ claim }: { claim: Claim }) {
  const me = useMe();
  const [isOpen, setIsOpen] = useState(false);
  const canRequest = claim.actions.requestPayment?.available ?? false;
  return (
    <Panel title="Payments">
      <dl className={css.ledger}>
        <dt>Coverage limit</dt>
        <dd>
          <Money amount={claim.policy.coverageLimit} />
        </dd>
        <dt>Approved</dt>
        <dd>
          <Money amount={claim.approvedTotal} />
        </dd>
        <dt>Waiting for approval</dt>
        <dd>
          <Money amount={claim.pendingTotal} />
        </dd>
        <dt className={css.sum}>Left to pay</dt>
        <dd className={css.sum}>
          <Money amount={claim.remainingCoverage} />
        </dd>
      </dl>
      {canRequest &&
        (isOpen ? (
          <PaymentForm claim={claim} onClose={() => setIsOpen(false)} />
        ) : (
          <div className={css.request}>
            <Button onClick={() => setIsOpen(true)}>Request payment</Button>
          </div>
        ))}
      {claim.payments.length === 0 ? (
        <p className={css.payments}>No payments yet.</p>
      ) : (
        <ul className={css.payments} aria-label="Payment list">
          {claim.payments.map((payment) => (
            <PaymentRow key={payment.id} payment={payment} />
          ))}
        </ul>
      )}
      {me.role === 'Manager' && !isZero(claim.pendingTotal) && (
        <p>
          <Link to="/approvals">Go to approvals</Link>
        </p>
      )}
    </Panel>
  );
}

function decisionText(payment: Payment): string {
  if (!payment.decidedAt) return '';
  const when = formatDateTime(payment.decidedAt);
  if (!payment.decidedBy) return `Approved within the adjuster's limit, ${when}`;
  return `${payment.status} by ${personName(payment.decidedBy)}, ${when}`;
}

const PaymentRow = ({ payment }: { payment: Payment }) => (
  <li>
    <div className={css.row}>
      <strong>{payment.payee}</strong>
      <strong>
        <Money amount={payment.amount} />
      </strong>
    </div>
    <div className={css.row}>
      <span>{payment.reason}</span>
      <PaymentBadge status={payment.status} />
    </div>
    <p className="small muted">
      Requested by {personName(payment.requestedBy)}, {formatDateTime(payment.requestedAt)}
    </p>
    {payment.decidedAt && <p className="small muted">{decisionText(payment)}</p>}
    {payment.rejectionReason && <p className="small">Reason: {payment.rejectionReason}</p>}
  </li>
);

function amountError(input: string, remaining: string): string | undefined {
  if (!input.trim()) return 'Enter an amount.';
  const amount = parseMoney(input);
  if (!amount) return 'Enter an amount in dollars, such as 1250.00.';
  if (isZero(amount)) return 'The amount must be more than zero.';
  if (isMoreThan(amount, remaining)) return `Only ${formatMoney(remaining)} is left on this claim.`;
  return undefined;
}

function PaymentForm({ claim, onClose }: { claim: Claim; onClose: () => void }) {
  const me = useMe();
  const announce = useAnnounce();
  const { values, bind, onSubmit, showError } = useFields(
    { payee: '', amount: '', reason: '' },
    (v) => ({
      payee: lengthError(v.payee, 1, 150),
      amount: amountError(v.amount, claim.remainingCoverage),
      reason: lengthError(v.reason, 1, 500),
    }),
  );
  const amount = parseMoney(values.amount);
  const needsApproval = amount !== null && isMoreThan(amount, me.paymentLimit);

  // The same content sent again, after a lost connection, must not pay twice.
  const lastSent = useRef({ body: '', key: '' });
  const request = useChange((body: Schemas['RequestPaymentRequest']) => {
    const text = JSON.stringify(body);
    if (lastSent.current.body !== text) {
      lastSent.current = { body: text, key: crypto.randomUUID() };
    }
    return unwrap(
      api.POST('/api/v1/claims/{id}/payments', {
        params: { path: { id: claim.id }, header: { 'Idempotency-Key': lastSent.current.key } },
        body,
      }),
    );
  });
  const send = () =>
    request.mutate(
      { payee: values.payee.trim(), amount, reason: values.reason.trim() },
      {
        onSuccess: (payment) => {
          announce(
            payment.status === 'Approved'
              ? `Payment of ${formatMoney(payment.amount)} approved.`
              : `Payment of ${formatMoney(payment.amount)} sent for approval.`,
          );
          onClose();
        },
        onError: showError,
      },
    );

  return (
    <form
      className={`${ui.form} ${css.request}`}
      aria-label="Request payment"
      noValidate
      onSubmit={onSubmit(send)}
    >
      <Alert message={formError(request.error)} />
      <TextField label="Payee" maxLength={150} field={bind('payee')} />
      <TextField
        label="Amount in US dollars"
        help={`${formatMoney(claim.remainingCoverage)} is left on this claim.`}
        inputMode="decimal"
        field={bind('amount')}
      />
      <div role="status">
        {needsApproval && !bind('amount').error && (
          <p>
            This needs manager approval, because it is over your limit of{' '}
            {formatMoney(me.paymentLimit)}.
          </p>
        )}
      </div>
      <TextField label="Reason" maxLength={500} field={bind('reason')} />
      <div className={ui.buttons}>
        <Button type="submit" look="primary" busy={request.isPending} busyLabel="Sending…">
          {needsApproval ? 'Send for approval' : 'Approve payment'}
        </Button>
        <Button onClick={onClose}>Cancel</Button>
      </div>
    </form>
  );
}
