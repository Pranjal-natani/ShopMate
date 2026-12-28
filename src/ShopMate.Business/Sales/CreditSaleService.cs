using System.Globalization;

using ShopMate.Business.Auth;
using ShopMate.Business.Customers;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Formatting;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;
using ShopMate.Business.Time;

namespace ShopMate.Business.Sales;

/// <summary>One requested line of a credit sale. Prices are never accepted from the client.</summary>
public sealed record SaleLine(int ProductId, decimal Quantity);

/// <param name="Replayed">True when an earlier sale with the same Idempotency-Key was returned instead of a new one.</param>
public sealed record SaleRecordingResult(CreditSale Sale, bool Replayed);

public sealed class CreditSaleService(
    ICustomerRepository customers,
    IProductRepository products,
    ICreditSaleRepository sales,
    INotificationRepository notifications,
    IAuditTrail auditTrail,
    IUnitOfWork unitOfWork,
    ShopClock clock)
{
    public const int MaxListResults = 200;

    /// <summary>
    /// Validates and records a credit sale in one transaction: the sale, its item snapshots, the customer's new
    /// outstanding balance, a notification and an audit entry. A concurrent sale or payment for the same
    /// customer makes one of the two fail with a conflict (Customer.RowVersion), so the credit limit cannot be
    /// exceeded by parallel requests.
    /// </summary>
    /// <remarks>
    /// The Idempotency-Key is mandatory (there is no keyless path). A repeated identical request returns the
    /// original sale (Replayed = true) and never records a second one; the same key with a different request is
    /// refused as a conflict. The key is stored on the sale in the same transaction under a unique index, so simultaneous
    /// duplicates cannot both commit.
    /// </remarks>
    public async Task<SaleRecordingResult> RecordAsync(
        int customerId, IReadOnlyList<SaleLine> lines, Caller caller, string? idempotencyKey, CancellationToken cancellationToken)
    {
        string key = IdempotencyRules.Require(idempotencyKey);
        ValidateLines(lines);

        string fingerprint = IdempotencyRules.ForSale(caller.UserId, customerId, lines);
        if (await FindReplayAsync(key, fingerprint, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        ValidatedSale request = new(customerId, lines, caller, key, fingerprint);
        try
        {
            return new SaleRecordingResult(await RecordNewAsync(request, cancellationToken), false);
        }
        catch (Exception exception) when (exception is ConflictException or DuplicateValueException)
        {
            // A simultaneous request with the same key may have committed first (unique index or customer row
            // version). Our transaction was rolled back, so nothing of this attempt exists; return the original.
            unitOfWork.DiscardChanges();
            if (await FindReplayAsync(key, fingerprint, cancellationToken) is { } original)
            {
                return original;
            }

            throw;
        }
    }

    /// <summary>Sale details. A Customer can only read their own sales (others are reported as not found).</summary>
    public async Task<CreditSale> GetAsync(int saleId, Caller caller, CancellationToken cancellationToken)
    {
        CreditSale sale = await sales.GetWithDetailsAsync(saleId, cancellationToken)
            ?? throw new NotFoundException($"Sale {saleId} was not found.");

        try
        {
            await customers.EnsureCanAccessAsync(sale.CustomerId, caller, cancellationToken);
        }
        catch (NotFoundException exception)
        {
            // Another customer's sale is reported exactly like a missing one.
            throw new NotFoundException($"Sale {saleId} was not found.", exception);
        }

        return sale;
    }

    public Task<IReadOnlyList<CreditSale>> ListAsync(
        int? customerId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        if (from is not null && to is not null && from > to)
        {
            throw new BusinessException("'from' must not be after 'to'.");
        }

        return sales.ListAsync(customerId, from, to, MaxListResults, cancellationToken);
    }

    private static void ValidateLines(IReadOnlyList<SaleLine> lines)
    {
        SaleLineRules.EnsureValidProductList(lines.Select(l => l.ProductId).ToList());
        foreach (SaleLine line in lines)
        {
            SaleLineRules.EnsureValidQuantity(line.ProductId, line.Quantity);
        }
    }

    private async Task<SaleRecordingResult?> FindReplayAsync(string key, string fingerprint, CancellationToken cancellationToken)
    {
        CreditSale? existing = await sales.GetByIdempotencyKeyAsync(key, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        return existing.IdempotencyRequestHash == fingerprint
            ? new SaleRecordingResult(existing, true)
            : throw new ConflictException(IdempotencyRules.KeyReusedMessage);
    }

    private async Task<CreditSale> RecordNewAsync(ValidatedSale request, CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            Customer customer = await customers.GetByIdAsync(request.CustomerId, ct)
                ?? throw new NotFoundException($"Customer {request.CustomerId} was not found.");
            EnsureCustomerCanBuy(customer);
            EnsureSaleDateNotBeforeRegistration(customer);
            Dictionary<int, Product> productsById = await LoadProductsAsync(request.Lines, ct);

            // The sale date is today in the shop's time zone; the entity sets the due date (sale date + 7 days).
            CreditSale sale = new(customer.Id, clock.Today, request.Caller.UserId, clock.UtcNow);
            AddItems(sale, request.Lines, productsById);
            EnsureTotalIsAllowed(customer, sale.TotalAmount);

            sale.SetIdempotency(request.IdempotencyKey, request.Fingerprint);
            customer.Charge(sale.TotalAmount, clock.UtcNow);
            sales.Add(sale);
            await unitOfWork.SaveChangesAsync(ct);

            NotifyCustomer(customer, sale);
            RecordAudit(customer, sale);
            await unitOfWork.SaveChangesAsync(ct);
            return sale;
        }, cancellationToken);
    }

    private static void EnsureCustomerCanBuy(Customer customer)
    {
        switch (customer.Status)
        {
            case CustomerStatus.Active:
                return;
            case CustomerStatus.Blocked:
                throw new BusinessException("The customer is blocked and cannot make new credit purchases.");
            default:
                throw new BusinessException("The customer is inactive and cannot make new credit purchases.");
        }
    }

    /// <summary>
    /// The sale date always comes from the server clock. A clock set behind the customer's registration (for example a
    /// manually changed system date) would otherwise record a sale dated before the customer existed.
    /// </summary>
    private void EnsureSaleDateNotBeforeRegistration(Customer customer)
    {
        DateOnly registeredOn = clock.DateOf(customer.CreatedAt);
        if (clock.Today < registeredOn)
        {
            throw new BusinessException(
                $"Today's date {DisplayFormat.Date(clock.Today)} is before the customer's registration on " +
                $"{DisplayFormat.Date(registeredOn)}. Check the server's date and time.");
        }
    }

    private async Task<Dictionary<int, Product>> LoadProductsAsync(IReadOnlyList<SaleLine> lines, CancellationToken cancellationToken)
    {
        IReadOnlyList<Product> found = await products.GetByIdsAsync(lines.Select(l => l.ProductId).ToList(), cancellationToken);
        return found.ToDictionary(p => p.Id);
    }

    private static void AddItems(CreditSale sale, IReadOnlyList<SaleLine> lines, Dictionary<int, Product> productsById)
    {
        foreach (SaleLine line in lines)
        {
            sale.AddItem(CreateItem(line, productsById));
        }
    }

    private static CreditSaleItem CreateItem(SaleLine line, Dictionary<int, Product> productsById)
    {
        if (!productsById.TryGetValue(line.ProductId, out Product? product))
        {
            throw new BusinessException($"Product {line.ProductId} does not exist.");
        }

        if (!product.IsActive)
        {
            throw new BusinessException($"Product '{product.Name}' is no longer offered and cannot be sold.");
        }

        SaleLineRules.EnsureQuantityFitsUnit(product.Name, product.Unit, line.Quantity);
        CreditSaleItem item = CreditSaleItem.FromProduct(product, line.Quantity);
        SaleLineRules.EnsurePositiveLineTotal(product.Name, item.LineTotal);
        return item;
    }

    private static void EnsureTotalIsAllowed(Customer customer, decimal total)
    {
        SaleLineRules.EnsureTotalWithinMaximum(total);
        if (total > customer.AvailableCredit)
        {
            throw new BusinessException(
                $"The sale total {DisplayFormat.Money(total)} exceeds the customer's available credit of {DisplayFormat.Money(customer.AvailableCredit)}.");
        }
    }

    private void NotifyCustomer(Customer customer, CreditSale sale)
    {
        notifications.Add(new Notification
        {
            CustomerId = customer.Id,
            Type = NotificationType.SaleRecorded,
            CreditSaleId = sale.Id,
            Message = $"Credit purchase #{sale.Id} of {DisplayFormat.Money(sale.TotalAmount)} recorded on {DisplayFormat.Date(sale.SaleDate)}. " +
                      $"Due by {DisplayFormat.Date(sale.DueDate)}. Outstanding balance: {DisplayFormat.Money(customer.OutstandingBalance)}.",
            CreatedAt = clock.UtcNow
        });
    }

    private void RecordAudit(Customer customer, CreditSale sale)
    {
        auditTrail.Record(sale.CreatedByUserId, "CreditSale.Created", nameof(CreditSale),
            sale.Id.ToString(CultureInfo.InvariantCulture), new
            {
                sale.CustomerId,
                sale.TotalAmount,
                SaleDate = DisplayFormat.Date(sale.SaleDate),
                DueDate = DisplayFormat.Date(sale.DueDate),
                Items = sale.Items.Select(i => new { i.ProductId, i.ProductName, Unit = i.Unit.ToString(), i.UnitPrice, i.Quantity, i.LineTotal }),
                OutstandingAfter = customer.OutstandingBalance
            });
    }

    /// <summary>A sale request that passed the input checks, with its idempotency key and fingerprint.</summary>
    private sealed record ValidatedSale(
        int CustomerId, IReadOnlyList<SaleLine> Lines, Caller Caller, string IdempotencyKey, string Fingerprint);
}
