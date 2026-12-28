import { Trash2 } from 'lucide-react';
import { MoneyInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { QuantityStepper } from '@/features/sales/QuantityStepper';
import type { CorrectionLineDraft, CorrectionLinePreview } from '@/utils/corrections';
import { centsToNumber } from '@/utils/decimal';
import { formatMoney, formatQuantity, unitLabel } from '@/utils/format';

export function CorrectionLinesTable({
  lines,
  previews,
  onChange,
  onRemove,
}: {
  lines: CorrectionLineDraft[];
  previews: CorrectionLinePreview[];
  onChange: (index: number, change: Partial<CorrectionLineDraft>) => void;
  onRemove: (index: number) => void;
}) {
  if (lines.length === 0) {
    return <p className="px-4 py-8 text-center text-sm text-muted-foreground">A sale needs at least one product. Add one below.</p>;
  }

  return (
    <Table>
      <TableHeader>
        <TableRow className="hover:bg-transparent">
          <TableHead>Product</TableHead>
          <TableHead>Quantity</TableHead>
          <TableHead>Unit price</TableHead>
          <TableHead className="text-right">Line total</TableHead>
          <TableHead className="w-10">
            <span className="sr-only">Remove</span>
          </TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {lines.map((line, index) => {
          const preview = previews[index];
          return (
            <TableRow key={line.productId}>
              <TableCell className="align-top whitespace-normal">
                <p className="font-medium">{line.productName}</p>
                <p className="text-xs text-muted-foreground">
                  {line.original
                    ? `Was ${formatQuantity(line.original.quantity, line.unit)} × ${formatMoney(line.original.unitPrice)} = ${formatMoney(line.original.lineTotal)}`
                    : `Added · current price ${formatMoney(line.basePrice)} / ${unitLabel(line.unit)}`}
                </p>
                {preview.error && (
                  <p className="mt-1 text-xs font-medium text-destructive" role="alert">
                    {preview.error}
                  </p>
                )}
              </TableCell>
              <TableCell className="align-top">
                <QuantityStepper
                  productName={line.productName}
                  unit={line.unit}
                  quantity={line.quantity}
                  invalid={preview.error !== null}
                  onChange={(quantity) => onChange(index, { quantity })}
                />
              </TableCell>
              <TableCell className="align-top">
                <MoneyInput
                  value={line.priceOverride}
                  onChange={(event) => onChange(index, { priceOverride: event.target.value })}
                  placeholder={line.basePrice.toFixed(2)}
                  aria-label={`Price correction for ${line.productName}`}
                  className="h-8 w-28"
                />
              </TableCell>
              <TableCell className="tabular text-right align-top font-medium">
                {preview.lineTotalCents === null ? '—' : formatMoney(centsToNumber(preview.lineTotalCents))}
              </TableCell>
              <TableCell className="align-top">
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  className="size-8 text-muted-foreground hover:text-destructive"
                  aria-label={`Remove ${line.productName}`}
                  onClick={() => onRemove(index)}
                >
                  <Trash2 />
                </Button>
              </TableCell>
            </TableRow>
          );
        })}
      </TableBody>
    </Table>
  );
}
