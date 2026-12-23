import type { ReactNode } from 'react';
import { ApiError } from '../api/errors.ts';
import { lengthError, useFields } from '../lib/useFields.ts';
import { Button } from './Button.tsx';
import { TextArea } from './Field.tsx';
import ui from './ui.module.css';

interface Props {
  help: string;
  action: string;
  look: 'primary' | 'danger';
  busy: boolean;
  error: unknown;
  alert: ReactNode;
  onCancel: () => void;
  onSend: (reason: string) => void;
}

/** Used to deny, reopen and reject, which all need the same kind of reason. */
export function ReasonForm({ help, action, look, busy, error, alert, onCancel, onSend }: Props) {
  const { values, bind, onSubmit } = useFields({ reason: '' }, (v) => ({
    reason: lengthError(v.reason, 10, 500),
  }));
  const field = bind('reason');
  const serverMessage = error instanceof ApiError ? error.fields.reason : undefined;
  return (
    <form className={ui.form} noValidate onSubmit={onSubmit(() => onSend(values.reason))}>
      {alert}
      <TextArea
        label="Reason"
        help={`${help} 10 to 500 characters.`}
        maxLength={500}
        field={{ ...field, error: field.error ?? serverMessage }}
      />
      <div className={ui.buttons}>
        <Button type="submit" look={look} busy={busy}>
          {action}
        </Button>
        <Button onClick={onCancel}>Cancel</Button>
      </div>
    </form>
  );
}
