import { useMemo, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { toast } from 'sonner';
import { PageHeader } from '@/components/common/PageHeader';
import { InlineAlert } from '@/components/feedback/States';
import { UncertainOutcomeAlert } from '@/components/feedback/UncertainOutcomeAlert';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { CreditSummary } from '@/features/customers/components/CreditSummary';
import { CustomerSelector } from '@/features/customers/components/CustomerSelector';
import { useCustomer } from '@/features/customers/hooks';
import { useFetchCurrentProducts } from '@/features/products/hooks';
import { applyCurrentPrices, evaluateCart, MAX_SALE_LINES, toSaleItems, type CartLine } from '@/features/sales/cart';
import { useCreateSale } from '@/features/sales/hooks';
import type { SaleNavigationState } from '@/features/sales/navigationState';
import { ProductSearch } from '@/features/sales/ProductSearch';
import { SaleCartCard } from '@/features/sales/SaleCartCard';
import { SaleSummaryCard } from '@/features/sales/SaleSummaryCard';
import { useIdempotencyKeys } from '@/hooks/useIdempotencyKeys';
import { useShopToday } from '@/hooks/useShop';
import type { CustomerResponse, ProductResponse } from '@/types/api';
import { centsToNumber } from '@/utils/decimal';
import { ApiError, errorMessage } from '@/utils/errors';
import { formatDate, formatMoney } from '@/utils/format';
import { classifyFailedAttempt, type UncertainOutcome } from '@/utils/idempotency';
import { saleRef } from '@/utils/reference';

export default function NewSalePage({ basePath }: { basePath: string }) {
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const { today } = useShopToday();
  const presetId = Number(params.get('customerId')) || null;
  const [customerId, setCustomerId] = useState<number | null>(presetId);
  const [lines, setLines] = useState<CartLine[]>([]);
  const [failure, setFailure] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [uncertain, setUncertain] = useState<UncertainOutcome | null>(null);
  const [checking, setChecking] = useState(false);
  const keys = useIdempotencyKeys();
  const fetchCurrentProducts = useFetchCurrentProducts();
  const customerQuery = useCustomer(customerId);
  const createSale = useCreateSale();

  const cart = useMemo(() => evaluateCart(lines), [lines]);
  const inCart = useMemo(() => new Set(lines.map((line) => line.product.productId)), [lines]);
  const customer = customerId !== null ? (customerQuery.data ?? null) : null;
  const totalNumber = centsToNumber(cart.totalCents);
  const overLimit = customer !== null && cart.valid && totalNumber > customer.availableCredit;
  const busy = checking || createSale.isPending;
  const canSubmit = customer !== null && customer.status === 'ACTIVE' && cart.valid && !overLimit && !busy;
  const cartFull = lines.length >= MAX_SALE_LINES;

  const selectCustomer = (selected: CustomerResponse | null) => {
    setFailure(null);
    setCustomerId(selected?.customerId ?? null);
  };

  const addProduct = (product: ProductResponse) => {
    setFailure(null);
    if (lines.length >= MAX_SALE_LINES) {
      setNotice(`A sale can have at most ${MAX_SALE_LINES} products. Record this sale and start another for more items.`);
      return;
    }
    setLines((current) => (current.some((line) => line.product.productId === product.productId) ? current : [...current, { product, quantity: '1' }]));
  };

  const setQuantity = (index: number, quantity: string) => setLines((items) => items.map((item, i) => (i === index ? { ...item, quantity } : item)));
  const removeLine = (index: number) => setLines((items) => items.filter((_, i) => i !== index));

  /**
   * Confirms the current prices and availability, so the total and the credit check match what the server uses.
   * Returns false (after updating the cart and explaining why) when the sale must be checked again first.
   */
  const confirmCurrentPrices = async (): Promise<boolean> => {
    setChecking(true);
    let current: ProductResponse[];
    try {
      current = await fetchCurrentProducts();
    } catch (error) {
      setFailure(`Could not confirm current prices: ${errorMessage(error)}`);
      setChecking(false);
      return false;
    }
    setChecking(false);
    const check = applyCurrentPrices(lines, current);
    if (check.changed.length > 0 || check.unavailable.length > 0) {
      setLines(check.lines);
      const parts = [
        check.changed.length > 0 ? `Prices changed for ${check.changed.join(', ')}.` : '',
        check.unavailable.length > 0 ? `No longer available: ${check.unavailable.join(', ')}.` : '',
      ];
      setNotice(`${parts.filter(Boolean).join(' ')} Check the updated total, then record the sale.`);
      return false;
    }
    return true;
  };

  const submit = async () => {
    if (!customer || !canSubmit) return;
    setFailure(null);
    setNotice(null);
    if (!(await confirmCurrentPrices())) return;

    const request = { customerId: customer.customerId, items: toSaleItems(lines) };
    try {
      const result = await createSale.mutateAsync({ request, idempotencyKey: keys.keyFor(request) });
      keys.complete();
      setUncertain(null);
      toast.success(result.replayed ? 'This sale was already recorded' : 'Sale recorded', {
        description: `${saleRef(result.sale.saleId)} · ${formatMoney(result.sale.totalAmount)} · due ${formatDate(result.sale.dueDate)}`,
      });
      navigate(`${basePath}/sales/${result.sale.saleId}`, { state: { recorded: result.sale, replayed: result.replayed } satisfies SaleNavigationState });
    } catch (error) {
      const attempt = classifyFailedAttempt(error, keys);
      if (attempt.kind === 'uncertain') {
        setUncertain({ reason: attempt.reason, alreadyRecorded: attempt.alreadyRecorded });
      } else {
        setFailure(errorMessage(error));
      }
      // Balances may have changed (another sale, a limit change); show the current values.
      if (error instanceof ApiError && error.status >= 400 && error.status < 500) void customerQuery.refetch();
    }
  };

  const startOver = () => {
    keys.complete();
    setUncertain(null);
    setFailure(null);
    void customerQuery.refetch();
  };

  return (
    <>
      <PageHeader
        title="New sale"
        description="Choose the customer, add products and record the credit sale."
        breadcrumbs={[{ label: 'Dashboard', to: basePath }, { label: 'Sales', to: `${basePath}/sales` }, { label: 'New sale' }]}
      />

      <div className="grid items-start gap-6 lg:grid-cols-3">
        <div className="space-y-6 lg:col-span-2">
          <Card>
            <CardHeader>
              <CardTitle>Customer</CardTitle>
              <CardDescription>Search by name or phone number.</CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              <CustomerSelector customerId={customerId} query={customerQuery} onSelect={selectCustomer} onClear={() => selectCustomer(null)} autoFocus={presetId === null} />
              {customer && <CreditSummary customer={customer} />}
            </CardContent>
          </Card>

          <ProductSearch onAdd={addProduct} inCart={inCart} full={cartFull} />

          <SaleCartCard lines={cart.lines} onQuantityChange={setQuantity} onRemove={removeLine} />
        </div>

        <SaleSummaryCard customer={customer} itemCount={lines.length} today={today} total={totalNumber} overLimit={overLimit}>
          {notice && <InlineAlert variant="warning">{notice}</InlineAlert>}
          {failure && (
            <InlineAlert variant="danger" title="The sale was not recorded">
              {failure}
            </InlineAlert>
          )}
          {uncertain && (
            <UncertainOutcomeAlert
              kind="sale"
              reason={uncertain.reason}
              alreadyRecorded={uncertain.alreadyRecorded}
              checkHref={`${basePath}/sales${customer ? `?customerId=${customer.customerId}&range=all` : ''}`}
              retrying={busy}
              onRetry={submit}
              onStartOver={startOver}
            />
          )}
          <Button className="w-full" size="lg" disabled={!canSubmit || uncertain?.alreadyRecorded === true} loading={busy} onClick={submit}>
            Record sale
          </Button>
        </SaleSummaryCard>
      </div>
    </>
  );
}
