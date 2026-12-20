using ShopMate.Business.Enums;

namespace ShopMate.Business.Entities;

/// <summary>In-app notification for a customer.</summary>
public class Notification
{
    public int Id { get; set; }

    public int CustomerId { get; set; }

    public NotificationType Type { get; set; }

    /// <summary>Set for SaleRecorded, DueSoon and Overdue.</summary>
    public int? CreditSaleId { get; set; }

    /// <summary>Set for PaymentRecorded.</summary>
    public int? PaymentId { get; set; }

    public string Message { get; set; } = string.Empty;

    public bool IsRead { get; set; }

    public DateTime? ReadAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
