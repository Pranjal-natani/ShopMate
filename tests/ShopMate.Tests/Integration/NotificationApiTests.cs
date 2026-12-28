using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using ShopMate.Business.Auth;
using ShopMate.Business.Enums;
using ShopMate.Business.Notifications;
using ShopMate.Data.Database;

namespace ShopMate.Tests.Integration;

public class NotificationApiTests : IClassFixture<ShopMateApiFactory>
{
    private readonly ShopMateApiFactory _factory;

    public NotificationApiTests(ShopMateApiFactory factory)
    {
        _factory = factory;
        _factory.Clock.Now = new DateTimeOffset(2026, 12, 20, 6, 30, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task Customer_lists_sale_and_payment_notifications_and_marks_them_read()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        (int customerId, HttpClient customer) = await TestApi.CreateCustomerWithLoginAsync(_factory, shopkeeper);
        await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m));
        await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, customerId, 25m, "UPI"));

        using (customer)
        {
            JsonElement[] all = (await TestApi.ReadOkAsync(await customer.GetAsync("/api/notifications"))).EnumerateArray().ToArray();
            Assert.Equal(["PAYMENT_RECORDED", "SALE_RECORDED"], all.Select(n => n.GetProperty("type").GetString()));
            Assert.All(all, n => Assert.False(n.GetProperty("isRead").GetBoolean()));

            int firstId = all[0].GetProperty("notificationId").GetInt32();
            JsonElement read = await TestApi.ReadOkAsync(await customer.PostAsync($"/api/notifications/{firstId}/read", null));
            Assert.True(read.GetProperty("isRead").GetBoolean());
            Assert.Single((await TestApi.ReadOkAsync(await customer.GetAsync("/api/notifications?unreadOnly=true"))).EnumerateArray());

            JsonElement readAll = await TestApi.ReadOkAsync(await customer.PostAsync("/api/notifications/read-all", null));
            Assert.Equal(1, readAll.GetProperty("markedAsRead").GetInt32());
            Assert.Empty((await TestApi.ReadOkAsync(await customer.GetAsync("/api/notifications?unreadOnly=true"))).EnumerateArray());
        }
    }

    [Fact]
    public async Task Customers_cannot_read_or_mark_other_customers_notifications()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m, "PIECE");
        (int ownId, HttpClient own) = await TestApi.CreateCustomerWithLoginAsync(_factory, shopkeeper);
        (int otherId, HttpClient other) = await TestApi.CreateCustomerWithLoginAsync(_factory, shopkeeper);
        await TestApi.RecordSaleOkAsync(shopkeeper, otherId, (product, 1m));

        using (own)
        using (other)
        {
            int othersNotification = (await TestApi.ReadOkAsync(await other.GetAsync("/api/notifications")))[0].GetProperty("notificationId").GetInt32();

            Assert.Empty((await TestApi.ReadOkAsync(await own.GetAsync("/api/notifications"))).EnumerateArray());
            Assert.Equal(HttpStatusCode.NotFound, (await own.PostAsync($"/api/notifications/{othersNotification}/read", null)).StatusCode);
            Assert.False((await TestApi.ReadOkAsync(await other.GetAsync("/api/notifications")))[0].GetProperty("isRead").GetBoolean());
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await shopkeeper.GetAsync("/api/notifications")).StatusCode);
        _ = ownId;
    }

    [Fact]
    public async Task Due_date_check_creates_one_reminder_and_one_overdue_notification_per_unpaid_sale()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 100m, "PIECE");
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int unpaid = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m))).GetProperty("saleId").GetInt32();
        int paidCustomer = await TestApi.CreateCustomerAsync(shopkeeper);
        int paid = (await TestApi.RecordSaleOkAsync(shopkeeper, paidCustomer, (product, 1m))).GetProperty("saleId").GetInt32();
        await TestApi.ReadCreatedAsync(await TestApi.RecordPaymentAsync(shopkeeper, paidCustomer, 100m));

        await _factory.RunDueDateCheckAsync(); // day 0: due in 7 days, outside the 2-day window
        Assert.Equal(0, await CountAsync(unpaid, NotificationType.DueSoon));

        _factory.Clock.AdvanceDays(5);   // due in 2 days
        DueDateCheckResult first = await _factory.RunDueDateCheckAsync();
        DueDateCheckResult again = await _factory.RunDueDateCheckAsync();
        Assert.True(first.DueSoonCreated >= 1);
        Assert.Equal(0, again.DueSoonCreated);
        Assert.Equal(1, await CountAsync(unpaid, NotificationType.DueSoon));

        _factory.Clock.AdvanceDays(3);   // one day past the due date
        await _factory.RunDueDateCheckAsync();
        await _factory.RunDueDateCheckAsync();
        Assert.Equal(1, await CountAsync(unpaid, NotificationType.Overdue));
        Assert.Equal(1, await CountAsync(unpaid, NotificationType.DueSoon));

        Assert.Equal(0, await CountAsync(paid, NotificationType.DueSoon));
        Assert.Equal(0, await CountAsync(paid, NotificationType.Overdue));
    }

    [Fact]
    public async Task Sale_already_past_due_gets_only_an_overdue_notification()
    {
        using HttpClient shopkeeper = await TestApi.ShopkeeperAsync(_factory);
        int product = await TestApi.CreateProductAsync(shopkeeper, 10m, "PIECE");
        int customerId = await TestApi.CreateCustomerAsync(shopkeeper);
        int saleId = (await TestApi.RecordSaleOkAsync(shopkeeper, customerId, (product, 1m))).GetProperty("saleId").GetInt32();

        _factory.Clock.AdvanceDays(10); // the job was not running while the sale became due
        await _factory.RunDueDateCheckAsync();

        Assert.Equal(1, await CountAsync(saleId, NotificationType.Overdue));
        Assert.Equal(0, await CountAsync(saleId, NotificationType.DueSoon));
    }

    private async Task<int> CountAsync(int saleId, NotificationType type)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        ShopMateDbContext db = scope.ServiceProvider.GetRequiredService<ShopMateDbContext>();
        return await db.Notifications.CountAsync(n => n.CreditSaleId == saleId && n.Type == type);
    }
}
