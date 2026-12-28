import { get, post } from '@/services/apiClient';
import type { MarkAllReadResponse, NotificationResponse } from '@/types/api';

export const notificationService = {
  list: (unreadOnly: boolean) => get<NotificationResponse[]>('/api/notifications', { params: unreadOnly ? { unreadOnly: true } : {} }),
  markRead: (id: number) => post<NotificationResponse>(`/api/notifications/${id}/read`),
  markAllRead: () => post<MarkAllReadResponse>('/api/notifications/read-all'),
};
