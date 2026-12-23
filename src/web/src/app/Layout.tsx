import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';
import { api, unwrap } from '../api/client.ts';
import { messageOf } from '../api/errors.ts';
import { approvalsQuery } from '../api/queries.ts';
import { Alert } from '../components/Alert.tsx';
import { Button } from '../components/Button.tsx';
import { IdleWarning } from './IdleWarning.tsx';
import css from './Layout.module.css';
import { NoticeContext, type Announce } from './notices.ts';
import { useMe } from './session.tsx';

const linksFor: Record<string, { to: string; label: string }[]> = {
  Adjuster: [
    { to: '/claims', label: 'Claims' },
    { to: '/claims/new', label: 'New claim' },
  ],
  Manager: [
    { to: '/overview', label: 'Overview' },
    { to: '/claims', label: 'Claims' },
    { to: '/claims/new', label: 'New claim' },
    { to: '/approvals', label: 'Approvals' },
  ],
  Admin: [{ to: '/users', label: 'Users' }],
};

export function Layout() {
  const me = useMe();
  const client = useQueryClient();
  const { pathname, key } = useLocation();
  const [openMenu, setOpenMenu] = useState<string | null>(null);
  const [notice, setNotice] = useState<{ message: string; path: string } | null>(null);
  const [signOutError, setSignOutError] = useState<string | null>(null);
  const waiting = useQuery({ ...approvalsQuery(1), enabled: me.role === 'Manager' });

  const announce = useCallback<Announce>(
    (message, path) => setNotice({ message, path: path ?? window.location.pathname }),
    [],
  );
  const shown = notice?.path === pathname ? notice.message : null;
  const isMenuOpen = openMenu === key; // Any navigation closes it.

  const signOut = async () => {
    try {
      // A late answer to a running request could renew the cookie we are about to drop.
      await client.cancelQueries();
      await unwrap(api.POST('/api/v1/auth/logout'));
      window.location.assign('/sign-in');
    } catch (error) {
      setSignOutError(messageOf(error));
    }
  };

  return (
    <NoticeContext value={announce}>
      <a className={css.skip} href="#main">
        Skip to content
      </a>
      <header className={css.bar}>
        <div className={css.inner}>
          <NavLink to="/" className={css.brand}>
            ClaimsDesk
          </NavLink>
          <button
            type="button"
            className={css.menu}
            aria-expanded={isMenuOpen}
            aria-controls="site-menu"
            onClick={() => setOpenMenu(isMenuOpen ? null : key)}
          >
            Menu
          </button>
          <nav id="site-menu" className={css.links} data-open={isMenuOpen} aria-label="Main">
            <ul>
              {(linksFor[me.role] ?? []).map(({ to, label }) => (
                <li key={to}>
                  <NavLink to={to} end className={css.link}>
                    {label}{' '}
                    {to === '/approvals' && waiting.data !== undefined && (
                      <span className={css.count}>
                        {waiting.data.total} <span className="visually-hidden">waiting</span>
                      </span>
                    )}
                  </NavLink>
                </li>
              ))}
            </ul>
            <NavLink to="/account" className={css.link}>
              {me.displayName}
            </NavLink>
            <button type="button" className={css.link} onClick={() => void signOut()}>
              Sign out
            </button>
          </nav>
        </div>
      </header>
      <IdleWarning />
      {/* Always in the page, because screen readers only announce changes inside a known region. */}
      <div className={css.notice} role="status">
        {shown && (
          <Alert tone="good" message={shown}>
            <Button look="text" onClick={() => setNotice(null)}>
              Dismiss
            </Button>
          </Alert>
        )}
      </div>
      <main id="main" tabIndex={-1} className={css.main}>
        <Alert message={signOutError} />
        <Outlet />
      </main>
    </NoticeContext>
  );
}
