/** "12345.00" becomes "$12,345.00". Works on the text, so nothing is ever rounded. */
export function formatMoney(amount: string): string {
  const [dollars = '0', cents = '00'] = amount.split('.');
  return `$${dollars.replace(/\B(?=(\d{3})+$)/g, ',')}.${cents.padEnd(2, '0')}`;
}

const dayFormat = new Intl.DateTimeFormat('en-US', {
  dateStyle: 'medium',
  timeZone: 'UTC',
});
const localDayFormat = new Intl.DateTimeFormat('en-US', { dateStyle: 'medium' });
const timeFormat = new Intl.DateTimeFormat('en-US', { dateStyle: 'medium', timeStyle: 'short' });

/** A calendar date such as a loss date, which has no time zone. */
export const formatDay = (date: string) => dayFormat.format(new Date(`${date}T00:00:00Z`));

/** A moment, shown as a date in the person's own time zone. */
export const formatDate = (moment: string) => localDayFormat.format(new Date(moment));

export const formatDateTime = (moment: string) => timeFormat.format(new Date(moment));

export const formatDays = (days: number) =>
  days === 0 ? 'Today' : days === 1 ? '1 day' : `${days} days`;

export const daysSince = (moment: string, now = Date.now()) =>
  Math.max(0, Math.floor((now - new Date(moment).getTime()) / 86_400_000));

export const plural = (count: number, one: string, many = `${one}s`) =>
  `${count.toLocaleString('en-US')} ${count === 1 ? one : many}`;
