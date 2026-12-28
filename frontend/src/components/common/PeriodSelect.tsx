import { CalendarDays } from 'lucide-react';
import { NativeSelect } from '@/components/ui/input';
import type { IsoDate } from '@/types/api';
import { matchPeriod, PERIODS, periodRange, type DateSpan, type PeriodId } from '@/utils/periods';

/** Compact period chooser for dashboards (presets only; reports offer custom dates). */
export function PeriodSelect({ value, today, onChange }: { value: DateSpan; today: IsoDate; onChange: (range: DateSpan) => void }) {
  const current = matchPeriod(value, today);
  return (
    <label className="inline-flex items-center gap-2 text-sm text-muted-foreground">
      <CalendarDays className="size-4" aria-hidden />
      <span className="sr-only sm:not-sr-only">Period</span>
      <NativeSelect
        value={current ?? 'custom'}
        onChange={(event) => {
          if (event.target.value !== 'custom') onChange(periodRange(event.target.value as PeriodId, today));
        }}
        className="h-9 w-40"
        aria-label="Period"
      >
        {current === null && (
          <option value="custom" disabled>
            Custom range
          </option>
        )}
        {PERIODS.map((period) => (
          <option key={period.id} value={period.id}>
            {period.label}
          </option>
        ))}
      </NativeSelect>
    </label>
  );
}
