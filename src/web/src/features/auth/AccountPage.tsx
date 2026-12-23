import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { api, forgetCsrfToken, unwrap } from '../../api/client.ts';
import { useAnnounce } from '../../app/notices.ts';
import { useMe } from '../../app/session.tsx';
import { Alert } from '../../components/Alert.tsx';
import { Button } from '../../components/Button.tsx';
import { TextField } from '../../components/Field.tsx';
import { Page } from '../../components/Page.tsx';
import { Panel } from '../../components/Panel.tsx';
import ui from '../../components/ui.module.css';
import { formatMoney } from '../../lib/format.ts';
import { formError, useFields } from '../../lib/useFields.ts';
import css from './auth.module.css';

export function AccountPage() {
  const me = useMe();
  // A new key gives an empty form after a successful change.
  const [version, setVersion] = useState(0);
  return (
    <Page title="Your account">
      <p>
        {me.displayName}, {me.role.toLowerCase()}, {me.email}
        {me.role === 'Adjuster' &&
          `. You can approve payments up to ${formatMoney(me.paymentLimit)} yourself.`}
      </p>
      <Panel title="Change password" className={css.account}>
        <PasswordForm key={version} onDone={() => setVersion(version + 1)} />
      </Panel>
    </Page>
  );
}

function PasswordForm({ onDone }: { onDone: () => void }) {
  const announce = useAnnounce();
  const { values, bind, onSubmit, showError } = useFields(
    { currentPassword: '', newPassword: '', repeated: '' },
    (v) => ({
      ...(v.currentPassword ? {} : { currentPassword: 'Enter your current password.' }),
      ...passwordError('newPassword', v.newPassword),
      ...(v.repeated === v.newPassword ? {} : { repeated: "The two new passwords don't match." }),
    }),
  );
  const change = useMutation({
    mutationFn: () =>
      unwrap(
        api.POST('/api/v1/auth/password', {
          body: { currentPassword: values.currentPassword, newPassword: values.newPassword },
        }),
      ),
    onSuccess: () => {
      forgetCsrfToken();
      announce('Password changed. Your other devices are signed out.');
      onDone();
    },
    onError: showError,
  });

  return (
    <form className={ui.form} noValidate onSubmit={onSubmit(() => change.mutate())}>
      <Alert message={formError(change.error)} />
      <TextField
        label="Current password"
        type="password"
        autoComplete="current-password"
        field={bind('currentPassword')}
      />
      <TextField
        label="New password"
        help="At least 12 characters. A few unrelated words work well."
        type="password"
        autoComplete="new-password"
        field={bind('newPassword')}
      />
      <TextField
        label="Repeat new password"
        type="password"
        autoComplete="new-password"
        field={bind('repeated')}
      />
      <div className={ui.buttons}>
        <Button type="submit" look="primary" busy={change.isPending}>
          Change password
        </Button>
      </div>
    </form>
  );
}

const passwordError = (field: string, password: string) =>
  password.length >= 12 && password.length <= 128 ? {} : { [field]: 'Use 12 to 128 characters.' };
