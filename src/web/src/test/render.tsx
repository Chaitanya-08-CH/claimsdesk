import { QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { vi } from 'vitest';
import { forgetCsrfToken } from '../api/client.ts';
import { createQueryClient } from '../api/queries.ts';
import { App } from '../app/App.tsx';

export interface SentRequest {
  method: string;
  path: string;
  headers: Headers;
  body: unknown;
}

type Answer = { status?: number; body?: unknown; headers?: Record<string, string> } | 'offline';
type Routes = Record<string, Answer | ((request: SentRequest) => Answer)>;

/** Runs the whole app against canned API answers, keyed by "METHOD /path". */
export function renderApp(address: string, routes: Routes) {
  const sent: SentRequest[] = [];
  const answers: Routes = {
    'GET /auth/csrf': { body: { token: 'csrf-token' } },
    ...routes,
  };
  vi.stubGlobal('fetch', async (request: Request) => {
    const url = new URL(request.url);
    const text = await request.text();
    const entry: SentRequest = {
      method: request.method,
      path: url.pathname.replace('/api/v1', '') + url.search,
      headers: request.headers,
      body: text ? (JSON.parse(text) as unknown) : undefined,
    };
    sent.push(entry);
    const route =
      answers[`${entry.method} ${entry.path}`] ??
      answers[`${entry.method} ${entry.path.split('?')[0]}`];
    const answer = typeof route === 'function' ? route(entry) : route;
    if (answer === 'offline') throw new TypeError('Failed to fetch');
    if (!answer) throw new Error(`No answer for ${entry.method} ${entry.path}`);
    const { status = 200, body, headers } = answer;
    return new Response(body === undefined ? null : JSON.stringify(body), {
      status,
      headers: { 'Content-Type': 'application/json', ...headers },
    });
  });
  forgetCsrfToken();
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter initialEntries={[address]}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
  return { sent };
}

export const problem = (status: number, code: string, title: string, errors?: object): Answer => ({
  status,
  body: { type: 'about:blank', title, status, code, traceId: 'trace-1', errors },
});

export const adjuster = {
  id: 'a1',
  email: 'dana@claimsdesk.example',
  displayName: 'Dana Whitfield',
  role: 'Adjuster',
  paymentLimit: '1000.00',
};
export const manager = {
  id: 'm1',
  email: 'helen@claimsdesk.example',
  displayName: 'Helen Brandt',
  role: 'Manager',
  paymentLimit: '0.00',
};
const dana = { id: 'a1', displayName: 'Dana Whitfield', isActive: true };

export const claim = {
  id: 'c1',
  claimNumber: 'CLM-2026-000042',
  type: 'Auto',
  status: 'InReview',
  lossDate: '2026-12-01',
  description: 'Rear-ended at a red light.',
  policy: {
    policyNumber: 'AUT-10000',
    policyholderName: 'Maya Delgado',
    startsOn: '2026-01-01',
    endsOn: '2026-12-31',
    coverageLimit: '5000.00',
  },
  owner: dana,
  registeredBy: dana,
  registeredAt: '2026-12-02T15:00:00Z',
  finishedAt: null,
  denialReason: null,
  payments: [],
  approvedTotal: '0.00',
  pendingTotal: '0.00',
  remainingCoverage: '5000.00',
  actions: {
    assign: null,
    start: null,
    settle: { available: false, blockedReason: 'A claim needs at least one approved payment.' },
    deny: { available: true, blockedReason: null },
    reopen: null,
    requestPayment: { available: true, blockedReason: null },
  },
};
