const SYMBOLS: Record<string, string> = { usd: '$', eur: '€', rub: '₽' };

const symbolFor = (code: string) => SYMBOLS[(code ?? '').toLowerCase()];

// The bare symbol, or the code itself where there is none. Empty for an unknown currency: a wrong symbol is worse than no
// symbol, since "$12.40" beside a hryvnia amount is a right number in a wrong currency. No trailing space: labels render
// this inside brackets, and "Base price (UAH )" is where that space showed up.
export function currencySymbol(code: string): string {
  return symbolFor(code) ?? (code ? code.toUpperCase() : '');
}

export function formatMoney(value: number, code: string): string {
  const symbol = currencySymbol(code);
  // Two decimals always, a third only when the price actually carries one: market.com prices USD and EUR in thousandths,
  // so 0.116 must not render as "$0.12" (which read as an ask 0.004 higher than it is), while 0.68 stays "$0.68".
  const amount = value.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 3 });
  if (!symbol) {
    return amount;
  }

  // A symbol butts against the number, a three-letter code needs the gap: "$12.40", but "UAH 12.40".
  return symbolFor(code) ? `${symbol}${amount}` : `${symbol} ${amount}`;
}
