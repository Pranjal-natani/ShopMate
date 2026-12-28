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

/// <param name="OutstandingAfterPayment">
/// The customer's outstanding balance after this payment; for a replayed payment, the current balance.
/// </param>
/// <param name="Replayed">True when an earlier payment with the same Idempotency-Key was returned instead of a new one.</param>
public sealed record PaymentResult(Payment Payment, decimal OutstandingAfterPayment, bool Replayed = false);

/// <summary>
/// Records verified Cash/UPI payments and allocates them FIFO. There is no payment
/// gateway: the Shopkeeper confirms the money was received before recording it.
/// </summary>
public sealed class PaymentService(
    ICustomerRepository customers,
    ICreditSaleRepository sales,
    IPaymentRepository payments,
    INotificationRepository notifications,
    IAuditTrail auditTrail,
    IUnitOfWork unitOfWork,
    ShopClock clock)
{
    /// <summary>
    /// Records the payment and allocates it to the oldest outstanding sales first (SaleDate, then sale id),
    /// all in one transaction. Concurrent payments or sales for the same customer conflict on Customer.RowVersion,
    /// so the outstanding balance can never be paid twice or go negative.
    /// </summary>
    /// <param name="paymentDate">Date the money was received; defaults to today. Must not be in the future.</param>
    /// <remarks>
    /// The Idempotency-Key is mandatory (there is no keyless path). A repeated identical request returns the
    /// original payment (Replayed = true) and never records or allocates a second one; the same key with a different
    /// request is refused as a conflict. The key is stored on the payment in the same transaction under a unique index, so
    /// simultaneous duplicates cannot both commit.
    /// </remarks>
    public async Task<PaymentResult> RecordAsync(
        int customerId,
        decimal amount,
        PaymentMethod method,
        DateOnly? paymentDate,
        Caller caller,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        string key = IdempotencyRules.Require(idempotencyKey);
        EnsureValidAmountAndMethod(amount, method);
        DateOnly date = ResolvePaymentDate(paymentDate);

        string fingerprint = IdempotencyRules.ForPayment(caller.UserId, customerId, amount, method, paymentDate);
        if (await FindReplayAsync(key, fingerprint, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        ValidatedPayment request = new(customerId, amount, method, date, caller, key, fingerprint);
        try
        {
            return await RecordNewAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is ConflictException or DuplicateValueException)
        {
            // A simultaneous request with the same key may have committed first; ours was rolled back entirely.
            unitOfWork.DiscardChanges();
            if (await FindReplayAsync(key, fingerprint, cancellationToken) is { } original)
            {
                return original;
            }

            throw;
        }
    }

    private static void EnsureValidAmountAndMethod(decimal amount, PaymentMethod method)
    {
        MoneyRules.EnsureValid(amount, "Payment amount", allowZero: false);
        if (!Enum.IsDefined(method))
        {
            throw new BusinessException("Unknown payment method.");
        }
    }

    private DateOnly ResolvePaymentDate(DateOnly? paymentDate)
    {
        DateOnly today = clock.Today;
        DateOnly date = paymentDate ?? today;
        if (date > today)
        {
            throw new BusinessException("The payment date cannot be in the future.");
        }

        return date;
    }

    private async Task<PaymentResult?> FindReplayAsync(string key, string fingerprint, CancellationToken cancellationToken)
    {
        Payment? existing = await payments.GetByIdempotencyKeyAsync(key, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        if (existing.IdempotencyRequestHash != fingerprint)
        {
            throw new ConflictException(IdempotencyRules.KeyReusedMessage);
        }

        // Customers are never deleted and a payment always belongs to one, so a missing customer is a broken invariant.
        Customer customer = await customers.GetByIdAsync(existing.CustomerId, cancellationToken)
            ?? throw new InvalidOperationException($"Payment {existing.Id} refers to missing customer {existing.CustomerId}.");
        return new PaymentResult(existing, customer.OutstandingBalance, Replayed: true);
    }

    private async Task<PaymentResult> RecordNewAsync(ValidatedPayment request, CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            Customer customer = await customers.GetByIdAsync(request.CustomerId, ct)
                ?? throw new NotFoundException($"Customer {request.CustomerId} was not found.");
            EnsureAmountFitsOutstanding(customer, request.Amount);

            Payment payment = CreatePayment(customer, request);
            List<(CreditSale Sale, decimal Amount)> allocations = await PlanFifoAllocationAsync(customer, request.Amount, ct);
            ApplyAllocations(payment, allocations);
            customer.ApplyPayment(request.Amount, clock.UtcNow);
            payments.Add(payment);
            await unitOfWork.SaveChangesAsync(ct);

            NotifyCustomer(customer, payment);
            RecordAudit(customer, payment);
            await unitOfWork.SaveChangesAsync(ct);
            return new PaymentResult(payment, customer.OutstandingBalance);
        }, cancellationToken);
    }

    private static void EnsureAmountFitsOutstanding(Customer customer, decimal amount)
    {
        if (customer.OutstandingBalance <= 0)
        {
            throw new BusinessException("The customer has no outstanding balance.");
        }

        if (amount > customer.OutstandingBalance)
        {
            throw new BusinessException(
                $"The payment of {DisplayFormat.Money(amount)} exceeds the outstanding balance of {DisplayFormat.Money(customer.OutstandingBalance)}.");
        }
    }

    private Payment CreatePayment(Customer customer, ValidatedPayment request)
    {
        return new Payment
        {
            CustomerId = customer.Id,
            Amount = request.Amount,
            Method = request.Method,
            PaymentDate = request.PaymentDate,
            CreatedAt = clock.UtcNow,
            RecordedByUserId = request.Caller.UserId,
            IdempotencyKey = request.IdempotencyKey,
            IdempotencyRequestHash = request.Fingerprint
        };
    }

    /// <summary>
    /// Splits the amount over the open sales, oldest first, and validates the complete plan before any sale changes.
    /// </summary>
    private async Task<List<(CreditSale Sale, decimal Amount)>> PlanFifoAllocationAsync(
        Customer customer, decimal amount, CancellationToken cancellationToken)
    {
        List<(CreditSale Sale, decimal Amount)> plan = [];
        decimal remaining = amount;
        foreach (CreditSale sale in await sales.GetOpenSalesInFifoOrderAsync(customer.Id, cancellationToken))
        {
            if (remaining == 0)
            {
                break;
            }

            decimal applied = Math.Min(sale.BalanceDue, remaining);
            plan.Add((sale, applied));
            remaining -= applied;
        }

        if (remaining != 0)
        {
            // Customer.OutstandingBalance must always equal the sum of its open sales. Refuse to record
            // anything if that invariant is broken; the transaction is rolled back.
            throw new InvalidOperationException(
                $"Customer {customer.Id}: outstanding balance {customer.OutstandingBalance} does not match the open sales.");
        }

        return plan;
    }

    private static void ApplyAllocations(Payment payment, IReadOnlyList<(CreditSale Sale, decimal Amount)> allocations)
    {
        foreach ((CreditSale sale, decimal applied) in allocations)
        {
            sale.ApplyPayment(applied);
            payment.Allocations.Add(new PaymentAllocation { CreditSale = sale, CustomerId = payment.CustomerId, Amount = applied });
        }
    }

    private void NotifyCustomer(Customer customer, Payment payment)
    {
        notifications.Add(new Notification
        {
            CustomerId = customer.Id,
            Type = NotificationType.PaymentRecorded,
            PaymentId = payment.Id,
            Message = $"Payment of {DisplayFormat.Money(payment.Amount)} ({payment.Method.ToString().ToUpperInvariant()}) received on " +
                      $"{DisplayFormat.Date(payment.PaymentDate)}. Outstanding balance: {DisplayFormat.Money(customer.OutstandingBalance)}.",
            CreatedAt = clock.UtcNow
        });
    }

    private void RecordAudit(Customer customer, Payment payment)
    {
        auditTrail.Record(payment.RecordedByUserId, "Payment.Recorded", nameof(Payment),
            payment.Id.ToString(CultureInfo.InvariantCulture), new
            {
                payment.CustomerId,
                payment.Amount,
                Method = payment.Method.ToString(),
                PaymentDate = DisplayFormat.Date(payment.PaymentDate),
                Allocations = payment.Allocations.Select(a => new { SaleId = a.CreditSale.Id, a.Amount }),
                OutstandingAfter = customer.OutstandingBalance
            });
    }

    /// <summary>A payment request that passed the input checks, with its resolved date and idempotency fingerprint.</summary>
    private sealed record ValidatedPayment(
        int CustomerId,
        decimal Amount,
        PaymentMethod Method,
        DateOnly PaymentDate,
        Caller Caller,
        string IdempotencyKey,
        string Fingerprint);
}
