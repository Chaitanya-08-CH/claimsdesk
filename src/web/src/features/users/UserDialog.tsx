import { useQueryClient } from '@tanstack/react-query';
import { api, unwrap, type Schemas } from '../../api/client.ts';
import { meQuery, useChange } from '../../api/queries.ts';
import { useAnnounce } from '../../app/notices.ts';
import { useMe } from '../../app/session.tsx';
import { Alert } from '../../components/Alert.tsx';
import { Button } from '../../components/Button.tsx';
import { Dialog } from '../../components/Dialog.tsx';
import { SelectField, TextField } from '../../components/Field.tsx';
import ui from '../../components/ui.module.css';
import { parseMoney } from '../../lib/money.ts';
import { formError, lengthError, useFields } from '../../lib/useFields.ts';

type User = Schemas['UserView'];

const roles = [
  { value: 'Adjuster', label: 'Adjuster' },
  { value: 'Manager', label: 'Manager' },
  { value: 'Admin', label: 'Admin' },
];

export function UserDialog({ user, onClose }: { user: User | null; onClose: () => void }) {
  const me = useMe();
  const client = useQueryClient();
  const announce = useAnnounce();
  const { values, bind, onSubmit, showError } = useFields(
    {
      displayName: user?.displayName ?? '',
      email: user?.email ?? '',
      role: user?.role ?? 'Adjuster',
      paymentLimit: user?.paymentLimit ?? '0.00',
      isActive: String(user?.isActive ?? true),
      password: '',
    },
    (v) => ({
      displayName: lengthError(v.displayName, 1, 100),
      email: /^\S+@\S+$/.test(v.email.trim())
        ? undefined
        : 'Enter an email address, such as name@example.com.',
      paymentLimit:
        v.role !== 'Adjuster' || parseMoney(v.paymentLimit)
          ? undefined
          : 'Enter an amount in dollars, such as 1000.00.',
      password:
        (user && v.password === '') || (v.password.length >= 12 && v.password.length <= 128)
          ? undefined
          : 'Use 12 to 128 characters.',
    }),
  );

  const save = useChange(() => {
    const shared = {
      displayName: values.displayName,
      role: values.role,
      paymentLimit: values.role === 'Adjuster' ? parseMoney(values.paymentLimit) : '0.00',
    };
    return user
      ? unwrap(
          api.PATCH('/api/v1/users/{id}', {
            params: { path: { id: user.id } },
            body: {
              ...shared,
              isActive: values.isActive === 'true',
              ...(values.password ? { password: values.password } : {}),
            },
          }),
        )
      : unwrap(
          api.POST('/api/v1/users', {
            body: { ...shared, email: values.email.trim(), password: values.password },
          }),
        );
  });
  const send = () =>
    save.mutate(undefined, {
      onSuccess: (saved) => {
        announce(user ? `${saved.displayName} saved.` : `${saved.displayName} added.`);
        onClose();
        // Changing your own account can change what you may see.
        if (saved.id === me.id) void client.invalidateQueries({ queryKey: meQuery.queryKey });
      },
      onError: showError,
    });

  return (
    <Dialog title={user ? `Edit ${user.displayName}` : 'Add user'} onClose={onClose}>
      <form className={ui.form} noValidate onSubmit={onSubmit(send)}>
        <Alert message={formError(save.error)} />
        <TextField label="Name" maxLength={100} field={bind('displayName')} />
        {!user && <TextField label="Email" type="email" autoComplete="off" field={bind('email')} />}
        <SelectField label="Role" options={roles} field={bind('role')} />
        {values.role === 'Adjuster' && (
          <TextField
            label="Payment limit in US dollars"
            help="Larger payments need a manager."
            inputMode="decimal"
            field={bind('paymentLimit')}
          />
        )}
        {user && (
          <SelectField
            label="Account"
            help="Deactivating signs the person out at once."
            options={[
              { value: 'true', label: 'Active' },
              { value: 'false', label: 'Deactivated' },
            ]}
            field={bind('isActive')}
          />
        )}
        <TextField
          label={user ? 'New password' : 'First password'}
          help={
            user
              ? 'Leave empty to keep the current one. A new one signs the person out and unlocks the account.'
              : 'At least 12 characters. The person can change it after signing in.'
          }
          type="password"
          autoComplete="new-password"
          field={bind('password')}
        />
        <div className={ui.buttons}>
          <Button type="submit" look="primary" busy={save.isPending}>
            {user ? 'Save changes' : 'Add user'}
          </Button>
          <Button onClick={onClose}>Cancel</Button>
        </div>
      </form>
    </Dialog>
  );
}
