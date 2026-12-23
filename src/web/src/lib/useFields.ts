import { useState, type FormEvent } from 'react';
import { ApiError } from '../api/errors.ts';

export interface FieldBinding {
  value: string;
  error: string | undefined;
  onChange: (value: string) => void;
  onBlur: () => void;
}

/**
 * Form state with one rule: check a field when it loses focus, check all on submit, and let the
 * server's answer win. Input is kept whatever happens.
 */
export function useFields<K extends string>(
  initial: Record<K, string>,
  validate: (values: Record<K, string>) => Partial<Record<K, string>>,
) {
  const [values, setValues] = useState(initial);
  const [touched, setTouched] = useState<Partial<Record<K, boolean>>>({});
  const [serverErrors, setServerErrors] = useState<Readonly<Record<string, string>>>({});
  const errors = validate(values);
  const names = Object.keys(initial) as K[];

  const bind = (name: K): FieldBinding => ({
    value: values[name],
    error: serverErrors[name] ?? (touched[name] ? errors[name] : undefined),
    onChange: (value) => {
      setValues((current) => ({ ...current, [name]: value }));
      setServerErrors((current) =>
        Object.fromEntries(Object.entries(current).filter(([field]) => field !== name)),
      );
    },
    onBlur: () => {
      // An untouched empty field is not a mistake yet.
      if (values[name] !== '') setTouched((current) => ({ ...current, [name]: true }));
    },
  });

  const onSubmit = (send: () => void) => (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = event.currentTarget;
    setTouched(Object.fromEntries(names.map((name) => [name, true])) as Record<K, boolean>);
    if (names.some((name) => errors[name])) {
      focusFirstError(form);
      return;
    }
    send();
  };

  /** Puts field messages beside their fields. */
  const showError = (error: unknown) => {
    if (error instanceof ApiError) setServerErrors(error.fields);
  };

  return { values, bind, onSubmit, showError };
}

const focusFirstError = (form: HTMLFormElement) => {
  // After React has rendered the messages.
  requestAnimationFrame(() => form.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
};

/** The message for a form's alert. Field errors are shown at the fields, so they only get a hint. */
export const formError = (error: unknown): string | null => {
  if (!error) return null;
  if (error instanceof ApiError) {
    return error.status === 422 ? 'Check the marked fields.' : error.message;
  }
  return 'Something went wrong. Try again.';
};

export const lengthError = (value: string, min: number, max: number): string | undefined => {
  const length = value.trim().length;
  if (length === 0) return 'This field is required.';
  if (length < min) return `Write at least ${min} characters.`;
  if (length > max) return `Use at most ${max} characters.`;
  return undefined;
};
