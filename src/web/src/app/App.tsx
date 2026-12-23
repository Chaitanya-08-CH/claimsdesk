import type { ReactNode } from 'react';
import { Link, Navigate, Route, Routes } from 'react-router';
import { Page } from '../components/Page.tsx';
import { ApprovalsPage } from '../features/approvals/ApprovalsPage.tsx';
import { AccountPage } from '../features/auth/AccountPage.tsx';
import { SignInPage } from '../features/auth/SignInPage.tsx';
import { ClaimPage } from '../features/claims/ClaimPage.tsx';
import { ClaimsPage } from '../features/claims/ClaimsPage.tsx';
import { NewClaimPage } from '../features/claims/NewClaimPage.tsx';
import { OverviewPage } from '../features/overview/OverviewPage.tsx';
import { UsersPage } from '../features/users/UsersPage.tsx';
import { Layout } from './Layout.tsx';
import { homeFor, RequireRole, RequireSession, useMe } from './session.tsx';

const Home = () => <Navigate replace to={homeFor(useMe().role)} />;

const NotFound = () => (
  <Page title="Page not found">
    <p>
      There is nothing at this address. <Link to="/">Go to your start page</Link>
    </p>
  </Page>
);

const forRoles = (roles: string[], page: ReactNode) => (
  <RequireRole roles={roles}>{page}</RequireRole>
);

const team = ['Adjuster', 'Manager'];

export const App = () => (
  <Routes>
    <Route path="/sign-in" element={<SignInPage />} />
    <Route
      element={
        <RequireSession>
          <Layout />
        </RequireSession>
      }
    >
      <Route index element={<Home />} />
      <Route path="claims" element={forRoles(team, <ClaimsPage />)} />
      <Route path="claims/new" element={forRoles(team, <NewClaimPage />)} />
      <Route path="claims/:id" element={forRoles(team, <ClaimPage />)} />
      <Route path="approvals" element={forRoles(['Manager'], <ApprovalsPage />)} />
      <Route path="overview" element={forRoles(['Manager'], <OverviewPage />)} />
      <Route path="users" element={forRoles(['Admin'], <UsersPage />)} />
      <Route path="account" element={<AccountPage />} />
      <Route path="*" element={<NotFound />} />
    </Route>
  </Routes>
);
