import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import type { DateRangeValue } from '@/components/common/DateRangeFilter';
import { queryKeys } from '@/hooks/queryKeys';
import { useShopToday } from '@/hooks/useShop';
import { reportService } from '@/services/reportService';
import type { DateRange } from '@/types/api';
import { isIsoDate, monthStart } from '@/utils/dates';

export function useReportDetails(range: DateRange, enabled = true) {
  return useQuery({ queryKey: queryKeys.reports.details(range), queryFn: () => reportService.details(range), placeholderData: keepPreviousData, enabled });
}

/** Date range kept in the URL (?from=&to=); defaults to the current month in the shop time zone. */
export function useUrlDateRange(): [DateRangeValue, (range: DateRangeValue) => void, string] {
  const [params, setParams] = useSearchParams();
  const { today } = useShopToday();
  const from = isIsoDate(params.get('from') ?? '') ? (params.get('from') as string) : monthStart(today);
  const to = isIsoDate(params.get('to') ?? '') ? (params.get('to') as string) : today;
  const set = (range: DateRangeValue) => {
    const next = new URLSearchParams(params);
    next.set('from', range.from);
    next.set('to', range.to);
    setParams(next, { replace: true });
  };
  return [{ from, to }, set, today];
}
