import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { IconMinus, IconPlus } from '../icons';

interface QuantityStepperProps {
  name: string;
  value: number;
  title: string;
  onCommit: (quantity: number) => void;
}

// Quick clicks collapse into one write: each would otherwise be its own PUT, and two in flight can land out of order and
// leave the server on the earlier count.
const commitDelay = 500;

const parse = (text: string) => (/^\d+$/.test(text) ? Number(text) : null);

export function QuantityStepper({ name, value, title, onCommit }: QuantityStepperProps) {
  const { t } = useTranslation();
  // Set only while an edit is pending. Otherwise the row shows the server's count, which the bot moves on its own as
  // copies are bought or sold.
  const [draft, setDraft] = useState<string | null>(null);
  const pending = useRef<number | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const latest = useRef(onCommit);
  useEffect(() => {
    latest.current = onCommit;
  });

  const send = () => {
    clearTimeout(timer.current);
    if (pending.current !== null) latest.current(pending.current);
    pending.current = null;
  };

  // A virtualised row unmounts when scrolled away; the edit the user made still stands.
  useEffect(() => () => send(), []);

  const commit = () => {
    send();
    setDraft(null);
  };

  const queue = (quantity: number) => {
    pending.current = quantity;
    clearTimeout(timer.current);
    timer.current = setTimeout(commit, commitDelay);
  };

  const shown = draft ?? String(value);
  const current = parse(shown) ?? value;

  const step = (by: number) => {
    const next = Math.max(0, current + by);
    setDraft(String(next));
    queue(next);
  };

  const type = (text: string) => {
    setDraft(text);
    const quantity = parse(text);
    if (quantity === null) {
      clearTimeout(timer.current);
      pending.current = null;
    } else {
      queue(quantity);
    }
  };

  const cancel = () => {
    clearTimeout(timer.current);
    pending.current = null;
    setDraft(null);
  };

  const button =
    'flex h-4 w-4 items-center justify-center rounded-sm text-muted/60 transition-colors hover:text-ink focus-visible:text-ink focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring/60 disabled:pointer-events-none disabled:opacity-30';

  return (
    <span
      className="inline-flex items-center rounded bg-surface-muted py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums"
      title={title}
    >
      <button
        type="button"
        className={button}
        aria-label={t('common.decreaseQuantity', { name })}
        disabled={current <= 0}
        onClick={() => step(-1)}
      >
        <IconMinus className="h-2.5 w-2.5" />
      </button>
      <input
        type="text"
        inputMode="numeric"
        aria-label={t('common.quantityOf', { name })}
        className="box-content rounded-sm bg-transparent px-0.5 text-center text-ink outline-none selection:bg-primary/25 focus:bg-surface focus:ring-1 focus:ring-ring/60"
        style={{ width: `${Math.max(shown.length, 1)}ch` }}
        // Selected on focus, so clicking the number and typing replaces it rather than appending to it.
        onFocus={(e) => e.currentTarget.select()}
        value={shown}
        onChange={(e) => type(e.target.value)}
        onBlur={() => (parse(shown) === null ? cancel() : commit())}
        onKeyDown={(e) => {
          if (e.key === 'Enter') commit();
          if (e.key === 'Escape') cancel();
        }}
      />
      <span className="ml-0.5">{t('common.left')}</span>
      <button
        type="button"
        className={button}
        aria-label={t('common.increaseQuantity', { name })}
        onClick={() => step(1)}
      >
        <IconPlus className="h-2.5 w-2.5" />
      </button>
    </span>
  );
}
