namespace ShopMate.Business.Enums;

public enum NotificationType
{
    SaleRecorded,
    PaymentRecorded,
    DueSoon,
    Overdue,

    /// <summary>The Shopkeeper corrected a recorded sale (one notification per correction).</summary>
    SaleCorrected,

    /// <summary>The Shopkeeper reversed a recorded payment (at most one per payment).</summary>
    PaymentReversed
}
