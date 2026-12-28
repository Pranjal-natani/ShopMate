using System.Net.Http.Json;
using System.Text.Json;

namespace ShopMate.Tests.Integration;

/// <summary>Helpers for the sale-correction and payment-reversal endpoints.</summary>
internal static class FinancialApi
{
    public static Task<HttpResponseMessage> CorrectSaleAsync(
        HttpClient client, int saleId, int expectedCorrectionCount, string? reason, params (int ProductId, decimal Quantity, decimal? UnitPrice)[] items)
    {
        return client.PostAsJsonAsync($"/api/sales/{saleId}/corrections", new
        {
            expectedCorrectionCount,
            reason,
            items = items.Select(i => new { productId = i.ProductId, quantity = i.Quantity, unitPrice = i.UnitPrice }).ToArray()
        });
    }

    public static async Task<JsonElement> CorrectSaleOkAsync(
        HttpClient client, int saleId, int expectedCorrectionCount, string reason, params (int ProductId, decimal Quantity, decimal? UnitPrice)[] items)
    {
        return await TestApi.ReadOkAsync(await CorrectSaleAsync(client, saleId, expectedCorrectionCount, reason, items));
    }

    public static Task<HttpResponseMessage> ReversePaymentAsync(HttpClient client, int paymentId, string? reason)
    {
        return client.PostAsJsonAsync($"/api/payments/{paymentId}/reversal", new { reason });
    }

    public static async Task<JsonElement> ReversePaymentOkAsync(HttpClient client, int paymentId, string reason)
    {
        return await TestApi.ReadOkAsync(await ReversePaymentAsync(client, paymentId, reason));
    }

    public static async Task<int> SaleAsync(HttpClient client, int customerId, int productId, decimal quantity)
    {
        return (await TestApi.RecordSaleOkAsync(client, customerId, (productId, quantity))).GetProperty("saleId").GetInt32();
    }

    public static async Task<int> PaymentAsync(HttpClient client, int customerId, decimal amount, string method = "CASH")
    {
        return (await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(client, customerId, amount, method)))
            .GetProperty("paymentId").GetInt32();
    }

    public static async Task<(string Status, decimal Paid, decimal Outstanding, decimal Total)> SaleStateAsync(HttpClient client, int saleId)
    {
        JsonElement sale = await client.GetFromJsonAsync<JsonElement>($"/api/sales/{saleId}");
        return (sale.GetProperty("status").GetString()!, sale.GetProperty("paidAmount").GetDecimal(),
            sale.GetProperty("outstandingAmount").GetDecimal(), sale.GetProperty("totalAmount").GetDecimal());
    }

    public static async Task<decimal> OutstandingAsync(HttpClient client, int customerId)
    {
        return (await client.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}")).GetProperty("outstanding").GetDecimal();
    }
}
