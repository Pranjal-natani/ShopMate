import { Minus, Plus } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { stepQuantity } from '@/features/sales/cart';
import type { MeasurementUnit } from '@/types/api';
import { requiresWholeQuantity } from '@/utils/decimal';
import { unitLabel } from '@/utils/format';

export function QuantityStepper({
  productName,
  unit,
  quantity,
  invalid,
  onChange,
  showUnit = false,
}: {
  productName: string;
  unit: MeasurementUnit;
  quantity: string;
  invalid: boolean;
  onChange: (quantity: string) => void;
  showUnit?: boolean;
}) {
  const field = (
    <Input
      value={quantity}
      onChange={(event) => onChange(event.target.value)}
      inputMode={requiresWholeQuantity(unit) ? 'numeric' : 'decimal'}
      aria-label={`Quantity of ${productName}`}
      aria-invalid={invalid}
      className={showUnit ? 'tabular h-8 w-24 pr-9 text-right' : 'tabular h-8 w-20 text-right'}
    />
  );

  return (
    <div className="flex items-center gap-1">
      <Button type="button" variant="outline" size="icon" className="size-8" aria-label={`Decrease ${productName}`} onClick={() => onChange(stepQuantity(unit, quantity, -1))}>
        <Minus />
      </Button>
      {showUnit ? (
        <div className="relative">
          {field}
          <span className="pointer-events-none absolute top-1/2 right-2 -translate-y-1/2 text-xs text-muted-foreground">{unitLabel(unit)}</span>
        </div>
      ) : (
        field
      )}
      <Button type="button" variant="outline" size="icon" className="size-8" aria-label={`Increase ${productName}`} onClick={() => onChange(stepQuantity(unit, quantity, 1))}>
        <Plus />
      </Button>
    </div>
  );
}
