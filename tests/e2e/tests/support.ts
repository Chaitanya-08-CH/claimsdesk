import { expect, type Browser, type Page } from '@playwright/test';

export type Person = 'dana' | 'marcus' | 'priya' | 'helen' | 'tom';

const password = process.env.DEMO_PASSWORD;
if (!password) throw new Error('Set DEMO_PASSWORD, or run the tests with ./run.sh.');
export const demoPassword: string = password;

export async function signIn(page: Page, email: string, secret = demoPassword) {
  await page.goto('/sign-in');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(secret);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
}

/** A separate browser window, signed in as this person. */
export async function openAs(browser: Browser, person: Person): Promise<Page> {
  const context = await browser.newContext();
  const page = await context.newPage();
  await signIn(page, `${person}@claimsdesk.example`);
  return page;
}

interface Policy {
  policyNumber: string;
  startsOn: string;
  endsOn: string;
}

const today = () => new Date().toISOString().slice(0, 10);

/** Registers a claim through the pages and leaves the window on it. */
export async function registerClaim(page: Page): Promise<string> {
  const response = await page.request.get('/api/v1/policies?search=PRP');
  const policies = (await response.json()) as Policy[];
  const policy = policies.find((p) => p.startsOn <= today() && today() <= p.endsOn);
  if (!policy) throw new Error('The demo data has no policy that covers today.');

  await page.getByRole('navigation').getByRole('link', { name: 'New claim' }).click();
  await page.getByLabel('Policy number or policyholder').fill(policy.policyNumber);
  await page.getByRole('button', { name: `Choose ${policy.policyNumber}` }).click();
  await page.getByLabel('Loss date').fill(today());
  await page.getByLabel('What happened').fill('A tree branch fell on it.');
  await page.getByRole('button', { name: 'Register claim' }).click();
  const heading = page.getByRole('heading', { name: /^CLM-\d{4}-\d{6}$/ });
  await expect(heading).toBeVisible();
  return heading.innerText();
}

export async function assign(page: Page, name: string) {
  await page.getByRole('button', { name: 'Assign', exact: true }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Adjuster').selectOption({ label: name });
  await dialog.getByRole('button', { name: 'Assign' }).click();
  await expect(dialog).toBeHidden();
}

export async function openClaim(page: Page, claimNumber: string) {
  await page.getByRole('navigation').getByRole('link', { name: 'Claims', exact: true }).click();
  await page.getByLabel('Claim number or policyholder').fill(claimNumber);
  await page.getByRole('link', { name: claimNumber }).click();
  await expect(page.getByRole('heading', { name: claimNumber })).toBeVisible();
}

export async function fillPayment(page: Page, amount: string) {
  await page.getByRole('button', { name: 'Request payment' }).click();
  const form = page.getByRole('form', { name: 'Request payment' });
  await form.getByLabel('Payee').fill('Capitol Auto Body');
  await form.getByLabel('Amount in US dollars').fill(amount);
  await form.getByLabel('Reason').fill('Repair, as in the estimate.');
  return form;
}
