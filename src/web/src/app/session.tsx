import { useQuery } from '@tanstack/react-query';
import { createContext, useContext, type ReactNode } from 'react';
import { Navigate, useLocation } from 'react-router';
import type { Schemas } from '../api/client.ts';
import { meQuery } from '../api/queries.ts';
import { Page } from '../components/Page.tsx';
import { QueryView } from '../components/States.tsx';

export type Me = Schemas['MeResponse'];

const MeContext = createContext<Me | null>(null);

// The hooks below sit beside the components that make them work.
export function useMe(): Me {
  const me = useContext(MeContext);
  if (!me) throw new Error('useMe needs RequireSession above it.');
  return me;
}

/** Sends signed-out people to sign-in, and back to this address afterwards. */
export function RequireSession({ children }: { children: ReactNode }) {
  const query = useQuery(meQuery);
  const location = useLocation();
  return (
    <QueryView query={query}>
      {(me) =>
        me ? (
          <MeContext value={me}>{children}</MeContext>
        ) : (
          <Navigate
            replace
            to={`/sign-in?next=${encodeURIComponent(location.pathname + location.search)}`}
          />
        )
      }
    </QueryView>
  );
}

/** For clarity only. The API refuses these requests whatever the page shows. */
export function RequireRole({ roles, children }: { roles: string[]; children: ReactNode }) {
  const me = useMe();
  if (roles.includes(me.role)) return children;
  return (
    <Page title="Not available">
      <p>Your role ({me.role}) doesn't include this page.</p>
    </Page>
  );
}

export const homeFor = (role: string) =>
  role === 'Admin' ? '/users' : role === 'Manager' ? '/overview' : '/claims?assignedTo=me';
