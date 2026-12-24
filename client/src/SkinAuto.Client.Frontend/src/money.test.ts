import { describe, expect, it } from 'vitest';
import { currencySymbol, formatMoney } from './money';

describe('currencySymbol', () => {
  it('maps known currencies case-insensitively', () => {
    expect(currencySymbol('usd')).toBe('$');
    expect(currencySymbol('eur')).toBe('€');
    expect(currencySymbol('rub')).toBe('₽');
    expect(currencySymbol('USD')).toBe('$');
  });

  // No trailing space, so a label can bracket it: "Base price (UAH)".
  it('uppercases unknown codes and gives an unknown currency no symbol', () => {
    expect(currencySymbol('gbp')).toBe('GBP');
    expect(currencySymbol('uah')).toBe('UAH');
    expect(currencySymbol('')).toBe('');
  });
});

describe('formatMoney', () => {
  it('prefixes the symbol and fixes two decimals', () => {
    expect(formatMoney(12.5, 'usd')).toBe('$12.50');
    // The gap belongs to money formatting rather than to the symbol: a code needs one, a symbol must not have one.
    expect(formatMoney(3, 'gbp')).toBe('GBP 3.00');
    expect(formatMoney(247, 'uah')).toBe('UAH 247.00');
  });

  // market.com prices USD/EUR in thousandths: a real 0.116 ask must not be rounded to 0.12, which reads as a higher price
  // than was actually listed. Two decimals stay the floor so ordinary prices are unchanged.
  it('shows a third decimal only when the price carries one', () => {
    expect(formatMoney(0.116, 'usd')).toBe('$0.116');
    expect(formatMoney(0.126, 'usd')).toBe('$0.126');
    expect(formatMoney(0.68, 'usd')).toBe('$0.68');
  });

  // Was "$ 247.00": a hryvnia amount wearing a dollar sign, which is a right number in a wrong currency.
  it('renders a bare number when the currency is unknown', () => {
    expect(formatMoney(247, '')).toBe('247.00');
  });
});
