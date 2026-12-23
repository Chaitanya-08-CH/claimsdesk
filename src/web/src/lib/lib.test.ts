import { describe, expect, it } from 'vitest';
import { readProblem } from '../api/errors.ts';
import { safeNext } from '../features/auth/SignInPage.tsx';
import { daysSince, formatDay, formatDays, formatMoney, plural } from './format.ts';
import { isMoreThan, isZero, parseMoney } from './money.ts';

describe('money', () => {
  it.each([
    ['0.00', '$0.00'],
    ['999.99', '$999.99'],
    ['1000.00', '$1,000.00'],
    ['9999999999.99', '$9,999,999,999.99'],
  ])('formats %s as %s', (input, expected) => expect(formatMoney(input)).toBe(expected));

  it.each([
    ['1250', '1250.00'],
    [' $1,250.5 ', '1250.50'],
    ['007', '7.00'],
    ['0', '0.00'],
    ['1,25', null],
    ['1.234', null],
    ['-5', null],
    ['1e3', null],
    ['', null],
    ['12345678901', null],
  ])('reads %j as %j', (input, expected) => expect(parseMoney(input)).toBe(expected));

  it('compares exact cents, where binary numbers would fail', () => {
    expect(isMoreThan('9999999999.99', '9999999999.98')).toBe(true);
    expect(isMoreThan('1000.00', '1000.00')).toBe(false);
    expect(isMoreThan('999.99', '1000.00')).toBe(false);
    expect(isZero('0.00')).toBe(true);
    expect(isZero('0.01')).toBe(false);
  });
});

describe('dates', () => {
  it('never moves a calendar date to another day', () =>
    expect(formatDay('2026-12-23')).toBe('Dec 23, 2026'));

  it('counts whole days', () => {
    const now = Date.parse('2026-12-23T12:00:00Z');
    expect(daysSince('2026-12-22T12:00:01Z', now)).toBe(0);
    expect(daysSince('2026-12-21T12:00:00Z', now)).toBe(2);
    expect([0, 1, 2].map(formatDays)).toEqual(['Today', '1 day', '2 days']);
    expect(plural(1, 'claim')).toBe('1 claim');
    expect(plural(1200, 'claim')).toBe('1,200 claims');
  });
});

describe('readProblem', () => {
  it('keeps the code, message and first message of each field', () => {
    const problem = readProblem(422, {
      code: 'validation_failed',
      title: 'Some fields need attention.',
      errors: { amount: ['Too much.', 'Second.'], odd: 'not a list' },
    });
    expect(problem).toMatchObject({ code: 'validation_failed', fields: { amount: 'Too much.' } });
  });

  it('adds a reference to server errors only', () => {
    const body = { code: 'unexpected', title: 'Something went wrong.', traceId: 'abc' };
    expect(readProblem(500, body).message).toContain('Reference: abc');
    expect(readProblem(409, body).message).not.toContain('abc');
  });

  it.each([undefined, '<html>', null, { code: 5 }])('survives %j from a proxy', (body) =>
    expect(readProblem(502, body)).toMatchObject({ status: 502, code: 'unexpected' }),
  );
});

describe('safeNext', () => {
  it.each([
    ['/claims?status=New', '/claims?status=New'],
    ['https://evil.example', null],
    ['//evil.example', null],
    ['/\\evil.example', null],
    ['javascript:alert(1)', null],
    [null, null],
  ])('%j gives %j', (next, expected) => expect(safeNext(next)).toBe(expected));
});
