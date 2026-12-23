import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Navigate, useSearchParams } from 'react-router';
import { api, forgetCsrfToken, unwrap } from '../../api/client.ts';
import { meQuery } from '../../api/queries.ts';
import { homeFor } from '../../app/session.tsx';
import { Alert } from '../../components/Alert.tsx';
import { Button } from '../../components/Button.tsx';
import { TextField } from '../../components/Field.tsx';
import ui from '../../components/ui.module.css';
import { formError, useFields } from '../../lib/useFields.ts';
import css from './auth.module.css';

/** Only addresses inside this app, so a link can't send people elsewhere after sign-in. */
export function safeNext(next: string | null): string | null {
  if (!next?.startsWith('/')) return null;
  const url = new URL(next, window.location.origin);
  return url.origin === window.location.origin ? url.pathname + url.search : null;
}

export function SignInPage() {
  const client = useQueryClient();
  const [params] = useSearchParams();
  const me = useQuery(meQuery);
  const { values, bind, onSubmit } = useFields({ email: '', password: '' }, (v) => ({
    ...(v.email.trim() ? {} : { email: 'Enter your email address.' }),
    ...(v.password ? {} : { password: 'Enter your password.' }),
  }));
  const signIn = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/auth/login', { body: values })),
    onSuccess: (person) => {
      // Nothing from an earlier person may stay in memory.
      client.clear();
      forgetCsrfToken();
      client.setQueryData(meQuery.queryKey, person);
    },
  });

  const person = signIn.data ?? me.data;
  if (person) return <Navigate replace to={safeNext(params.get('next')) ?? homeFor(person.role)} />;

  return (
    <main className={css.signIn}>
      <title>Sign in | ClaimsDesk</title>
      <h1>ClaimsDesk</h1>
      <p className="muted">Sign in with your staff account.</p>
      <form className={ui.form} noValidate onSubmit={onSubmit(() => signIn.mutate())}>
        <Alert message={formError(signIn.error)} />
        <TextField label="Email" type="email" autoComplete="username" field={bind('email')} />
        <TextField
          label="Password"
          type="password"
          autoComplete="current-password"
          field={bind('password')}
        />
        <Button type="submit" look="primary" busy={signIn.isPending} busyLabel="Signing in…">
          Sign in
        </Button>
      </form>
    </main>
  );
}
