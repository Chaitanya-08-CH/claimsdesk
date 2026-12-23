import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { adjuster, claim, manager, problem, renderApp } from '../test/render.tsx';

const claimRoutes = {
  'GET /auth/me': { body: adjuster },
  'GET /claims/c1': { body: claim, headers: { ETag: '"7"' } },
  'GET /claims/c1/notes': { body: [] },
  'GET /claims/c1/events': { body: [] },
};
const emptyList = { items: [], page: 1, pageSize: 25, total: 0 };

describe('sign-in', () => {
  it('returns to the page that asked for it', async () => {
    renderApp('/claims?status=New', {
      'GET /auth/me': problem(401, 'not_signed_in', 'Sign in to continue.'),
      'POST /auth/login': { body: adjuster },
      'GET /claims': { body: emptyList },
    });
    await userEvent.type(await screen.findByLabelText('Email'), 'dana@claimsdesk.example');
    await userEvent.type(screen.getByLabelText('Password'), 'secret');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('heading', { name: 'Claims' })).toBeTruthy();
    expect(screen.getByLabelText<HTMLSelectElement>('Status').value).toBe('New');
  });

  it('keeps the email and shows why it failed', async () => {
    renderApp('/sign-in', {
      'GET /auth/me': problem(401, 'not_signed_in', 'Sign in to continue.'),
      'POST /auth/login': problem(401, 'sign_in_failed', 'The email or password is wrong.'),
    });
    await userEvent.type(await screen.findByLabelText('Email'), 'dana@claimsdesk.example');
    await userEvent.type(screen.getByLabelText('Password'), 'wrong');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect((await screen.findByRole('alert')).textContent).toContain('wrong');
    expect(screen.getByLabelText<HTMLInputElement>('Email').value).toBe('dana@claimsdesk.example');
  });
});

describe('claims list', () => {
  it('offers to clear filters when nothing matches', async () => {
    const { sent } = renderApp('/claims?status=Denied&page=3', {
      'GET /auth/me': { body: adjuster },
      'GET /claims': { body: emptyList },
    });
    await userEvent.click(await screen.findByRole('button', { name: 'Clear filters' }));

    await waitFor(() => expect(sent.at(-1)?.path).toBe('/claims?page=1&pageSize=25'));
  });

  it('shows an error with a way to try again', async () => {
    let calls = 0;
    renderApp('/claims', {
      'GET /auth/me': { body: adjuster },
      'GET /claims': () =>
        ++calls === 1
          ? problem(422, 'validation_failed', 'Some fields need attention.')
          : { body: emptyList },
    });
    await userEvent.click(await screen.findByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('No claims match these filters.')).toBeTruthy();
  });
});

describe('claim page', () => {
  it('shows only what this person can do, and explains a block', async () => {
    renderApp('/claims/c1', claimRoutes);

    const panel = await screen.findByRole('region', { name: 'Next step' });
    expect(within(panel).getByRole('button', { name: 'Deny claim' })).toBeTruthy();
    expect(within(panel).queryByRole('button', { name: 'Settle claim' })).toBeNull();
    expect(panel.textContent).toContain('A claim needs at least one approved payment.');
    expect(within(panel).queryByRole('button', { name: 'Assign' })).toBeNull();
  });

  it('sends the version it was looking at and offers a reload after a conflict', async () => {
    const { sent } = renderApp('/claims/c1', {
      ...claimRoutes,
      'POST /claims/c1/deny': problem(412, 'edit_conflict', 'Someone changed this claim.'),
    });
    await userEvent.click(await screen.findByRole('button', { name: 'Deny claim' }));
    const dialog = screen.getByRole('dialog', { name: 'Deny claim' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Deny claim' }));
    expect(within(dialog).getByText('This field is required.')).toBeTruthy();
    await userEvent.type(within(dialog).getByLabelText('Reason'), 'Wear and tear is not covered.');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Deny claim' }));

    expect(await within(dialog).findByRole('button', { name: 'Reload claim' })).toBeTruthy();
    const request = sent.find((r) => r.method === 'POST');
    expect(request?.headers.get('If-Match')).toBe('"7"');
    expect(request?.headers.get('X-CSRF-TOKEN')).toBe('csrf-token');
  });
});

describe('payment form', () => {
  const open = async () => {
    await userEvent.click(await screen.findByRole('button', { name: 'Request payment' }));
    return within(screen.getByRole('form', { name: 'Request payment' }));
  };

  it('says a manager is needed as soon as the amount passes the limit', async () => {
    renderApp('/claims/c1', claimRoutes);
    const form = await open();
    const amount = form.getByLabelText('Amount in US dollars');

    await userEvent.type(amount, '1000.00');
    expect(form.getByRole('button', { name: 'Approve payment' })).toBeTruthy();
    await userEvent.clear(amount);
    await userEvent.type(amount, '1,000.01');
    expect(form.getByText(/This needs manager approval/)).toBeTruthy();
    expect(form.getByRole('button', { name: 'Send for approval' })).toBeTruthy();
    await userEvent.clear(amount);
    await userEvent.type(amount, '5000.01');
    await userEvent.tab();
    expect(form.getByText('Only $5,000.00 is left on this claim.')).toBeTruthy();
  });

  it('reuses its key after a lost connection and takes a new one when the content changes', async () => {
    const { sent } = renderApp('/claims/c1', {
      ...claimRoutes,
      'POST /claims/c1/payments': 'offline',
    });
    const form = await open();
    await userEvent.type(form.getByLabelText('Payee'), 'Capitol Auto Body');
    await userEvent.type(form.getByLabelText('Amount in US dollars'), '$1,250.5');
    await userEvent.type(form.getByLabelText('Reason'), 'Repair');
    const button = () => form.findByRole('button', { name: 'Send for approval' });
    await userEvent.click(await button());
    expect((await form.findByRole('alert')).textContent).toContain("can't be reached");
    await userEvent.click(await button());
    await form.findByRole('alert');
    await userEvent.type(form.getByLabelText('Reason'), ' work');
    await userEvent.click(await button());

    const posts = () => sent.filter((r) => r.method === 'POST');
    await waitFor(() => expect(posts()).toHaveLength(3));
    const keys = posts().map((r) => r.headers.get('Idempotency-Key'));
    expect(keys[0]).toBeTruthy();
    expect(keys[1]).toBe(keys[0]);
    expect(keys[2]).not.toBe(keys[0]);
    expect(posts()[0]?.body).toMatchObject({ amount: '1250.50' });
  });
});

describe('roles', () => {
  it('shows a manager the approval count, and an adjuster no manager pages', async () => {
    renderApp('/users', {
      'GET /auth/me': { body: manager },
      'GET /payments': { body: { ...emptyList, total: 4 } },
    });

    expect(await screen.findByRole('link', { name: /Approvals\s*4 waiting/ })).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Not available' })).toBeTruthy();
  });
});
