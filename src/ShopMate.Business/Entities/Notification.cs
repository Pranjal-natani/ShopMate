using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

/// <summary>In-app notification for a customer. Only its read state changes after it is created.</summary>
public class Notification
{
    public int Id { get; init; }

    public int CustomerId { get; init; }

    public NotificationType Type { get; init; }

    /// <summary>Set for SaleRecorded, DueSoon, Overdue and SaleCorrected.</summary>
    public int? CreditSaleId { get; init; }

    /// <summary>Set for PaymentRecorded and PaymentReversed.</summary>
    public int? PaymentId { get; init; }

    public string Message { get; init; } = string.Empty;

    public bool IsRead { get; private set; }

    public DateTime? ReadAt { get; private set; }

    public DateTime CreatedAt { get; init; }

    /// <summary>Marks the notification as read; the first read time is kept.</summary>
    public void MarkRead(DateTime readAtUtc)
    {
        if (IsRead)
        {
            return;
        }

        IsRead = true;
        ReadAt = readAtUtc;
    }
}
