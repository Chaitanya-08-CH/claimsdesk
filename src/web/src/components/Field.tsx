import { useId, type ReactNode } from 'react';
import type { FieldBinding } from '../lib/useFields.ts';
import ui from './ui.module.css';

interface Common {
  label: string;
  help?: ReactNode;
  field: FieldBinding;
}

interface ControlProps {
  id: string;
  className: string | undefined;
  value: string;
  onChange: (event: { target: { value: string } }) => void;
  onBlur: () => void;
  'aria-invalid': boolean;
  'aria-describedby': string | undefined;
}

function Field({
  label,
  help,
  field,
  children,
}: Common & { children: (control: ControlProps) => ReactNode }) {
  const id = useId();
  const described = [help ? `${id}-help` : null, field.error ? `${id}-error` : null].filter(
    Boolean,
  );
  return (
    <div className={ui.field}>
      <label htmlFor={id}>{label}</label>
      {help && (
        <p id={`${id}-help`} className={ui.help}>
          {help}
        </p>
      )}
      {children({
        id,
        className: ui.control,
        value: field.value,
        onChange: (event) => field.onChange(event.target.value),
        onBlur: field.onBlur,
        'aria-invalid': Boolean(field.error),
        'aria-describedby': described.join(' ') || undefined,
      })}
      {field.error && (
        <p id={`${id}-error`} className={ui.error}>
          {field.error}
        </p>
      )}
    </div>
  );
}

interface TextProps extends Common {
  type?: 'text' | 'email' | 'password' | 'date' | 'search';
  autoComplete?: string;
  inputMode?: 'decimal';
  min?: string;
  max?: string;
  maxLength?: number;
}

export const TextField = ({ label, help, field, type = 'text', ...input }: TextProps) => (
  <Field label={label} help={help} field={field}>
    {(control) => <input {...control} {...input} type={type} />}
  </Field>
);

export const TextArea = ({ maxLength, ...common }: Common & { maxLength?: number }) => (
  <Field {...common}>{(control) => <textarea {...control} maxLength={maxLength} />}</Field>
);

export const SelectField = ({
  options,
  ...common
}: Common & { options: { value: string; label: string }[] }) => (
  <Field {...common}>
    {(control) => (
      <select {...control}>
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
    )}
  </Field>
);
