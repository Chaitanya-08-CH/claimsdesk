import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { api, unwrap } from '../../api/client.ts';
import { notesQuery, useChange } from '../../api/queries.ts';
import { useAnnounce } from '../../app/notices.ts';
import { Alert } from '../../components/Alert.tsx';
import { Button } from '../../components/Button.tsx';
import { TextArea } from '../../components/Field.tsx';
import { Panel } from '../../components/Panel.tsx';
import { QueryView } from '../../components/States.tsx';
import ui from '../../components/ui.module.css';
import { formatDateTime } from '../../lib/format.ts';
import { personName } from '../../lib/labels.ts';
import { formError, lengthError, useFields } from '../../lib/useFields.ts';
import css from './claims.module.css';

export function NotesPanel({ claimId }: { claimId: string }) {
  const notes = useQuery(notesQuery(claimId));
  const [version, setVersion] = useState(0);
  return (
    <Panel title="Notes">
      <NoteForm key={version} claimId={claimId} onSaved={() => setVersion(version + 1)} />
      <QueryView query={notes} rows={3}>
        {(items) =>
          items.length === 0 ? (
            <p className={css.notes}>No notes yet.</p>
          ) : (
            <ul className={css.notes} aria-label="Note list">
              {items.map((note) => (
                <li key={note.id}>
                  <p className={css.prose}>{note.body}</p>
                  <p className="small muted">
                    {personName(note.author)}, {formatDateTime(note.createdAt)}
                  </p>
                </li>
              ))}
            </ul>
          )
        }
      </QueryView>
    </Panel>
  );
}

function NoteForm({ claimId, onSaved }: { claimId: string; onSaved: () => void }) {
  const announce = useAnnounce();
  const { values, bind, onSubmit, showError } = useFields({ body: '' }, (v) => ({
    body: lengthError(v.body, 1, 4000),
  }));
  const add = useChange(() =>
    unwrap(
      api.POST('/api/v1/claims/{id}/notes', { params: { path: { id: claimId } }, body: values }),
    ),
  );
  const send = () =>
    add.mutate(undefined, {
      onSuccess: () => {
        announce('Note added.');
        onSaved();
      },
      onError: showError,
    });
  return (
    <form className={ui.form} noValidate onSubmit={onSubmit(send)}>
      <Alert message={formError(add.error)} />
      <TextArea
        label="New note"
        help="Notes can't be changed or deleted later."
        maxLength={4000}
        field={bind('body')}
      />
      <div className={ui.buttons}>
        <Button type="submit" busy={add.isPending}>
          Add note
        </Button>
      </div>
    </form>
  );
}
