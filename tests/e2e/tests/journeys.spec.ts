import { expect, test } from '@playwright/test';
import { assign, fillPayment, openAs, openClaim, registerClaim, signIn } from './support.ts';

test('a claim goes from registered to settled', async ({ browser }) => {
  const dana = await openAs(browser, 'dana');
  const helen = await openAs(browser, 'helen');
  const status = dana.getByRole('main');

  // Register.
  const claimNumber = await registerClaim(dana);
  await expect(dana.getByText(`Claim ${claimNumber} registered.`)).toBeVisible();

  // Work.
  await openClaim(helen, claimNumber);
  await assign(helen, 'Dana Whitfield');
  await openClaim(dana, claimNumber);
  await dana.getByRole('button', { name: 'Start review' }).click();
  await expect(status.getByText('In review', { exact: true }).first()).toBeVisible();
  await dana.getByLabel('New note').fill('Called the policyholder.');
  await dana.getByRole('button', { name: 'Add note' }).click();
  await expect(dana.getByText('Called the policyholder.')).toBeVisible();
  await expect(dana.getByText('A claim needs at least one approved payment')).toBeVisible();

  // A payment within the limit is approved at once. A larger one waits.
  let form = await fillPayment(dana, '1000.00');
  await form.getByRole('button', { name: 'Approve payment' }).click();
  await expect(dana.getByRole('list', { name: 'Payment list' })).toContainText('Approved');
  form = await fillPayment(dana, '1000.01');
  await expect(form.getByText('This needs manager approval')).toBeVisible();
  await form.getByRole('button', { name: 'Send for approval' }).click();
  await expect(dana.getByRole('list', { name: 'Payment list' })).toContainText('$1,000.01');
  await expect(dana.getByRole('button', { name: 'Settle claim' })).toBeHidden();

  // Approve.
  await helen.getByRole('link', { name: /^Approvals/ }).click();
  await helen.getByRole('button', { name: `Approve $1,000.01 on ${claimNumber}` }).click();
  await helen.getByRole('dialog').getByRole('button', { name: 'Approve payment' }).click();
  await expect(helen.getByRole('dialog')).toBeHidden();
  await expect(helen.getByRole('link', { name: claimNumber })).toBeHidden();

  // Finish, then reopen.
  await dana.reload();
  await dana.getByRole('button', { name: 'Settle claim' }).click();
  await expect(status.getByText('Settled', { exact: true }).first()).toBeVisible();
  await openClaim(helen, claimNumber);
  await helen.getByRole('button', { name: 'Reopen claim' }).click();
  await helen.getByRole('dialog').getByLabel('Reason').fill('New invoice arrived.');
  await helen.getByRole('dialog').getByRole('button', { name: 'Reopen claim' }).click();
  await expect(helen.getByText('In review', { exact: true }).first()).toBeVisible();

  const history = helen.getByRole('region', { name: 'History' });
  await expect(history.getByRole('listitem')).toHaveCount(10);
  await expect(history).toContainText('New invoice arrived.');
});

test('a manager rejects a payment and the adjuster denies the claim', async ({ browser }) => {
  const marcus = await openAs(browser, 'marcus');
  const helen = await openAs(browser, 'helen');
  const claimNumber = await registerClaim(marcus);
  await openClaim(helen, claimNumber);
  await assign(helen, 'Marcus Oyelaran');
  await openClaim(marcus, claimNumber);
  await marcus.getByRole('button', { name: 'Start review' }).click();
  const form = await fillPayment(marcus, '2500.01');
  await form.getByRole('button', { name: 'Send for approval' }).click();
  await expect(marcus.getByRole('list', { name: 'Payment list' })).toContainText('$2,500.01');

  await helen.getByRole('link', { name: /^Approvals/ }).click();
  await helen.getByRole('button', { name: `Reject $2,500.01 on ${claimNumber}` }).click();
  const dialog = helen.getByRole('dialog');
  await dialog.getByLabel('Reason').fill('The estimate is missing.');
  await dialog.getByRole('button', { name: 'Reject payment' }).click();
  await expect(dialog).toBeHidden();

  await marcus.reload();
  await expect(marcus.getByRole('list', { name: 'Payment list' })).toContainText(
    'The estimate is missing.',
  );
  await marcus.getByRole('button', { name: 'Deny claim' }).click();
  await marcus.getByRole('dialog').getByLabel('Reason').fill('Not covered by this policy.');
  await marcus.getByRole('dialog').getByRole('button', { name: 'Deny claim' }).click();
  await expect(marcus.getByText('Denied', { exact: true }).first()).toBeVisible();
  await expect(marcus.getByText('Not covered by this policy.').first()).toBeVisible();
});

test('an old view of a claim cannot overwrite a newer change', async ({ browser }) => {
  const helen = await openAs(browser, 'helen');
  const claimNumber = await registerClaim(helen);
  const other = await helen.context().newPage();
  await other.goto(helen.url());
  await expect(other.getByRole('button', { name: 'Assign', exact: true })).toBeVisible();
  await assign(helen, 'Priya Nair');

  await other.getByRole('button', { name: 'Assign', exact: true }).click();
  const dialog = other.getByRole('dialog');
  await dialog.getByLabel('Adjuster').selectOption({ label: 'Marcus Oyelaran' });
  await dialog.getByRole('button', { name: 'Assign' }).click();
  await dialog.getByRole('button', { name: 'Reload claim' }).click();

  await expect(other.getByRole('heading', { name: claimNumber })).toBeVisible();
  await expect(other.getByRole('region', { name: 'Claim', exact: true })).toContainText(
    'Priya Nair',
  );
});

test('an admin adds a person, who signs in, changes the password and is deactivated', async ({
  browser,
}) => {
  const tom = await openAs(browser, 'tom');
  const email = `sam.${Date.now()}@claimsdesk.example`;
  await tom.getByRole('button', { name: 'Add user' }).click();
  const dialog = tom.getByRole('dialog');
  await dialog.getByLabel('Name').fill('Sam Ortega');
  await dialog.getByLabel('Email').fill(email);
  await dialog.getByLabel('Payment limit in US dollars').fill('750');
  await dialog.getByLabel('First password').fill('first long password');
  await dialog.getByRole('button', { name: 'Add user' }).click();
  await expect(tom.getByText('Sam Ortega added.')).toBeVisible();

  const context = await browser.newContext();
  const sam = await context.newPage();
  await signIn(sam, email, 'first long password');
  await sam.getByRole('link', { name: 'Sam Ortega' }).click();
  await sam.getByLabel('Current password').fill('first long password');
  await sam.getByLabel('New password', { exact: true }).fill('second long password');
  await sam.getByLabel('Repeat new password').fill('second long password');
  await sam.getByRole('button', { name: 'Change password' }).click();
  await expect(sam.getByText('Password changed.')).toBeVisible();

  const row = tom.getByRole('row').filter({ hasText: email });
  await expect(row).toContainText('$750.00');
  await row.getByRole('button', { name: /^Edit/ }).click();
  await dialog.getByLabel('Account').selectOption({ label: 'Deactivated' });
  await dialog.getByRole('button', { name: 'Save changes' }).click();
  await expect(dialog).toBeHidden();

  // The open session ends at the next request.
  await sam.getByRole('link', { name: 'Claims', exact: true }).click();
  await expect(sam.getByRole('button', { name: 'Sign in' })).toBeVisible();
});

test('filters live in the address, so Back and a shared link work', async ({ browser }) => {
  const dana = await openAs(browser, 'dana');
  await dana.getByLabel('Status').selectOption({ label: 'Denied' });
  await expect(dana).toHaveURL(/status=Denied/);
  await dana.getByRole('row').nth(1).getByRole('link').click();
  await expect(dana.getByRole('heading', { name: /^CLM-/ })).toBeVisible();
  await dana.goBack();
  await expect(dana.getByLabel('Status')).toHaveValue('Denied');

  await dana.getByRole('button', { name: 'Sign out' }).click();
  await expect(dana.getByRole('button', { name: 'Sign in' })).toBeVisible();
  await dana.goto('/claims?status=Settled');
  await dana.getByLabel('Email').fill('dana@claimsdesk.example');
  await dana.getByLabel('Password').fill(process.env.DEMO_PASSWORD ?? '');
  await dana.getByLabel('Password').press('Enter');
  await expect(dana.getByLabel('Status')).toHaveValue('Settled');
});
