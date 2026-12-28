using Moq;

using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Notifications;
using ShopMate.Business.Persistence;
using ShopMate.Business.Time;

namespace ShopMate.Tests.Unit;

public class DueDateNotificationServiceTests
{
    private readonly Mock<ICreditSaleRepository> _sales = new();
    private readonly Mock<INotificationRepository> _notifications = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly DueDateNotificationService _service;

    public DueDateNotificationServiceTests()
    {
        ShopClock clock = new(new TestClock(), TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        _service = new DueDateNotificationService(
            _sales.Object, _notifications.Object, _unitOfWork, new NotificationSettings { DueSoonDays = 2 }, clock);
    }

    [Fact]
    public async Task Queries_the_reminder_window_and_past_due_sales_from_the_stored_due_date()
    {
        DateOnly today = TestClock.StartDate;
        CreditSale soon = new(1, today.AddDays(-5), 1, DateTime.UtcNow) { TotalAmount = 100m };   // due in 2 days
        CreditSale late = new(2, today.AddDays(-9), 1, DateTime.UtcNow) { TotalAmount = 50m };    // 2 days overdue
        _sales.Setup(r => r.GetOpenSalesWithoutNotificationAsync(today, today.AddDays(2), NotificationType.DueSoon, It.IsAny<CancellationToken>()))
            .ReturnsAsync([soon]);
        _sales.Setup(r => r.GetOpenSalesWithoutNotificationAsync(null, today.AddDays(-1), NotificationType.Overdue, It.IsAny<CancellationToken>()))
            .ReturnsAsync([late]);

        DueDateCheckResult result = await _service.RunAsync(CancellationToken.None);

        Assert.Equal((1, 1, false), (result.DueSoonCreated, result.OverdueCreated, result.SkippedBecauseOfConcurrentRun));
        _notifications.Verify(n => n.Add(It.Is<Notification>(x => x.Type == NotificationType.DueSoon && x.CustomerId == 1 && x.Message.Contains("100.00"))), Times.Once);
        _notifications.Verify(n => n.Add(It.Is<Notification>(x => x.Type == NotificationType.Overdue && x.CustomerId == 2 && x.Message.Contains("50.00"))), Times.Once);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Nothing_to_do_saves_nothing()
    {
        _sales.Setup(r => r.GetOpenSalesWithoutNotificationAsync(It.IsAny<DateOnly?>(), It.IsAny<DateOnly>(), It.IsAny<NotificationType>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        DueDateCheckResult result = await _service.RunAsync(CancellationToken.None);

        Assert.Equal((0, 0), (result.DueSoonCreated, result.OverdueCreated));
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Concurrent_duplicate_is_reported_as_skipped_not_as_an_error()
    {
        CreditSale late = new(2, TestClock.StartDate.AddDays(-9), 1, DateTime.UtcNow) { TotalAmount = 50m };
        _sales.Setup(r => r.GetOpenSalesWithoutNotificationAsync(It.IsAny<DateOnly?>(), It.IsAny<DateOnly>(), It.IsAny<NotificationType>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([late]);
        _unitOfWork.FailNextSaveWith = new DuplicateValueException("UX_Notifications_CreditSaleId_Type_Reminders");

        DueDateCheckResult result = await _service.RunAsync(CancellationToken.None);

        // The batch that hit the duplicate is discarded and the job queries again, so the rest is not lost.
        Assert.True(result.SkippedBecauseOfConcurrentRun);
        Assert.Equal(1, result.OverdueCreated);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal(1, _unitOfWork.DiscardCount);
    }

    [Fact]
    public async Task Repeated_duplicates_give_up_until_the_next_run()
    {
        CreditSale late = new(2, TestClock.StartDate.AddDays(-9), 1, DateTime.UtcNow) { TotalAmount = 50m };
        _sales.Setup(r => r.GetOpenSalesWithoutNotificationAsync(It.IsAny<DateOnly?>(), It.IsAny<DateOnly>(), It.IsAny<NotificationType>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([late]);
        _unitOfWork.FailSavesWith = new DuplicateValueException("UX_Notifications_CreditSaleId_Type");

        DueDateCheckResult result = await _service.RunAsync(CancellationToken.None);

        Assert.Equal((0, 0, true), (result.DueSoonCreated, result.OverdueCreated, result.SkippedBecauseOfConcurrentRun));
        Assert.Equal(2, _unitOfWork.DiscardCount);
    }
}
