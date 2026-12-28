import type { IsoDate } from '@/types/api';
import { addDaysIso, monthStart } from '@/utils/dates';

export type PeriodId = 'today' | '7d' | 'month' | '30d' | '90d';

export interface Period {
  id: PeriodId;
  label: string;
}

export const PERIODS: readonly Period[] = [
  { id: 'today', label: 'Today' },
  { id: '7d', label: 'Last 7 days' },
  { id: 'month', label: 'This month' },
  { id: '30d', label: 'Last 30 days' },
  { id: '90d', label: 'Last 90 days' },
];

export interface DateSpan {
  from: IsoDate;
  to: IsoDate;
}

/** Date range of a preset, ending today (shop time zone). */
export function periodRange(id: PeriodId, today: IsoDate): DateSpan {
  switch (id) {
    case 'today':
      return { from: today, to: today };
    case '7d':
      return { from: addDaysIso(today, -6), to: today };
    case 'month':
      return { from: monthStart(today), to: today };
    case '30d':
      return { from: addDaysIso(today, -29), to: today };
    case '90d':
      return { from: addDaysIso(today, -89), to: today };
  }
}

/** The preset that produces exactly this range, or null for a custom range. */
export function matchPeriod(range: DateSpan, today: IsoDate): PeriodId | null {
  return PERIODS.find((period) => {
    const candidate = periodRange(period.id, today);
    return candidate.from === range.from && candidate.to === range.to;
  })?.id ?? null;
}
