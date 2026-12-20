namespace ShopMate.Business.Entities;

/// <summary>Record of an important operation. Written in the same transaction; never updated or deleted.</summary>
public class AuditLog
{
    public long Id { get; set; }

    /// <summary>Null for actions performed by the background service.</summary>
    public int? UserId { get; set; }

    /// <summary>For example "CreditSale.Created", "Payment.Recorded", "Customer.CreditLimitChanged".</summary>
    public string Action { get; set; } = string.Empty;

    public string EntityType { get; set; } = string.Empty;

    public string EntityId { get; set; } = string.Empty;

    /// <summary>JSON with relevant old/new values. Must never contain passwords or tokens.</summary>
    public string? Details { get; set; }

    public DateTime CreatedAt { get; set; }
}
