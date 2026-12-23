import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';
import { openAs, type Person } from './support.ts';

const sizes = [
  { name: 'desktop', width: 1280, height: 800 },
  { name: 'phone', width: 360, height: 740 },
  // The size a 1280 px window has at 400% zoom.
  { name: 'zoomed', width: 320, height: 256 },
];

async function check(page: Page) {
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await expect(page.getByText('Loading')).toHaveCount(0);
  const { violations } = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'])
    .analyze();
  expect(violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.html).join('\n')}`)).toEqual([]);
  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );
  expect(overflow, 'the page scrolls sideways').toBeLessThanOrEqual(0);
}

const firstClaim = async (page: Page) => {
  await page.locator('tbody').getByRole('link').first().click();
  await expect(page.getByRole('heading', { name: /^CLM-/ })).toBeVisible();
};
const click = (name: string) => (page: Page) => page.getByRole('button', { name }).first().click();

const pages: [Person, string, string, ((page: Page) => Promise<void>)?][] = [
  ['dana', 'claims', '/claims'],
  ['dana', 'no matches', '/claims?search=zzzz'],
  ['dana', 'new claim', '/claims/new'],
  [
    'dana',
    'chosen policy',
    '/claims/new',
    async (page) => {
      await page.getByLabel('Policy number or policyholder').fill('PRP');
      await page
        .getByRole('button', { name: /^Choose PRP/ })
        .first()
        .click();
      await page.getByRole('button', { name: 'Register claim' }).click();
    },
  ],
  [
    'dana',
    'claim with payment form',
    '/claims?status=InReview&assignedTo=me',
    async (page) => {
      await firstClaim(page);
      await click('Request payment')(page);
      await click('Approve payment')(page);
    },
  ],
  ['dana', 'account', '/account'],
  ['dana', 'not allowed', '/users'],
  ['dana', 'missing page', '/nothing-here'],
  ['helen', 'overview', '/overview'],
  ['helen', 'approvals', '/approvals'],
  ['helen', 'reject dialog', '/approvals', click('Reject')],
  [
    'helen',
    'assign dialog',
    '/claims?status=New',
    async (page) => {
      await firstClaim(page);
      await page.getByRole('button', { name: /^(Assign|Change owner)$/ }).click();
    },
  ],
  ['tom', 'users', '/users'],
  ['tom', 'add user', '/users', click('Add user')],
];

for (const { name: size, ...viewport } of sizes) {
  test(`sign-in, ${size}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await page.goto('/sign-in');
    await check(page);
  });

  for (const person of ['dana', 'helen', 'tom'] as const) {
    test(`pages for ${person}, ${size}`, async ({ browser }) => {
      const page = await openAs(browser, person);
      await page.setViewportSize(viewport);
      for (const [who, name, address, act] of pages) {
        if (who !== person) continue;
        await test.step(name, async () => {
          await page.goto(address);
          await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
          await act?.(page);
          await check(page);
        });
      }
    });
  }
}

test('everything on a claim works with the keyboard', async ({ browser }) => {
  const page = await openAs(browser, 'helen');
  await page.goto('/claims?status=New');
  await firstClaim(page);
  await page.reload();
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();

  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Skip to content' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('main')).toBeFocused();

  const open = page.getByRole('button', { name: /^(Assign|Change owner)$/ });
  for (let i = 0; i < 10 && !(await open.evaluate((b) => b === document.activeElement)); i++)
    await page.keyboard.press('Tab');
  await expect(open).toBeFocused();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByLabel('Adjuster')).toBeVisible();
  for (let i = 0; i < 8; i++) {
    await page.keyboard.press('Tab');
    const isInPage = () =>
      document.activeElement?.closest('dialog') === null &&
      document.activeElement !== document.body;
    expect(await page.evaluate(isInPage), 'focus left the dialog').toBe(false);
  }
  await page.keyboard.press('Escape');
  await expect(dialog).toHaveCount(0);
  await expect(open).toBeFocused();
});
