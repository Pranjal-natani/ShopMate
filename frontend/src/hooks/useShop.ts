import { useQuery } from '@tanstack/react-query';
import { queryKeys } from '@/hooks/queryKeys';
import { shopService } from '@/services/shopService';
import { DEFAULT_TIME_ZONE, todayIn } from '@/utils/dates';
import { ApiError } from '@/utils/errors';

/** Shop details. A 404 means the Admin has not initialized the shop yet (data is then null). */
export function useShop() {
  return useQuery({
    queryKey: queryKeys.shop,
    queryFn: async () => {
      try {
        return await shopService.getShop();
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      }
    },
    staleTime: 10 * 60_000,
  });
}

/** Today's business date in the shop time zone (falls back to the documented default zone). */
export function useShopToday(): { today: string; timeZone: string } {
  const { data } = useShop();
  const timeZone = data?.timeZone ?? DEFAULT_TIME_ZONE;
  return { today: todayIn(timeZone), timeZone };
}
