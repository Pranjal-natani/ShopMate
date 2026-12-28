import { PencilLine } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { toast } from 'sonner';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { CardsSkeleton, ErrorState, InlineAlert } from '@/components/feedback/States';
import { FormField } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Card, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Textarea } from '@/components/ui/input';
import { useCustomer } from '@/features/customers/hooks';
import { ConfirmCorrectionDialog } from '@/features/sales/ConfirmCorrectionDialog';
import { CorrectionLinesTable } from '@/features/sales/CorrectionLinesTable';
import { CorrectionSummaryCard } from '@/features/sales/CorrectionSummaryCard';
import { useCorrectSale, useSale } from '@/features/sales/hooks';
import type { SaleNavigationState } from '@/features/sales/navigationState';
import { ProductSearch } from '@/features/sales/ProductSearch';
import NotFoundPage from '@/pages/errors/NotFoundPage';
import type { CustomerResponse, ProductResponse, SaleDetailResponse } from '@/types/api';
import {
  MAX_REASON_LENGTH,
  isUnchanged,
  previewCorrectionLine,
  reasonError,
  summarizeCorrection,
  toCorrectionRequest,
  type CorrectionLineDraft,
} from '@/utils/corrections';
import { ApiError, errorMessage } from '@/utils/errors';
import { formatDate, formatMoney } from '@/utils/format';
import { saleRef } from '@/utils/reference';

const MAX_LINES = 100;

/** Shopkeeper: corrects a recorded sale (items, quantities, explicit price corrections) with a mandatory reason. */
export default function CorrectSalePage({ basePath }: { basePath: string }) {
  const id = Number(useParams().saleId);
  const saleQuery = useSale(id);
  const customerQuery = useCustomer(saleQuery.data?.customerId ?? null);

  if (!Number.isInteger(id) || id <= 0) return <NotFoundPage />;
  if (saleQuery.isPending || (saleQuery.data && customerQuery.isPending)) return <CardsSkeleton count={3} />;
  if (saleQuery.isError) {
    if (saleQuery.error instanceof ApiError && saleQuery.error.status === 404) return <NotFoundPage />;
    return <ErrorState error={saleQuery.error} onRetry={() => saleQuery.refetch()} />;
  }
  if (customerQuery.isError) return <ErrorState error={customerQuery.error} onRetry={() => customerQuery.refetch()} />;
  const sale = saleQuery.data;
  const customer = customerQuery.data;
  if (!customer) return <CardsSkeleton count={3} />;

  const breadcrumbs = [
    { label: 'Dashboard', to: basePath },
    { label: 'Sales', to: `${basePath}/sales` },
    { label: saleRef(sale.saleId), to: `${basePath}/sales/${sale.saleId}` },
    { label: 'Correct' },
  ];

  if (sale.status === 'PAID') {
    return (
      <>
        <PageHeader title={`Correct ${saleRef(sale.saleId)}`} breadcrumbs={breadcrumbs} />
        <InlineAlert variant="info" title="This sale is fully paid">
          A fully paid sale cannot be corrected directly. Reverse the payment applied to it first, then correct the sale and record the right payment.
        </InlineAlert>
        <div className="mt-4">
          <LinkButton to={`${basePath}/sales/${sale.saleId}`} variant="outline">
            Back to {saleRef(sale.saleId)}
          </LinkButton>
        </div>
      </>
    );
  }

  // Re-created (and so reset) whenever the sale changes, for example after another correction or a payment.
  return <CorrectSaleForm key={`${sale.saleId}-${sale.correctionCount}-${sale.paidAmount}`} sale={sale} customer={customer} basePath={basePath} breadcrumbs={breadcrumbs} />;
}

function toDrafts(sale: SaleDetailResponse): CorrectionLineDraft[] {
  return sale.items.map((item) => ({
    productId: item.productId,
    productName: item.productName,
    unit: item.unit,
    quantity: String(item.quantity),
    basePrice: item.unitPrice,
    priceOverride: '',
    original: { quantity: item.quantity, unitPrice: item.unitPrice, lineTotal: item.lineTotal },
  }));
}

function CorrectSaleForm({
  sale,
  customer,
  basePath,
  breadcrumbs,
}: {
  sale: SaleDetailResponse;
  customer: CustomerResponse;
  basePath: string;
  breadcrumbs: { label: string; to?: string }[];
}) {
  const navigate = useNavigate();
  const correct = useCorrectSale(sale.saleId);
  const [lines, setLines] = useState<CorrectionLineDraft[]>(() => toDrafts(sale));
  const [reason, setReason] = useState('');
  const [reasonTouched, setReasonTouched] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [failure, setFailure] = useState<{ message: string; stale: boolean } | null>(null);

  const previews = useMemo(() => lines.map(previewCorrectionLine), [lines]);
  const summary = summarizeCorrection({
    previews,
    originalTotal: sale.totalAmount,
    paidAmount: sale.paidAmount,
    customerOutstanding: customer.outstanding,
    customerAvailableCredit: customer.availableCredit,
    customerActive: customer.status === 'ACTIVE',
  });
  const unchanged = isUnchanged(lines, sale.items.length);
  const reasonProblem = reasonError(reason);
  const inSale = new Set(lines.map((line) => line.productId));
  const canReview = lines.length > 0 && summary.problem === null && !unchanged && reasonProblem === null;

  const update = (index: number, change: Partial<CorrectionLineDraft>) => setLines((current) => current.map((line, i) => (i === index ? { ...line, ...change } : line)));
  const remove = (index: number) => setLines((current) => current.filter((_, i) => i !== index));
  const addProduct = (product: ProductResponse) =>
    setLines((current) => [
      ...current,
      { productId: product.productId, productName: product.name, unit: product.unit, quantity: '1', basePrice: product.sellingPrice, priceOverride: '' },
    ]);

  const review = () => {
    setReasonTouched(true);
    setFailure(null);
    setConfirming(true);
  };

  const submit = async () => {
    setFailure(null);
    try {
      const result = await correct.mutateAsync(toCorrectionRequest(lines, reason, sale.correctionCount));
      setConfirming(false);
      toast.success(`${saleRef(sale.saleId)} corrected`, { description: `Total ${formatMoney(result.previousTotal)} → ${formatMoney(result.newTotal)}` });
      navigate(`${basePath}/sales/${sale.saleId}`, { state: { corrected: result } satisfies SaleNavigationState });
    } catch (error) {
      setConfirming(false);
      // 409: corrected or paid in the meantime, or fully paid now. The sale is reloaded (useCorrectSale refreshes it).
      setFailure({ message: errorMessage(error), stale: error instanceof ApiError && error.status === 409 });
    }
  };

  return (
    <>
      <PageHeader
        title={`Correct ${saleRef(sale.saleId)}`}
        description={`Sale date ${formatDate(sale.saleDate)} · due ${formatDate(sale.dueDate)} · ${customer.name}. The sale date and due date do not change.`}
        breadcrumbs={breadcrumbs}
      />

      {failure && (
        <InlineAlert variant="danger" className="mb-6" title="The sale was not corrected">
          {failure.message}
          {failure.stale && <span className="block">The sale has been reloaded with its latest values. Check them and enter the correction again.</span>}
        </InlineAlert>
      )}

      <div className="grid gap-6 lg:grid-cols-3">
        <div className="space-y-6 lg:col-span-2">
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <PencilLine className="size-4 text-primary" /> Corrected items
              </CardTitle>
              <CardDescription>
                Existing lines keep their original price unless you enter a price correction. Products added here use their current price unless you enter one.
              </CardDescription>
            </CardHeader>
            <div className="border-t">
              <CorrectionLinesTable lines={lines} previews={previews} onChange={update} onRemove={remove} />
            </div>
          </Card>

          <ProductSearch onAdd={addProduct} inCart={inSale} full={lines.length >= MAX_LINES} />
        </div>

        <CorrectionSummaryCard
          sale={sale}
          summary={summary}
          unchanged={unchanged}
          footer={
            <>
              <Button size="lg" disabled={!canReview} onClick={review}>
                Review correction
              </Button>
              <LinkButton to={`${basePath}/sales/${sale.saleId}`} variant="outline">
                Cancel
              </LinkButton>
            </>
          }
        >
          <FormField
            id="correction-reason"
            label="Reason for the correction"
            required
            error={reasonTouched ? (reasonProblem ?? undefined) : undefined}
            hint="Kept with the original and corrected items in the sale's history."
          >
            <Textarea
              id="correction-reason"
              value={reason}
              maxLength={MAX_REASON_LENGTH}
              onChange={(event) => setReason(event.target.value)}
              onBlur={() => setReasonTouched(true)}
              aria-invalid={reasonTouched && reasonProblem !== null}
              placeholder="For example: Entered 50 kg instead of 5 kg"
            />
          </FormField>
        </CorrectionSummaryCard>
      </div>

      <ConfirmCorrectionDialog
        open={confirming}
        sale={sale}
        customerName={customer.name}
        summary={summary}
        reason={reason}
        correcting={correct.isPending}
        onCancel={() => setConfirming(false)}
        onConfirm={() => void submit()}
      />
    </>
  );
}
