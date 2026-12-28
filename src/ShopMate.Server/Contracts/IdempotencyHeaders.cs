namespace ShopMate.Server.Contracts;

/// <summary>HTTP headers for idempotent sale and payment creation.</summary>
public static class IdempotencyHeaders
{
    /// <summary>Request header: a client-generated key, unique per intended transaction (for example a UUID).</summary>
    public const string Key = "Idempotency-Key";

    /// <summary>Response header set to "true" when the original transaction is returned for a repeated key.</summary>
    public const string Replayed = "Idempotent-Replayed";
}
