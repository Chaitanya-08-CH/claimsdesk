import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router';
import { api, unwrap, type Schemas } from '../../api/client.ts';
import { policiesQuery, useChange } from '../../api/queries.ts';
import { useAnnounce } from '../../app/notices.ts';
import { Alert } from '../../components/Alert.tsx';
import { Button } from '../../components/Button.tsx';
import { DataTable } from '../../components/DataTable.tsx';
import { TextArea, TextField } from '../../components/Field.tsx';
import { Money } from '../../components/Money.tsx';
import { Page } from '../../components/Page.tsx';
import { Panel } from '../../components/Panel.tsx';
import { Empty, QueryView } from '../../components/States.tsx';
import ui from '../../components/ui.module.css';
import { formatDay } from '../../lib/format.ts';
import { formError, lengthError, useFields } from '../../lib/useFields.ts';
import css from './claims.module.css';

type Policy = Schemas['PolicySummary'];

export function NewClaimPage() {
  const [policy, setPolicy] = useState<Policy | null>(null);
  return (
    <Page title="New claim">
      <Panel title="1. Find the policy" className={css.step}>
        {policy ? (
          <ChosenPolicy policy={policy} onChange={() => setPolicy(null)} />
        ) : (
          <PolicySearch onChoose={setPolicy} />
        )}
      </Panel>
      {policy && (
        <Panel title="2. Describe the loss" className={css.step}>
          <LossForm key={policy.id} policy={policy} />
        </Panel>
      )}
    </Page>
  );
}

const period = (policy: Policy) => `${formatDay(policy.startsOn)} to ${formatDay(policy.endsOn)}`;

const ChosenPolicy = ({ policy, onChange }: { policy: Policy; onChange: () => void }) => (
  <div className={ui.form}>
    <dl className={css.facts}>
      <dt>Policy</dt>
      <dd className="mono">{policy.policyNumber}</dd>
      <dt>Policyholder</dt>
      <dd>{policy.policyholderName}</dd>
      <dt>Type</dt>
      <dd>{policy.type}</dd>
      <dt>Covered</dt>
      <dd>{period(policy)}</dd>
      <dt>Coverage limit</dt>
      <dd>
        <Money amount={policy.coverageLimit} />
      </dd>
    </dl>
    <div className={ui.buttons}>
      <Button onClick={onChange}>Choose another policy</Button>
    </div>
  </div>
);

function PolicySearch({ onChoose }: { onChoose: (policy: Policy) => void }) {
  const [text, setText] = useState('');
  const [search, setSearch] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setSearch(text.trim()), 300);
    return () => clearTimeout(timer);
  }, [text]);
  const query = useQuery(policiesQuery(search));

  return (
    <>
      <TextField
        label="Policy number or policyholder"
        help="Type at least 2 characters. Up to 20 matches are shown."
        type="search"
        maxLength={100}
        field={{ value: text, error: undefined, onChange: setText, onBlur: () => undefined }}
      />
      {search.length >= 2 && (
        <div className={css.results}>
          <QueryView query={query} rows={4}>
            {(policies) =>
              policies.length === 0 ? (
                <Empty message="No policy matches. Check the spelling or search by policy number." />
              ) : (
                <DataTable
                  caption="Matching policies"
                  rows={policies}
                  rowKey={(policy) => policy.id}
                  columns={[
                    {
                      header: 'Policy',
                      cell: (p) => <span className="mono">{p.policyNumber}</span>,
                    },
                    { header: 'Policyholder', cell: (p) => p.policyholderName },
                    { header: 'Type', cell: (p) => p.type },
                    { header: 'Covered', cell: period },
                    {
                      header: 'Choose',
                      cell: (p) => (
                        <Button onClick={() => onChoose(p)} aria-label={`Choose ${p.policyNumber}`}>
                          Choose
                        </Button>
                      ),
                    },
                  ]}
                />
              )
            }
          </QueryView>
        </div>
      )}
    </>
  );
}

const today = () => new Date().toISOString().slice(0, 10);

/** Dates written YYYY-MM-DD compare correctly as text. */
function lossDateError(date: string, policy: Policy): string | undefined {
  if (!date) return 'Enter the date of the loss.';
  if (date > today()) return "The loss date can't be in the future.";
  if (date < policy.startsOn || date > policy.endsOn) return `The policy covers ${period(policy)}.`;
  return undefined;
}

function LossForm({ policy }: { policy: Policy }) {
  const navigate = useNavigate();
  const announce = useAnnounce();
  const { values, bind, onSubmit, showError } = useFields(
    { lossDate: '', description: '' },
    (v) => ({
      lossDate: lossDateError(v.lossDate, policy),
      description: lengthError(v.description, 10, 2000),
    }),
  );
  const register = useChange(() =>
    unwrap(api.POST('/api/v1/claims', { body: { ...values, policyId: policy.id } })),
  );
  const send = () =>
    register.mutate(undefined, {
      onSuccess: (claim) => {
        const path = `/claims/${claim.id}`;
        announce(`Claim ${claim.claimNumber} registered.`, path);
        void navigate(path);
      },
      onError: showError,
    });

  return (
    <form className={ui.form} noValidate onSubmit={onSubmit(send)}>
      <Alert message={formError(register.error)} />
      <TextField
        label="Loss date"
        type="date"
        min={policy.startsOn}
        max={policy.endsOn < today() ? policy.endsOn : today()}
        field={bind('lossDate')}
      />
      <TextArea
        label="What happened"
        help="10 to 2,000 characters."
        maxLength={2000}
        field={bind('description')}
      />
      <div className={ui.buttons}>
        <Button type="submit" look="primary" busy={register.isPending} busyLabel="Registering…">
          Register claim
        </Button>
      </div>
    </form>
  );
}
