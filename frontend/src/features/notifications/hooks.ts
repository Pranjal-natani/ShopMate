import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { queryKeys } from '@/hooks/queryKeys';
import { notificationService } from '@/services/notificationService';

export function useNotifications(unreadOnly: boolean, options: { refetchInterval?: number } = {}) {
  return useQuery({
    queryKey: queryKeys.notifications.list(unreadOnly),
    queryFn: () => notificationService.list(unreadOnly),
    refetchInterval: options.refetchInterval,
  });
}

/** Both lists and the unread badge are refreshed afterwards, whether marking succeeded or not. */
function useNotificationMutation<TVariables, TResult>(mutationFn: (variables: TVariables) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn, onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.notifications.all }) });
}

export function useMarkNotificationRead() {
  return useNotificationMutation((notificationId: number) => notificationService.markRead(notificationId));
}

export function useMarkAllNotificationsRead() {
  return useNotificationMutation(() => notificationService.markAllRead());
}
