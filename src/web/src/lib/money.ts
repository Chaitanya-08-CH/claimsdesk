const MONEY = /^\d{1,10}(\.\d{1,2})?$/;

/** Accepts what people type, such as "$1,250.5", and returns "1250.50", or null. */
export function parseMoney(input: string): string | null {
  const text = input.trim().replace(/^\$\s*/, '');
  const plain = /^\d{1,3}(,\d{3})+(\.\d*)?$/.test(text) ? text.replaceAll(',', '') : text;
  if (!MONEY.test(plain)) return null;
  const [dollars = '0', cents = ''] = plain.split('.');
  return `${dollars.replace(/^0+(?=\d)/, '')}.${cents.padEnd(2, '0')}`;
}

/** Compares two amounts in exact cents. The only thing the browser ever does with money. */
export const isMoreThan = (a: string, b: string) =>
  BigInt(a.replace('.', '')) > BigInt(b.replace('.', ''));

export const isZero = (amount: string) => /^0+\.00$/.test(amount);
