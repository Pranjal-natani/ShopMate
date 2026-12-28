using ShopMate.Business.Entities;
using ShopMate.Business.Enums;

namespace ShopMate.Server.Contracts.Notifications;

public sealed record NotificationResponse(
    int NotificationId,
    NotificationType Type,
    string Message,
    int? SaleId,
    int? PaymentId,
    bool IsRead,
    DateTime CreatedAt,
    DateTime? ReadAt)
{
    public static NotificationResponse From(Notification notification)
    {
        return new NotificationResponse(
            notification.Id,
            notification.Type,
            notification.Message,
            notification.CreditSaleId,
            notification.PaymentId,
            notification.IsRead,
            notification.CreatedAt,
            notification.ReadAt);
    }
}

public sealed record MarkAllReadResponse(int MarkedAsRead);
