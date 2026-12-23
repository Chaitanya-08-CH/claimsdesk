import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import type { Schemas } from '../../api/client.ts';
import { ApiError } from '../../api/errors.ts';
import {
  adjustersQuery,
  changeClaim,
  claimQuery,
  useChange,
  type ClaimAction,
  type ClaimWithTag,
} from '../../api/queries.ts';
import { useAnnounce } from '../../app/notices.ts';
import { useMe } from '../../app/session.tsx';
import { Alert } from '../../components/Alert.tsx';
import { Button } from '../../components/Button.tsx';
import { Dialog } from '../../components/Dialog.tsx';
import { SelectField } from '../../components/Field.tsx';
import { Panel } from '../../components/Panel.tsx';
import { ReasonForm } from '../../components/ReasonForm.tsx';
import { Empty, QueryView } from '../../components/States.tsx';
import ui from '../../components/ui.module.css';
import { formError, useFields } from '../../lib/useFields.ts';
import css from './claims.module.css';

type Kind = ClaimAction['kind'];
type Look = 'primary' | 'secondary' | 'danger';

const buttons: { kind: Kind; label: string; look: Look }[] = [
  { kind: 'start', label: 'Start review', look: 'primary' },
  { kind: 'settle', label: 'Settle claim', look: 'primary' },
  { kind: 'assign', label: 'Assign', look: 'primary' },
  { kind: 'reopen', label: 'Reopen claim', look: 'secondary' },
  { kind: 'deny', label: 'Deny claim', look: 'secondary' },
];

const done: Record<Kind, string> = {
  start: 'Review started.',
  settle: 'Claim settled.',
  deny: 'Claim denied.',
  reopen: 'Claim reopened.',
  assign: 'Claim assigned.',
};

/** Sentence for someone who can look but not act. */
function nobodysTurn(claim: Schemas['ClaimDetail'], myId: string): string {
  if (!claim.owner) return 'This claim is waiting for a manager to assign it.';
  if (claim.status === 'Settled' || claim.status === 'Denied') {
    return `This claim is ${claim.status.toLowerCase()}. A manager can reopen it.`;
  }
  return claim.owner.id === myId
    ? 'There is nothing to do on this claim now.'
    : `Only ${claim.owner.displayName} can work on this claim.`;
}

export function ActionPanel({ current: { claim, etag } }: { current: ClaimWithTag }) {
  const me = useMe();
  const client = useQueryClient();
  const announce = useAnnounce();
  const [open, setOpen] = useState<Kind | null>(null);
  const change = useChange((action: ClaimAction) => changeClaim(claim.id, etag, action));

  const send = (action: ClaimAction) =>
    change.mutate(action, {
      onSuccess: (saved) => {
        client.setQueryData(claimQuery(claim.id).queryKey, saved);
        setOpen(null);
        announce(done[action.kind]);
      },
    });
  const press = (kind: Kind) => {
    change.reset();
    if (kind === 'start' || kind === 'settle') send({ kind });
    else setOpen(kind);
  };
  const close = () => {
    change.reset();
    setOpen(null);
  };
  const reload = async () => {
    await client.refetchQueries({ queryKey: claimQuery(claim.id).queryKey });
    close();
  };

  const offered = buttons.filter(({ kind }) => claim.actions[kind]);
  const blocked = offered.filter(({ kind }) => !claim.actions[kind]?.available);
  const hasConflict = change.error instanceof ApiError && change.error.status === 412;
  const error = (
    <Alert message={formError(change.error)}>
      {hasConflict && <Button onClick={() => void reload()}>Reload claim</Button>}
    </Alert>
  );

  return (
    <Panel title="Next step">
      {offered.length === 0 && <p>{nobodysTurn(claim, me.id)}</p>}
      {!open && change.error && error}
      <div className={ui.buttons}>
        {offered
          .filter(({ kind }) => claim.actions[kind]?.available)
          .map(({ kind, label, look }) => (
            <Button
              key={kind}
              look={look}
              onClick={() => press(kind)}
              busy={change.isPending && change.variables.kind === kind}
            >
              {kind === 'assign' && claim.owner ? 'Change owner' : label}
            </Button>
          ))}
      </div>
      {blocked.length > 0 && (
        <ul className={css.blocked}>
          {blocked.map(({ kind, label }) => (
            <li key={kind}>
              <strong>{label}:</strong> {claim.actions[kind]?.blockedReason}
            </li>
          ))}
        </ul>
      )}
      {open === 'assign' && (
        <Dialog title={claim.owner ? 'Change owner' : 'Assign claim'} onClose={close}>
          <AssignForm
            ownerId={claim.owner?.id ?? ''}
            busy={change.isPending}
            alert={error}
            onCancel={close}
            onSend={(userId) => send({ kind: 'assign', userId })}
          />
        </Dialog>
      )}
      {(open === 'deny' || open === 'reopen') && (
        <Dialog title={open === 'deny' ? 'Deny claim' : 'Reopen claim'} onClose={close}>
          <ReasonForm
            help={
              open === 'deny'
                ? 'Say why the claim is not covered. It stays in the history.'
                : 'Say why the claim needs another look. It stays in the history.'
            }
            action={open === 'deny' ? 'Deny claim' : 'Reopen claim'}
            look={open === 'deny' ? 'danger' : 'primary'}
            busy={change.isPending}
            error={change.error}
            alert={error}
            onCancel={close}
            onSend={(reason) => send({ kind: open, reason })}
          />
        </Dialog>
      )}
    </Panel>
  );
}

interface AssignProps {
  ownerId: string;
  busy: boolean;
  alert: React.ReactNode;
  onCancel: () => void;
  onSend: (userId: string) => void;
}

function AssignForm({ ownerId, busy, alert, onCancel, onSend }: AssignProps) {
  const adjusters = useQuery(adjustersQuery);
  const { values, bind, onSubmit } = useFields({ userId: '' }, (v) => ({
    ...(v.userId ? {} : { userId: 'Choose an adjuster.' }),
  }));
  return (
    <form className={ui.form} noValidate onSubmit={onSubmit(() => onSend(values.userId))}>
      {alert}
      <QueryView query={adjusters} rows={2}>
        {(people) => {
          const others = people.filter((person) => person.id !== ownerId);
          return others.length === 0 ? (
            <Empty message="There is no other active adjuster. An admin can add one." />
          ) : (
            <SelectField
              label="Adjuster"
              field={bind('userId')}
              options={[
                { value: '', label: 'Choose…' },
                ...others.map((person) => ({ value: person.id, label: person.displayName })),
              ]}
            />
          );
        }}
      </QueryView>
      <div className={ui.buttons}>
        <Button type="submit" look="primary" busy={busy}>
          Assign
        </Button>
        <Button onClick={onCancel}>Cancel</Button>
      </div>
    </form>
  );
}
