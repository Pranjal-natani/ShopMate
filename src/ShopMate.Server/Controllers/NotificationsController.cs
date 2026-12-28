using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Notifications;
using ShopMate.Server.Contracts.Notifications;
using ShopMate.Server.Extensions;

namespace ShopMate.Server.Controllers;

/// <summary>In-app notifications are created for customers (sales, payments, due-date reminders, overdue).</summary>
[ApiController]
[Route("api/notifications")]
[Authorize(Roles = UserRoles.Customer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class NotificationsController(NotificationService notificationService) : ControllerBase
{
    /// <summary>The authenticated customer's notifications, newest first (max 100).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<NotificationResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] bool unreadOnly, CancellationToken cancellationToken)
    {
        IReadOnlyList<Notification> notifications = await notificationService.ListAsync(User.GetCaller(), unreadOnly, cancellationToken);
        return Ok(notifications.Select(NotificationResponse.From).ToList());
    }

    /// <summary>Marks one of the customer's notifications as read.</summary>
    [HttpPost("{notificationId:int}/read")]
    [ProducesResponseType<NotificationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(int notificationId, CancellationToken cancellationToken)
    {
        Notification notification = await notificationService.MarkReadAsync(notificationId, User.GetCaller(), cancellationToken);
        return Ok(NotificationResponse.From(notification));
    }

    /// <summary>Marks all of the customer's notifications as read.</summary>
    [HttpPost("read-all")]
    [ProducesResponseType<MarkAllReadResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        return Ok(new MarkAllReadResponse(await notificationService.MarkAllReadAsync(User.GetCaller(), cancellationToken)));
    }
}
