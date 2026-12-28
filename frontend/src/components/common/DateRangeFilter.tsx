import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import type { IsoDate } from '@/types/api';
import { addDaysIso, isIsoDate, monthStart } from '@/utils/dates';

export interface DateRangeValue {
  from: IsoDate;
  to: IsoDate;
}

/** From/to date filter with quick presets. Applies only valid ranges (from ≤ to). */
export function DateRangeFilter({ value, today, onChange }: { value: DateRangeValue; today: IsoDate; onChange: (value: DateRangeValue) => void }) {
  const [draft, setDraft] = useState(value);
  const [synced, setSynced] = useState(value);
  if (synced.from !== value.from || synced.to !== value.to) {
    setSynced(value);
    setDraft(value);
  }

  const invalid = !isIsoDate(draft.from) || !isIsoDate(draft.to) || draft.from > draft.to;
  const presets: { label: string; range: DateRangeValue }[] = [
    { label: 'Today', range: { from: today, to: today } },
    { label: 'Last 7 days', range: { from: addDaysIso(today, -6), to: today } },
    { label: 'This month', range: { from: monthStart(today), to: today } },
    { label: 'Last 90 days', range: { from: addDaysIso(today, -89), to: today } },
  ];

  return (
    <div className="flex flex-col gap-3 lg:flex-row lg:items-end">
      <div className="grid grid-cols-2 gap-3">
        <div className="space-y-1.5">
          <Label htmlFor="range-from">From</Label>
          <Input
            id="range-from"
            type="date"
            value={draft.from}
            max={draft.to || today}
            onChange={(event) => setDraft({ ...draft, from: event.target.value })}
            aria-invalid={invalid || undefined}
          />
        </div>
        <div className="space-y-1.5">
          <Label htmlFor="range-to">To</Label>
          <Input
            id="range-to"
            type="date"
            value={draft.to}
            min={draft.from}
            onChange={(event) => setDraft({ ...draft, to: event.target.value })}
            aria-invalid={invalid || undefined}
          />
        </div>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button size="default" disabled={invalid} onClick={() => onChange(draft)}>
          Apply
        </Button>
        {presets.map((preset) => (
          <Button key={preset.label} variant="outline" size="sm" className="h-9" onClick={() => onChange(preset.range)}>
            {preset.label}
          </Button>
        ))}
      </div>
      {invalid && <p className="text-xs text-destructive lg:pb-2">Choose a start date on or before the end date.</p>}
    </div>
  );
}
