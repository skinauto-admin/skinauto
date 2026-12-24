import { useQuery } from '@tanstack/react-query';
import { useImperativeHandle, useMemo, useState, type Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { postOpenExternal } from '../api/generated/buying/buying';
import type {
  AddSellItemRequest,
  SellItemResponse,
  SellItemResponseOperator,
  SellQuoteResponse,
  UpdateSellItemRequest
} from '../api/generated/model';
import { currencySymbol, formatMoney } from '../money';
import { currencyOf, defaultPriceStep, useOperators } from '../operators';
import { itemInfoQuery, type InventoryGroup } from './drafts/itemQueries';
import type { EditorHandle } from './drafts/useDraftBatch';
import { IconAlertTriangle, IconChevronDown, IconExternalLink, IconX } from './icons';
import { OperatorChip } from './operators/OperatorChip';
import { Field, Input } from './ui/Field';
import { ItemThumb } from './ui/ItemThumb';
import { Spinner } from './ui/Spinner';
import { cn } from './ui/utils';

export type SellItemInput = AddSellItemRequest | UpdateSellItemRequest;

interface SellItemEditorProps {
  // Editing an existing rule, or listing the inventory group the user picked.
  initial?: SellItemResponse;
  group?: InventoryGroup;
  quote?: SellQuoteResponse | null;
  error?: string;
  // 'card' is the compact form one pick takes in the add-several dialog; 'full' is the single-rule edit form.
  variant?: 'full' | 'card';
  onRemove?: () => void;
  ref?: Ref<EditorHandle<SellItemInput>>;
}

// One sell rule's form. Its own state and queries live here, so several can be mounted at once - each loading its
// market info in parallel and keeping its edits while another is on screen.
export function SellItemEditor({ initial, group, quote, error, variant = 'full', onRemove, ref }: SellItemEditorProps) {
  const { t } = useTranslation();
  const operators = useOperators();
  const editing = initial !== undefined;
  const [name, setName] = useState(initial?.name ?? '');
  const [basePrice, setBasePrice] = useState(initial ? String(initial.basePrice) : '');
  const [minPrice, setMinPrice] = useState(initial ? String(initial.minPrice) : '');
  const [capped, setCapped] = useState(initial ? initial.capped : true);
  const [undercut, setUndercut] = useState(initial ? initial.undercut : true);
  const [priceStep, setPriceStep] = useState(initial ? String(initial.priceStep) : '0.01');
  const [quantity, setQuantity] = useState(initial ? String(initial.quantity) : '1');
  const [localErrors, setLocalErrors] = useState<string[]>([]);
  const [autoFilled, setAutoFilled] = useState(false);
  const [stepVenue, setStepVenue] = useState<SellItemResponseOperator | null>(null);
  const [expanded, setExpanded] = useState(false);

  const preview = useMemo(
    () =>
      editing
        ? {
            operator: initial!.operator,
            ref: initial!.ref,
            group: initial!.group,
            hashName: initial!.marketHashName,
            phase: initial!.phase,
            imageUrl: initial!.imageUrl,
            marketUrl: initial!.marketUrl
          }
        : {
            operator: group!.operator,
            ref: group!.ref,
            group: group!.group,
            hashName: group!.marketHashName,
            phase: null,
            imageUrl: group!.imageUrl,
            marketUrl: group!.marketUrl
          },
    [editing, initial, group]
  );

  const currency = currencyOf(operators, preview.operator);
  const sym = currencySymbol(currency);

  // The floor is the venue's, not a constant: market.com is 0.005 USD / 0.5 RUB and Steam is 3x the wallet minimum
  // (3 on a hryvnia wallet), so a single 0.5 wrongly rejects a valid dollar price. Falls back to a tick above zero only
  // until the venue has reported its own, so validation never blocks on a missing number.
  const venueMin = operators.get(preview.operator)?.minPrice || 0.01;

  const info = useQuery(itemInfoQuery(preview));

  // Per venue rather than once: picking a copy on the other market changes the unit the step is counted in.
  const defaultStep = defaultPriceStep(operators, preview.operator);
  if (!editing && defaultStep !== null && stepVenue !== preview.operator) {
    setStepVenue(preview.operator);
    setPriceStep(defaultStep);
  }

  if (!editing && info.data && !autoFilled) {
    setAutoFilled(true);
    if (info.data.max != null && basePrice === '') setBasePrice(info.data.max.toFixed(2));
    if (info.data.average != null && minPrice === '') setMinPrice(info.data.average.toFixed(2));
  }

  // How many copies the user actually holds, so the quantity they are typing has something to be measured against.
  // Both sources are already here - the quote the sell list passes in, and the group they picked - so this costs no
  // extra read. Null while neither is known yet, which is not the same as owning none.
  const owned = editing ? (quote?.owned ?? null) : (group?.count ?? null);

  const validate = (): string[] => {
    const errs: string[] = [];
    if (!(Number(basePrice) >= venueMin)) errs.push(t('selling.dialog.errors.basePrice', { min: venueMin }));
    // The floor only applies when capped; an uncapped rule ignores it, so a disabled, possibly-empty Min must not block save.
    if (capped && !(Number(minPrice) >= venueMin && Number(minPrice) <= Number(basePrice)))
      errs.push(t('selling.dialog.errors.minPrice', { min: venueMin }));
    if (!(Number(priceStep) > 0)) errs.push(t('selling.dialog.errors.priceStep'));
    if (!Number.isInteger(Number(quantity)) || Number(quantity) < 0) errs.push(t('selling.dialog.errors.quantity'));
    return errs;
  };

  useImperativeHandle(ref, () => ({
    build: () => {
      const errs = validate();
      setLocalErrors(errs);
      if (errs.length > 0) {
        return null;
      }

      // The engine ignores min for an uncapped rule, but the backend range-checks it either way. Keep what the user
      // configured so unticking the cap does not erase their floor - base only when the stored one cannot be persisted.
      const floor =
        Number(minPrice) >= venueMin && Number(minPrice) <= Number(basePrice) ? Number(minPrice) : Number(basePrice);
      const common = {
        basePrice: Number(basePrice),
        minPrice: capped ? Number(minPrice) : floor,
        capped,
        undercut,
        priceStep: Number(priceStep),
        quantity: Number(quantity)
      };
      return editing
        ? { name: name.trim(), enabled: initial!.enabled, ...common }
        : {
            operator: preview.operator,
            ref: preview.ref,
            marketHashName: preview.hashName,
            name: name.trim() || undefined,
            ...common
          };
    }
  }));

  const currentPrice = quote?.lowestAsk ?? info.data?.min ?? null;
  const messages = [...localErrors, ...(error ? error.split('; ') : [])];

  const card = variant === 'card';
  const marketUrl = quote?.marketUrl ?? preview.marketUrl;

  const openMarket = marketUrl && (
    <button
      type="button"
      onClick={() => void postOpenExternal({ url: marketUrl }).catch(() => {})}
      title={t('selling.dialog.openMarket')}
      aria-label={t('selling.dialog.openMarket')}
      className="flex h-8 w-8 shrink-0 items-center justify-center rounded-control text-muted outline-none transition-colors hover:text-ink-soft focus-visible:ring-2 focus-visible:ring-ring/40"
    >
      <IconExternalLink className="h-4 w-4" />
    </button>
  );

  const chips = (
    <span className="flex flex-wrap items-center gap-1.5">
      <OperatorChip operator={preview.operator} group={preview.group} />
      {owned !== null && card && (
        <span className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums">
          {t('selling.dialog.ownedCount', { count: owned })}
        </span>
      )}
      {preview.phase && (
        <span className="rounded bg-accent-soft px-1.5 py-0.5 text-[10px] font-medium uppercase tracking-wide text-accent">
          {preview.phase}
        </span>
      )}
    </span>
  );

  const nameField = (
    <Field label={t('selling.dialog.name')} hint={t('selling.dialog.nameHint')}>
      {(id) => (
        <Input
          id={id}
          value={name}
          onChange={(e) => setName(e.target.value)}
          placeholder={t('selling.dialog.namePlaceholder')}
        />
      )}
    </Field>
  );

  const quoteStrip = (currentPrice != null || quote?.myAsk != null || quote?.position != null) && (
    <div className="flex flex-wrap gap-4 rounded-md bg-surface-muted/50 px-3 py-2 text-xs">
      {currentPrice != null && (
        <span className="text-muted">
          {t('selling.dialog.currentPrice')}{' '}
          <span className="font-medium text-ink">{formatMoney(currentPrice, currency)}</span>
        </span>
      )}
      {quote?.myAsk != null && (
        <span className="text-muted">
          {t('selling.dialog.myAsk')}{' '}
          <span className="font-medium text-accent">{formatMoney(quote.myAsk, currency)}</span>
        </span>
      )}
      {quote?.position != null && (
        <span className="text-muted">
          {t('selling.dialog.position')}{' '}
          <span className="font-medium text-ink">
            #{quote.position}
            {quote.positionEnd != null && quote.positionEnd > quote.position ? `-${quote.positionEnd}` : ''}
          </span>
        </span>
      )}
    </div>
  );

  const marketInfo = info.data && (
    <div className="rounded-md border border-border bg-surface-muted/50 p-3 text-xs">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium text-ink">{t('selling.dialog.marketInfo')}</span>
        <span className="flex gap-3 text-muted">
          {info.data.average != null && (
            <span>
              {t('selling.dialog.avg')} {formatMoney(info.data.average, currency)}
            </span>
          )}
          {info.data.max != null && (
            <span>
              {t('selling.dialog.max')} {formatMoney(info.data.max, currency)}
            </span>
          )}
        </span>
      </div>
      {info.data.sales.length > 0 && (
        <ul className="mt-2 max-h-24 space-y-1 overflow-y-auto">
          {info.data.sales.map((sale, index) => (
            <li key={index} className="flex justify-between text-muted">
              <span>{new Date(sale.at).toLocaleString([], { dateStyle: 'short', timeStyle: 'short' })}</span>
              <span className="tabular-nums text-ink">{formatMoney(sale.price, currency)}</span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );

  // A card keeps its fields to a label each: the hints are the full form's job, and three of them side by side do not fit.
  const baseField = (
    <Field label={t('selling.dialog.basePrice', { sym })} hint={card ? undefined : t('selling.dialog.basePriceHint')}>
      {(id) => (
        <Input
          id={id}
          type="number"
          min={venueMin}
          step="0.01"
          value={basePrice}
          onChange={(e) => setBasePrice(e.target.value)}
        />
      )}
    </Field>
  );

  const minField = (
    <Field label={t('selling.dialog.minPrice', { sym })} hint={card ? undefined : t('selling.dialog.minPriceHint')}>
      {(id) => (
        <Input
          id={id}
          type="number"
          min={venueMin}
          step="0.01"
          value={minPrice}
          onChange={(e) => setMinPrice(e.target.value)}
          disabled={!capped}
          title={!capped ? t('selling.dialog.minPriceDisabled') : undefined}
          className={cn(!capped && 'cursor-not-allowed bg-surface-muted text-muted')}
        />
      )}
    </Field>
  );

  const quantityField = (
    <Field
      label={t('selling.dialog.quantity')}
      hint={!card && owned !== null ? t('selling.dialog.quantityOwnedHint', { count: owned }) : undefined}
    >
      {(id) => (
        <Input id={id} type="number" min={0} step="1" value={quantity} onChange={(e) => setQuantity(e.target.value)} />
      )}
    </Field>
  );

  const stepField = (
    <Field label={t('selling.dialog.priceStep', { sym })} hint={t('selling.dialog.priceStepHint')}>
      {(id) => (
        <Input
          id={id}
          type="number"
          min={0}
          step={defaultStep ?? '0.01'}
          value={priceStep}
          onChange={(e) => setPriceStep(e.target.value)}
        />
      )}
    </Field>
  );

  const toggle = (checked: boolean, onChange: (value: boolean) => void, label: string, hint: string) => (
    <label className="flex items-start gap-2.5 rounded-md bg-surface-muted px-3 py-2.5">
      <input
        type="checkbox"
        checked={checked}
        onChange={(e) => onChange(e.target.checked)}
        className="mt-[3px] h-3.5 w-3.5 shrink-0 accent-primary"
      />
      <span className="min-w-0">
        <span className="block text-sm font-medium text-ink">{label}</span>
        <span className="block text-xs text-muted">{hint}</span>
      </span>
    </label>
  );

  const options = (
    <>
      {toggle(
        capped,
        setCapped,
        t('selling.dialog.cap'),
        capped ? t('selling.dialog.capOnHint') : t('selling.dialog.capOffHint')
      )}
      {toggle(
        undercut,
        setUndercut,
        t('selling.dialog.undercut'),
        undercut ? t('selling.dialog.undercutOnHint') : t('selling.dialog.undercutOffHint')
      )}
    </>
  );

  const alert = messages.length > 0 && (
    <div
      role="alert"
      className="flex gap-2.5 rounded-md border border-danger/30 bg-danger-soft px-3 py-2.5 text-sm text-danger motion-safe:animate-[dialog-error-in_0.18s_ease-out]"
    >
      <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
      <div className="min-w-0">
        {messages.length === 1 ? (
          <span>{messages[0]}</span>
        ) : (
          <ul className="list-disc space-y-0.5 pl-4">
            {messages.map((msg, index) => (
              <li key={index}>{msg}</li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );

  if (card) {
    return (
      <section
        aria-label={preview.hashName}
        className={cn(
          'space-y-3 rounded-card border bg-surface p-3',
          messages.length > 0 ? 'border-danger/40' : 'border-border'
        )}
      >
        <div className="flex items-center gap-3">
          {info.isPending ? (
            <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-control bg-surface-muted">
              <Spinner className="h-4 w-4" />
            </span>
          ) : (
            <ItemThumb src={preview.imageUrl} hashName={preview.hashName} size={40} />
          )}
          <div className="min-w-0 flex-1 space-y-1">
            <p className="truncate text-sm font-medium text-ink" title={preview.hashName}>
              {preview.hashName}
            </p>
            {chips}
          </div>
          {openMarket}
          <button
            type="button"
            onClick={onRemove}
            aria-label={t('drafts.remove', { name: preview.hashName })}
            className="flex h-8 w-8 shrink-0 items-center justify-center rounded-control text-muted outline-none transition-colors hover:text-danger focus-visible:ring-2 focus-visible:ring-ring/40"
          >
            <IconX className="h-4 w-4" />
          </button>
        </div>
        <div className="grid grid-cols-3 gap-2">
          {baseField}
          {minField}
          {quantityField}
        </div>
        <button
          type="button"
          onClick={() => setExpanded((open) => !open)}
          aria-expanded={expanded}
          className="flex items-center gap-1 text-xs font-medium text-muted outline-none transition-colors hover:text-ink focus-visible:text-ink"
        >
          <IconChevronDown className={cn('h-3.5 w-3.5 transition-transform', !expanded && '-rotate-90')} />
          {t('drafts.moreSettings')}
        </button>
        {expanded && (
          <div className="space-y-3">
            {nameField}
            {marketInfo}
            {stepField}
            {options}
          </div>
        )}
        {alert}
      </section>
    );
  }

  return (
    <div className="space-y-4">
      <div className="flex items-center gap-3 rounded-md bg-surface-muted px-3 py-2">
        <ItemThumb src={preview.imageUrl} hashName={preview.hashName} size={44} />
        <div className="min-w-0 flex-1 space-y-1">
          <p className="truncate font-mono text-xs text-ink">{preview.hashName}</p>
          {chips}
        </div>
        {openMarket}
      </div>
      {nameField}
      {quoteStrip}
      {marketInfo}
      <div className="grid grid-cols-2 gap-3">
        {baseField}
        {minField}
      </div>
      <div className="grid grid-cols-2 gap-3">
        {stepField}
        {quantityField}
      </div>
      {options}
      {alert}
    </div>
  );
}
