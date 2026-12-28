using System.Globalization;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Formatting;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;
using ShopMate.Business.Time;

namespace ShopMate.Business.Payments;

/// <summary>An amount returned to one sale by a reversal.</summary>
public sealed record RestoredAllocation(CreditSale Sale, decimal Amount);

/// <param name="OutstandingAfterReversal">The customer's outstanding balance after the reversal.</param>
public sealed record PaymentReversalResult(
    Payment Payment, decimal OutstandingAfterReversal, IReadOnlyList<RestoredAllocation> Restored);

/// <summary>
/// Reverses a mistakenly recorded payment (Shopkeeper only). The payment and its FIFO allocations are kept as history;
/// the payment is marked reversed, the amounts it paid are returned to the sales it was applied to, and the customer's
/// outstanding balance increases by the payment amount. Later payments are not re-allocated. The correct payment is then
/// recorded as a new payment and allocated FIFO as usual.
/// </summary>
public sealed class PaymentReversalService(
    ICustomerRepository customers,
    IPaymentRepository payments,
    INotificationRepository notifications,
    IAuditTrail auditTrail,
    IUnitOfWork unitOfWork,
    ShopClock clock)
{
    /// <summary>
    /// Reverses the payment in one transaction. A payment can be reversed only once: a second request is a conflict, and two
    /// simultaneous requests cannot both commit (Payment.ReversedAt, the sales' CorrectionCount and Customer.RowVersion
    /// are concurrency tokens).
    /// </summary>
    public async Task<PaymentReversalResult> ReverseAsync(int paymentId, string? reason, Caller caller, CancellationToken cancellationToken)
    {
        string validReason = ReasonRules.Require(reason, Payment.MaxReasonLength);

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            Payment payment = await LoadReversiblePaymentAsync(paymentId, ct);
            Customer customer = await customers.GetByIdAsync(payment.CustomerId, ct)
                ?? throw new NotFoundException($"Customer {payment.CustomerId} was not found.");
            DateTime now = clock.UtcNow;

            List<ReturnedAmount> returned = ReturnAllocatedAmounts(payment);
            payment.Reverse(caller.UserId, now, validReason);
            decimal outstandingBefore = customer.OutstandingBalance;
            customer.RevertPayment(payment.Amount, now);

            NotifyCustomer(customer, payment, now);
            RecordAudit(caller, payment, validReason, returned, outstandingBefore, customer.OutstandingBalance);
            await unitOfWork.SaveChangesAsync(ct);
            return new PaymentReversalResult(
                payment, customer.OutstandingBalance, returned.Select(r => new RestoredAllocation(r.Sale, r.Amount)).ToList());
        }, cancellationToken);
    }

    private async Task<Payment> LoadReversiblePaymentAsync(int paymentId, CancellationToken cancellationToken)
    {
        Payment payment = await payments.GetForReversalAsync(paymentId, cancellationToken)
            ?? throw new NotFoundException($"Payment {paymentId} was not found.");
        if (payment.IsReversed)
        {
            throw new ConflictException($"Payment {paymentId} has already been reversed.");
        }

        return payment;
    }

    /// <summary>
    /// Takes every allocated amount back from its sale, in allocation order. A sale whose paid amount no longer
    /// contains its allocation throws, and the whole transaction rolls back.
    /// </summary>
    private static List<ReturnedAmount> ReturnAllocatedAmounts(Payment payment)
    {
        List<ReturnedAmount> returned = [];
        foreach (PaymentAllocation allocation in payment.Allocations.OrderBy(a => a.Id))
        {
            CreditSale sale = allocation.CreditSale;
            decimal paidBefore = sale.PaidAmount;
            sale.RevertPayment(allocation.Amount);
            returned.Add(new ReturnedAmount(sale, allocation.Amount, paidBefore));
        }

        return returned;
    }

    private void NotifyCustomer(Customer customer, Payment payment, DateTime now)
    {
        notifications.Add(new Notification
        {
            CustomerId = customer.Id,
            Type = NotificationType.PaymentReversed,
            PaymentId = payment.Id,
            Message = $"Payment #{payment.Id} of {DisplayFormat.Money(payment.Amount)} ({payment.Method.ToString().ToUpperInvariant()}) " +
                      $"recorded on {DisplayFormat.Date(payment.PaymentDate)} was reversed by the shop. " +
                      $"Outstanding balance: {DisplayFormat.Money(customer.OutstandingBalance)}.",
            CreatedAt = now
        });
    }

    private void RecordAudit(
        Caller caller, Payment payment, string reason, IReadOnlyList<ReturnedAmount> returned, decimal outstandingBefore, decimal outstandingAfter)
    {
        auditTrail.Record(caller.UserId, "Payment.Reversed", nameof(Payment), payment.Id.ToString(CultureInfo.InvariantCulture), new
        {
            payment.CustomerId,
            payment.Amount,
            Method = payment.Method.ToString(),
            PaymentDate = DisplayFormat.Date(payment.PaymentDate),
            payment.RecordedByUserId,
            Reason = reason,
            Allocations = returned.Select(r => new
            {
                SaleId = r.Sale.Id,
                r.Amount,
                r.PaidBefore,
                PaidAfter = r.Sale.PaidAmount,
                StatusAfter = r.Sale.Status.ToString()
            }),
            OutstandingBefore = outstandingBefore,
            OutstandingAfter = outstandingAfter
        });
    }

    /// <summary>An amount taken back from a sale, with the sale's paid amount before the reversal (for the audit).</summary>
    private sealed record ReturnedAmount(CreditSale Sale, decimal Amount, decimal PaidBefore);
}
