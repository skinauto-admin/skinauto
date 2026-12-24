import { useQuery } from '@tanstack/react-query';
import { useImperativeHandle, useMemo, useState, type Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { postOpenExternal } from '../api/generated/buying/buying';
import type {
  AddBuyItemRequest,
  BuyItemResponse,
  BuyItemResponseOperator,
  MarketQuoteResponse,
  UpdateBuyItemRequest
} from '../api/generated/model';
import { currencySymbol, formatMoney } from '../money';
import { currencyOf, defaultPriceStep, operatorName, useOperators } from '../operators';
import { itemInfoQuery, resolveQuery } from './drafts/itemQueries';
import type { EditorHandle } from './drafts/useDraftBatch';
import { IconAlertTriangle, IconChevronDown, IconExternalLink, IconX } from './icons';
import { OperatorChip } from './operators/OperatorChip';
import { Field, Input } from './ui/Field';
import { ItemThumb } from './ui/ItemThumb';
import { Spinner } from './ui/Spinner';
import { cn } from './ui/utils';

interface Preview {
  operator: BuyItemResponseOperator;
  ref: string | null;
  group: string | null;
  hashName: string;
  phase: string | null;
  imageUrl: string | null;
  marketUrl: string | null;
}

export type BuyItemInput = AddBuyItemRequest | UpdateBuyItemRequest;

interface BuyItemEditorProps {
  // Editing an existing item, or adding the one behind `link`.
  initial?: BuyItemResponse;
  link?: string;
  quote?: MarketQuoteResponse | null;
  error?: string;
  // 'card' is the compact form one draft takes in the add-several dialog; 'full' is the single-item edit form.
  variant?: 'full' | 'card';
  warning?: string;
  onRemove?: () => void;
  ref?: Ref<EditorHandle<BuyItemInput>>;
}

// One buy item's form. Its own state and queries live here, so several can be mounted at once - each loading its link
// in parallel and keeping its edits while another is on screen.
export function BuyItemEditor({
  initial,
  link: rawLink = '',
  quote,
  error,
  variant = 'full',
  warning,
  onRemove,
  ref
}: BuyItemEditorProps) {
  const { t } = useTranslation();
  const operators = useOperators();
  const editing = initial !== undefined;
  const link = rawLink.trim();
  const [name, setName] = useState(initial?.name ?? '');
  const [basePrice, setBasePrice] = useState(initial ? String(initial.basePrice) : '');
  const [maxPrice, setMaxPrice] = useState(initial ? String(initial.maxPrice) : '');
  const [capped, setCapped] = useState(initial ? initial.capped : true);
  const [undercut, setUndercut] = useState(initial ? initial.undercut : true);
  const [priceStep, setPriceStep] = useState(initial ? String(initial.priceStep) : '0.01');
  const [quantity, setQuantity] = useState(initial ? String(initial.quantity) : '1');
  const [snipeEnabled, setSnipeEnabled] = useState(initial ? initial.snipeEnabled : false);
  const [snipePrice, setSnipePrice] = useState(initial ? String(initial.snipePrice) : '');
  const [localErrors, setLocalErrors] = useState<string[]>([]);
  const [autoFilled, setAutoFilled] = useState(false);
  const [stepVenue, setStepVenue] = useState<BuyItemResponseOperator | null>(null);
  const [expanded, setExpanded] = useState(false);

  const resolved = useQuery({ ...resolveQuery(link), enabled: !editing && link.length > 0 });

  // A venue that claims the link but refuses it answers 422 with a reason, and that reason is the whole feedback for a
  // paste that cannot work - so it shows immediately rather than waiting for the user to press Save on a dead form.
  const resolveError = resolved.isError ? (resolved.error as Error).message : null;

  const preview = useMemo((): Preview | null => {
    if (editing) {
      return {
        operator: initial!.operator,
        ref: initial!.ref,
        group: initial!.group,
        hashName: initial!.marketHashName,
        phase: initial!.phase,
        imageUrl: initial!.imageUrl,
        marketUrl: initial!.marketUrl
      };
    }

    const item = resolved.data;
    return item
      ? {
          operator: item.operator,
          ref: item.operatorRef,
          group: item.group,
          hashName: item.marketHashName,
          phase: item.variant,
          imageUrl: item.imageUrl,
          marketUrl: item.marketUrl
        }
      : null;
  }, [editing, initial, resolved.data]);

  const currency = currencyOf(operators, preview?.operator ?? null);
  const sym = currencySymbol(currency);
  const venueStatus = preview ? operators.get(preview.operator)?.status : undefined;
  const venueBalance = preview ? operators.get(preview.operator)?.balance : undefined;
  const blocked = venueStatus === 'not_set_up';
  const venueNames = [...operators.values()].map((o) => operatorName(o.id, t)).join(', ');

  const info = useQuery(itemInfoQuery(preview));

  // Per venue rather than once: picking a copy on the other market changes the unit the step is counted in.
  const defaultStep = preview ? defaultPriceStep(operators, preview.operator) : null;
  if (!editing && preview && defaultStep !== null && stepVenue !== preview.operator) {
    setStepVenue(preview.operator);
    setPriceStep(defaultStep);
  }

  // Prefill base = min and max = average from market info once it loads, for a new item with empty fields.
  if (!editing && info.data && !autoFilled) {
    setAutoFilled(true);
    if (info.data.min != null && basePrice === '') setBasePrice(info.data.min.toFixed(2));
    if (info.data.average != null && maxPrice === '') setMaxPrice(info.data.average.toFixed(2));
  }

  const validate = (): string[] => {
    const errs: string[] = [];
    if (!editing && link.length === 0) errs.push(t('buying.dialog.errors.link'));
    if (!editing && link.length > 0 && !resolved.isPending && resolved.data === null) {
      errs.push(t('operators.unknownLink', { venues: venueNames }));
    }
    if (blocked) errs.push(t('operators.notSetUpWarning', { name: operatorName(preview!.operator, t) }));
    if (!(Number(basePrice) > 0)) errs.push(t('buying.dialog.errors.basePrice'));
    // The ceiling only applies when capped; an uncapped order bids up to the wallet, so a disabled Max must not block save.
    if (capped && !(Number(maxPrice) >= Number(basePrice))) errs.push(t('buying.dialog.errors.maxPrice'));
    if (!(Number(priceStep) > 0)) errs.push(t('buying.dialog.errors.priceStep'));
    if (!Number.isInteger(Number(quantity)) || Number(quantity) < 0) errs.push(t('buying.dialog.errors.quantity'));
    if (
      snipeEnabled &&
      snipePrice.trim() !== '' &&
      !(Number(snipePrice) > 0 && (!capped || Number(snipePrice) <= Number(maxPrice)))
    )
      errs.push(t('buying.dialog.errors.snipePrice'));
    return errs;
  };

  useImperativeHandle(ref, () => ({
    build: () => {
      const errs = validate();
      setLocalErrors(errs);
      if (errs.length > 0 || resolveError) {
        return null;
      }

      const snipe = snipePrice.trim() === '' ? undefined : Number(snipePrice);
      // The engine ignores max for an uncapped order, but the backend checks it either way (max >= base, snipe <= max).
      // Keep what the user configured so unticking the cap does not erase their ceiling - a derived value only when the
      // stored one cannot be persisted.
      const storedMaxFits = Number(maxPrice) >= Number(basePrice) && (snipe === undefined || snipe <= Number(maxPrice));
      const effectiveMax = capped || storedMaxFits ? Number(maxPrice) : Math.max(Number(basePrice), snipe ?? 0);
      const common = {
        basePrice: Number(basePrice),
        maxPrice: effectiveMax,
        capped,
        undercut,
        priceStep: Number(priceStep),
        quantity: Number(quantity),
        snipeEnabled,
        snipePrice: snipe
      };
      return editing
        ? { name: name.trim(), enabled: initial!.enabled, ...common }
        : { link, name: name.trim() || undefined, ...common };
    }
  }));

  const currentPrice = quote?.price ?? info.data?.min ?? null;
  // The floor belongs to the venue, not to us: market.com's is 0.50, and Steam derives its own from the wallet - 3.00 on a
  // hryvnia account, 0.03 on a dollar one. Hint only, never a block: the number can be stale and a user may know better.
  const venueMin = (preview?.operator && operators.get(preview.operator)?.minPrice) || 0;
  const belowMin = (v: string) => venueMin > 0 && Number(v) > 0 && Number(v) < venueMin;
  // The link the user pasted is the one they meant, and for Steam it is also the only one that certainly works: a
  // reconstructed /market/listings/{app}/{name} URL is a guess at addressing an item on a market that now addresses groups.
  const marketTarget = !editing && link.length > 0 ? link : null;

  const orderBelowMin = belowMin(basePrice) || belowMin(maxPrice);
  const messages = [...localErrors, ...(resolveError ? [resolveError] : []), ...(error ? error.split('; ') : [])];

  const card = variant === 'card';
  const loading = !editing && (resolved.isPending || (preview !== null && info.isPending));

  const openMarket = (marketTarget ?? preview?.marketUrl) && (
    <button
      type="button"
      onClick={() => void postOpenExternal({ url: (marketTarget ?? preview!.marketUrl)! }).catch(() => {})}
      title={t('buying.dialog.openMarket')}
      aria-label={t('buying.dialog.openMarket')}
      className="flex h-8 w-8 shrink-0 items-center justify-center rounded-control text-muted outline-none transition-colors hover:text-ink-soft focus-visible:ring-2 focus-visible:ring-ring/40"
    >
      <IconExternalLink className="h-4 w-4" />
    </button>
  );

  const chips = preview && (
    <span className="flex flex-wrap items-center gap-1.5">
      <OperatorChip operator={preview.operator} group={preview.group} />
      {/* What this venue has to spend, beside the venue that will spend it: the max price below is only meaningful
          against a wallet, and this is the one it will come out of. */}
      {venueBalance != null && (
        <span className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums">
          {t('buying.dialog.venueBalance', { amount: formatMoney(venueBalance, currency) })}
        </span>
      )}
      {preview.phase && (
        <span className="rounded bg-accent-soft px-1.5 py-0.5 text-[10px] font-medium uppercase tracking-wide text-accent">
          {preview.phase}
        </span>
      )}
    </span>
  );

  const notSetUp = blocked && (
    <div className="flex gap-2.5 rounded-md border border-warning/30 bg-warning-soft px-3 py-2.5 text-sm text-warning">
      <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
      <span>
        {t('operators.notSetUpWarning', { name: operatorName(preview!.operator, t) })}{' '}
        <a href="#/operators" className="font-medium underline">
          {t('operators.setUpLink')}
        </a>
      </span>
    </div>
  );

  const nameField = (
    <Field label={t('buying.dialog.name')} hint={t('buying.dialog.nameHint')}>
      {(id) => (
        <Input
          id={id}
          value={name}
          onChange={(e) => setName(e.target.value)}
          placeholder={t('buying.dialog.namePlaceholder')}
        />
      )}
    </Field>
  );

  const quoteStrip = (currentPrice != null ||
    quote?.myBid != null ||
    quote?.bid != null ||
    quote?.position != null) && (
    <div className="flex flex-wrap gap-4 rounded-md bg-surface-muted/50 px-3 py-2 text-xs">
      {currentPrice != null && (
        <span className="text-muted">
          {t('buying.dialog.currentPrice')}{' '}
          <span className="font-medium text-ink">{formatMoney(currentPrice, currency)}</span>
        </span>
      )}
      {quote?.myBid != null && (
        <span className="text-muted">
          {t('buying.dialog.myBid')}{' '}
          <span className="font-medium text-accent">{formatMoney(quote.myBid, currency)}</span>
        </span>
      )}
      {quote?.bid != null && (
        <span className="text-muted">
          {t('buying.dialog.topBid')}{' '}
          <span className="font-medium text-primary">{formatMoney(quote.bid, currency)}</span>
        </span>
      )}
      {quote?.position != null && (
        <span className="text-muted">
          {t('buying.dialog.position')} <span className="font-medium text-ink">#{quote.position}</span>
        </span>
      )}
    </div>
  );

  const marketInfo = info.data && (
    <div className="rounded-md border border-border bg-surface-muted/50 p-3 text-xs">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium text-ink">{t('buying.dialog.marketInfo')}</span>
        <span className="flex gap-3 text-muted">
          {info.data.average != null && (
            <span>
              {t('buying.dialog.avg')} {formatMoney(info.data.average, currency)}
            </span>
          )}
          {info.data.max != null && (
            <span>
              {t('buying.dialog.max')} {formatMoney(info.data.max, currency)}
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
    <Field label={t('buying.dialog.basePrice', { sym })} hint={card ? undefined : t('buying.dialog.basePriceHint')}>
      {(id) => (
        <Input
          id={id}
          type="number"
          min={0}
          step="0.01"
          value={basePrice}
          onChange={(e) => setBasePrice(e.target.value)}
        />
      )}
    </Field>
  );

  const maxField = (
    <Field label={t('buying.dialog.maxPrice', { sym })} hint={card ? undefined : t('buying.dialog.maxPriceHint')}>
      {(id) => (
        <Input
          id={id}
          type="number"
          min={0}
          step="0.01"
          value={maxPrice}
          onChange={(e) => setMaxPrice(e.target.value)}
          disabled={!capped}
          title={!capped ? t('buying.dialog.maxPriceDisabled') : undefined}
          className={cn(!capped && 'cursor-not-allowed bg-surface-muted text-muted')}
        />
      )}
    </Field>
  );

  const quantityField = (
    <Field label={t('buying.dialog.quantity')}>
      {(id) => (
        <Input id={id} type="number" min={0} step="1" value={quantity} onChange={(e) => setQuantity(e.target.value)} />
      )}
    </Field>
  );

  const stepField = (
    <Field label={t('buying.dialog.priceStep', { sym })} hint={t('buying.dialog.priceStepHint')}>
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

  const belowMinWarning = orderBelowMin && (
    <div className="flex gap-2.5 rounded-md border border-warning/30 bg-warning-soft px-3 py-2.5 text-sm text-warning">
      <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
      <span>
        {t(preview?.operator === 'steam' ? 'buying.dialog.belowMinWarningSteam' : 'buying.dialog.belowMinWarning', {
          min: venueMin
        })}
      </span>
    </div>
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
        snipeEnabled,
        setSnipeEnabled,
        t('buying.dialog.snipe'),
        snipeEnabled ? t('buying.dialog.snipeOnHint') : t('buying.dialog.snipeOffHint')
      )}
      {snipeEnabled && (
        <Field label={t('buying.dialog.snipePrice', { sym })} hint={t('buying.dialog.snipePriceHint')}>
          {(id) => (
            <Input
              id={id}
              type="number"
              min={0}
              step="0.01"
              value={snipePrice}
              onChange={(e) => setSnipePrice(e.target.value)}
              placeholder={basePrice}
            />
          )}
        </Field>
      )}
      {toggle(
        capped,
        setCapped,
        t('buying.dialog.cap'),
        capped ? t('buying.dialog.capOnHint') : t('buying.dialog.capOffHint')
      )}
      {toggle(
        undercut,
        setUndercut,
        t('buying.dialog.undercut'),
        undercut ? t('buying.dialog.undercutOnHint') : t('buying.dialog.undercutOffHint')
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
    const title = preview?.hashName ?? link;
    return (
      <section
        aria-label={title}
        className={cn(
          'space-y-3 rounded-card border bg-surface p-3',
          messages.length > 0 ? 'border-danger/40' : 'border-border'
        )}
      >
        <div className="flex items-center gap-3">
          {loading ? (
            <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-control bg-surface-muted">
              <Spinner className="h-4 w-4" />
            </span>
          ) : (
            <ItemThumb src={preview?.imageUrl ?? null} hashName={preview?.hashName ?? ''} size={40} />
          )}
          <div className="min-w-0 flex-1 space-y-1">
            <p
              className={cn('truncate text-sm font-medium', preview ? 'text-ink' : 'font-mono text-xs text-muted')}
              title={title}
            >
              {title}
            </p>
            {preview ? chips : <p className="text-xs text-muted">{t('drafts.loading')}</p>}
            {warning && (
              <p className="flex items-center gap-1 text-xs text-warning">
                <IconAlertTriangle className="h-3 w-3 shrink-0" />
                {warning}
              </p>
            )}
          </div>
          {openMarket}
          <button
            type="button"
            onClick={onRemove}
            aria-label={t('drafts.remove', { name: title })}
            className="flex h-8 w-8 shrink-0 items-center justify-center rounded-control text-muted outline-none transition-colors hover:text-danger focus-visible:ring-2 focus-visible:ring-ring/40"
          >
            <IconX className="h-4 w-4" />
          </button>
        </div>
        {preview && (
          <>
            {notSetUp}
            <div className="grid grid-cols-3 gap-2">
              {baseField}
              {maxField}
              {quantityField}
            </div>
            {belowMinWarning}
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
          </>
        )}
        {alert}
      </section>
    );
  }

  return (
    <div className="space-y-4">
      {preview && (
        <div className="flex items-center gap-3 rounded-md bg-surface-muted px-3 py-2">
          <ItemThumb src={preview.imageUrl} hashName={preview.hashName} size={44} />
          <div className="min-w-0 flex-1 space-y-1">
            <p className="truncate font-mono text-xs text-ink">{preview.hashName}</p>
            {chips}
          </div>
          {openMarket}
        </div>
      )}
      {notSetUp}
      {nameField}
      {quoteStrip}
      {marketInfo}
      <div className="grid grid-cols-2 gap-3">
        {baseField}
        {maxField}
      </div>
      {belowMinWarning}
      <div className="grid grid-cols-2 gap-3">
        {stepField}
        {quantityField}
      </div>
      {options}
      {alert}
    </div>
  );
}
