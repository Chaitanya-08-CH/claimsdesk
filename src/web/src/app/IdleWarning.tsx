import { useEffect, useState } from 'react';
import { api, getLastResponseAt, unwrap } from '../api/client.ts';
import { messageOf } from '../api/errors.ts';
import { Alert } from '../components/Alert.tsx';
import { Button } from '../components/Button.tsx';
import css from './Layout.module.css';

const WARN_AFTER = 25 * 60_000;

/** Warns 5 minutes before an idle session ends, so typed text isn't lost. */
export function IdleWarning() {
  const [isWarning, setIsWarning] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const timer = setInterval(
      () => setIsWarning(Date.now() - getLastResponseAt() >= WARN_AFTER),
      15_000,
    );
    return () => clearInterval(timer);
  }, []);

  if (!isWarning) return null;
  const stay = async () => {
    try {
      await unwrap(api.GET('/api/v1/auth/me'));
      setIsWarning(false);
      setError(null);
    } catch (problem) {
      setError(messageOf(problem));
    }
  };
  return (
    <div className={css.notice}>
      <Alert
        tone="warn"
        message={error ?? "You'll be signed out soon because nothing has happened for 25 minutes."}
      >
        <Button onClick={() => void stay()}>Stay signed in</Button>
      </Alert>
    </div>
  );
}
