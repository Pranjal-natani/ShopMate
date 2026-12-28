import { ShoppingCart, Trash2 } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import type { CartLineView } from '@/features/sales/cart';
import { QuantityStepper } from '@/features/sales/QuantityStepper';
import { centsToNumber } from '@/utils/decimal';
import { formatMoney, UNIT_NAMES } from '@/utils/format';

export function SaleCartCard({
  lines,
  onQuantityChange,
  onRemove,
}: {
  lines: CartLineView[];
  onQuantityChange: (index: number, quantity: string) => void;
  onRemove: (index: number) => void;
}) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>Items in this sale</CardTitle>
        <CardDescription>Use decimals for weight and volume, for example 1.5 kg or 2.5 litres. Pieces and packets are whole numbers.</CardDescription>
      </CardHeader>
      <CardContent>
        {lines.length === 0 ? (
          <div className="flex flex-col items-center gap-2 rounded-lg border border-dashed px-4 py-10 text-center text-sm text-muted-foreground">
            <ShoppingCart className="size-6" />
            No products added yet.
          </div>
        ) : (
          <ul className="divide-y rounded-lg border">
            {lines.map((line, index) => (
              <li key={line.product.productId} className="grid gap-3 p-3 sm:grid-cols-[1fr_auto_auto] sm:items-start">
                <div className="min-w-0">
                  <p className="truncate font-medium">{line.product.name}</p>
                  <p className="tabular text-xs text-muted-foreground">
                    {formatMoney(line.product.sellingPrice)} per {UNIT_NAMES[line.product.unit].toLowerCase()}
                  </p>
                </div>
                <div>
                  <QuantityStepper
                    productName={line.product.name}
                    unit={line.product.unit}
                    quantity={line.quantity}
                    invalid={!!line.error}
                    onChange={(quantity) => onQuantityChange(index, quantity)}
                    showUnit
                  />
                  {line.error && <p className="mt-1 max-w-56 text-xs text-destructive">{line.error}</p>}
                </div>
                <div className="flex items-center justify-between gap-3 sm:justify-end">
                  <span className="tabular min-w-24 text-right font-medium">{line.lineTotalCents === null ? '—' : formatMoney(centsToNumber(line.lineTotalCents))}</span>
                  <Button
                    variant="ghost"
                    size="icon"
                    className="size-8 text-muted-foreground hover:text-destructive"
                    aria-label={`Remove ${line.product.name}`}
                    onClick={() => onRemove(index)}
                  >
                    <Trash2 />
                  </Button>
                </div>
              </li>
            ))}
          </ul>
        )}
      </CardContent>
    </Card>
  );
}
