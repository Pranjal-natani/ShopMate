using System.Globalization;

using ShopMate.Business.Auth;
using ShopMate.Business.Entities;
using ShopMate.Business.Enums;
using ShopMate.Business.Exceptions;
using ShopMate.Business.Formatting;
using ShopMate.Business.Persistence;
using ShopMate.Business.Rules;
using ShopMate.Business.Time;

namespace ShopMate.Business.Sales;

/// <summary>
/// One line of a corrected sale. <paramref name="UnitPrice"/> is an explicit price correction; when omitted, an
/// existing line keeps its historical snapshot price and a newly added product uses its current catalogue price.
/// </summary>
public sealed record CorrectionLine(int ProductId, decimal Quantity, decimal? UnitPrice = null);

/// <param name="OutstandingAfter">The customer's outstanding balance after the correction.</param>
public sealed record SaleCorrectionResult(
    CreditSale Sale, CreditSaleCorrection Correction, decimal OutstandingAfter, decimal AvailableCreditAfter);

/// <summary>
/// Corrects mistakes in recorded credit sales (Shopkeeper only). The sale keeps its date, due date and customer;
/// its item lines and total are replaced, the customer's outstanding balance changes by the difference, and a
/// correction record keeps complete before/after item snapshots with the reason.
/// </summary>
/// <remarks>
/// Payments are never changed by a correction: the new total must be at least the amount already paid, and a fully
/// paid sale cannot be corrected until a payment applied to it is reversed.
/// </remarks>
public sealed class SaleCorrectionService(
    ICustomerRepository customers,
    IProductRepository products,
    ICreditSaleRepository sales,
    ICreditSaleCorrectionRepository corrections,
    INotificationRepository notifications,
    IAuditTrail auditTrail,
    IUnitOfWork unitOfWork,
    ShopClock clock)
{
    /// <summary>
    /// Validates and applies the correction in one transaction. <paramref name="expectedCorrectionCount"/> is the
    /// sale's CorrectionCount the Shopkeeper saw; if the sale was corrected since, nothing changes (conflict). A payment,
    /// sale or reversal for the same customer committing at the same time also makes one of them fail
    /// (Customer.RowVersion and the sale's CorrectionCount are both checked on save).
    /// </summary>
    public async Task<SaleCorrectionResult> CorrectAsync(
        int saleId,
        int expectedCorrectionCount,
        string? reason,
        IReadOnlyList<CorrectionLine> lines,
        Caller caller,
        CancellationToken cancellationToken)
    {
        string validReason = ReasonRules.Require(reason, CreditSaleCorrection.MaxReasonLength);
        ValidateLines(lines);

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            CreditSale sale = await LoadCorrectableSaleAsync(saleId, expectedCorrectionCount, ct);
            Customer customer = await customers.GetByIdAsync(sale.CustomerId, ct)
                ?? throw new NotFoundException($"Customer {sale.CustomerId} was not found.");

            CorrectionPlan plan = await PlanAsync(sale, customer, lines, ct);
            EnsurePlanIsValid(sale, plan);
            EnsureCustomerCanTakeIncrease(customer, plan.Difference);

            CorrectSaleItems(sale, plan.PlannedItems);
            customer.ApplySaleCorrection(plan.Difference, clock.UtcNow);

            CreditSaleCorrection correction = AddCorrectionRecord(sale, plan, validReason, caller);
            NotifyCustomer(sale, customer, plan);
            RecordAudit(sale, customer, plan, correction);
            await unitOfWork.SaveChangesAsync(ct);
            return new SaleCorrectionResult(sale, correction, customer.OutstandingBalance, customer.AvailableCredit);
        }, cancellationToken);
    }

    /// <summary>Correction history of a sale, oldest first. The caller must already be authorized as the Shopkeeper.</summary>
    public async Task<IReadOnlyList<SaleCorrectionEntry>> ListAsync(int saleId, CancellationToken cancellationToken)
    {
        _ = await sales.GetWithDetailsAsync(saleId, cancellationToken)
            ?? throw new NotFoundException($"Sale {saleId} was not found.");
        return await corrections.ListForSaleAsync(saleId, cancellationToken);
    }

    private async Task<CreditSale> LoadCorrectableSaleAsync(int saleId, int expectedCorrectionCount, CancellationToken cancellationToken)
    {
        CreditSale sale = await sales.GetForCorrectionAsync(saleId, cancellationToken)
            ?? throw new NotFoundException($"Sale {saleId} was not found.");

        if (sale.CorrectionCount != expectedCorrectionCount)
        {
            throw new ConflictException("This sale was changed after you opened it. Reload the sale and try again.");
        }

        if (sale.Status == SaleStatus.Paid)
        {
            throw new ConflictException(
                "This sale is fully paid and cannot be corrected directly. Reverse the payment applied to it first.");
        }

        return sale;
    }

    private async Task<CorrectionPlan> PlanAsync(
        CreditSale sale, Customer customer, IReadOnlyList<CorrectionLine> lines, CancellationToken cancellationToken)
    {
        Dictionary<int, CreditSaleItem> existing = sale.Items.ToDictionary(i => i.ProductId);
        Dictionary<int, Product> addedProducts = await LoadAddedProductsAsync(lines, existing, cancellationToken);

        List<SaleItemSnapshot> plannedItems = lines
            .Select(line => existing.TryGetValue(line.ProductId, out CreditSaleItem? item)
                ? PlanLine(line, item.ProductName, item.Unit, line.UnitPrice ?? item.UnitPrice)
                : PlanNewProduct(line, addedProducts))
            .ToList();

        return new CorrectionPlan(
            SnapshotItems(sale), plannedItems, sale.TotalAmount, plannedItems.Sum(i => i.LineTotal), customer.OutstandingBalance);
    }

    private async Task<Dictionary<int, Product>> LoadAddedProductsAsync(
        IReadOnlyList<CorrectionLine> lines, Dictionary<int, CreditSaleItem> existing, CancellationToken cancellationToken)
    {
        List<int> addedIds = lines.Where(l => !existing.ContainsKey(l.ProductId)).Select(l => l.ProductId).ToList();
        return addedIds.Count == 0
            ? []
            : (await products.GetByIdsAsync(addedIds, cancellationToken)).ToDictionary(p => p.Id);
    }

    private static SaleItemSnapshot PlanNewProduct(CorrectionLine line, Dictionary<int, Product> addedProducts)
    {
        if (!addedProducts.TryGetValue(line.ProductId, out Product? product))
        {
            throw new BusinessException($"Product {line.ProductId} does not exist.");
        }

        if (!product.IsActive)
        {
            throw new BusinessException($"Product '{product.Name}' is no longer offered and cannot be added to a sale.");
        }

        // A new line uses the current catalogue price unless the Shopkeeper enters an explicit price.
        return PlanLine(line, product.Name, product.Unit, line.UnitPrice ?? product.SellingPrice);
    }

    private static SaleItemSnapshot PlanLine(CorrectionLine line, string name, MeasurementUnit unit, decimal unitPrice)
    {
        SaleLineRules.EnsureQuantityFitsUnit(name, unit, line.Quantity);
        decimal lineTotal = CreditSaleItem.CalculateLineTotal(line.Quantity, unitPrice);
        SaleLineRules.EnsurePositiveLineTotal(name, lineTotal);
        return new SaleItemSnapshot(line.ProductId, name, unit, unitPrice, line.Quantity, lineTotal);
    }

    private static void EnsurePlanIsValid(CreditSale sale, CorrectionPlan plan)
    {
        SaleLineRules.EnsureTotalWithinMaximum(plan.NewTotal);

        if (SameItems(plan.PreviousItems, plan.PlannedItems))
        {
            throw new BusinessException("The correction does not change the sale.");
        }

        if (plan.NewTotal < sale.PaidAmount)
        {
            throw new BusinessException(
                $"The corrected total {DisplayFormat.Money(plan.NewTotal)} is less than the {DisplayFormat.Money(sale.PaidAmount)} already paid on this sale. " +
                "Reverse the payment first if the sale must be reduced below the paid amount.");
        }
    }

    /// <summary>An increase is new credit: the same rules as a new sale apply to the additional amount.</summary>
    private static void EnsureCustomerCanTakeIncrease(Customer customer, decimal difference)
    {
        if (difference <= 0)
        {
            return;
        }

        if (customer.Status != CustomerStatus.Active)
        {
            throw new BusinessException(
                $"The customer is {customer.Status.ToString().ToLowerInvariant()}: a correction cannot increase the sale total.");
        }

        if (difference > customer.AvailableCredit)
        {
            throw new BusinessException(
                $"The correction adds {DisplayFormat.Money(difference)}, which exceeds the customer's available credit of {DisplayFormat.Money(customer.AvailableCredit)}.");
        }
    }

    /// <summary>
    /// Applies the planned lines and total to the sale. Sale items are never deleted by cascade (financial history),
    /// so the lines the sale dropped are deleted explicitly.
    /// </summary>
    private void CorrectSaleItems(CreditSale sale, IReadOnlyList<SaleItemSnapshot> plannedItems)
    {
        List<CreditSaleItem> correctedItems = plannedItems.Select(ToItem).ToList();
        foreach (CreditSaleItem dropped in sale.CorrectItems(correctedItems))
        {
            sales.RemoveItem(dropped);
        }
    }

    private static CreditSaleItem ToItem(SaleItemSnapshot line)
    {
        return new CreditSaleItem
        {
            ProductId = line.ProductId,
            ProductName = line.ProductName,
            Unit = line.Unit,
            UnitPrice = line.UnitPrice,
            Quantity = line.Quantity,
            LineTotal = line.LineTotal
        };
    }

    private CreditSaleCorrection AddCorrectionRecord(CreditSale sale, CorrectionPlan plan, string reason, Caller caller)
    {
        CreditSaleCorrection correction = new()
        {
            CreditSaleId = sale.Id,
            CustomerId = sale.CustomerId,
            Reason = reason,
            PreviousTotal = plan.PreviousTotal,
            NewTotal = plan.NewTotal,
            PaidAmount = sale.PaidAmount,
            PreviousItems = SaleItemSnapshot.Serialize(plan.PreviousItems),
            NewItems = SaleItemSnapshot.Serialize(SnapshotItems(sale)),
            CorrectedByUserId = caller.UserId,
            CorrectedAt = clock.UtcNow
        };
        corrections.Add(correction);
        return correction;
    }

    private void NotifyCustomer(CreditSale sale, Customer customer, CorrectionPlan plan)
    {
        notifications.Add(new Notification
        {
            CustomerId = sale.CustomerId,
            Type = NotificationType.SaleCorrected,
            CreditSaleId = sale.Id,
            Message = $"Credit purchase #{sale.Id} was corrected by the shop: total changed from {DisplayFormat.Money(plan.PreviousTotal)} to " +
                      $"{DisplayFormat.Money(plan.NewTotal)}. Due by {DisplayFormat.Date(sale.DueDate)}. " +
                      $"Outstanding balance: {DisplayFormat.Money(customer.OutstandingBalance)}.",
            CreatedAt = clock.UtcNow
        });
    }

    private void RecordAudit(CreditSale sale, Customer customer, CorrectionPlan plan, CreditSaleCorrection correction)
    {
        auditTrail.Record(correction.CorrectedByUserId, "CreditSale.Corrected", nameof(CreditSale),
            sale.Id.ToString(CultureInfo.InvariantCulture), new
            {
                sale.CustomerId,
                CorrectionNumber = sale.CorrectionCount,
                correction.Reason,
                plan.PreviousTotal,
                plan.NewTotal,
                sale.PaidAmount,
                Status = sale.Status.ToString(),
                plan.PreviousItems,
                NewItems = SnapshotItems(sale),
                plan.OutstandingBefore,
                OutstandingAfter = customer.OutstandingBalance
            });
    }

    /// <summary>The sale's item lines: saved lines in id order, then newly added lines (no id yet).</summary>
    private static IReadOnlyList<SaleItemSnapshot> SnapshotItems(CreditSale sale)
    {
        return sale.Items.OrderBy(i => i.Id == 0 ? int.MaxValue : i.Id).Select(SaleItemSnapshot.From).ToList();
    }

    private static bool SameItems(IReadOnlyList<SaleItemSnapshot> before, IReadOnlyList<SaleItemSnapshot> after)
    {
        return before.Count == after.Count
            && before.OrderBy(i => i.ProductId).Zip(after.OrderBy(i => i.ProductId))
                .All(pair => pair.First.ProductId == pair.Second.ProductId
                    && pair.First.Quantity == pair.Second.Quantity
                    && pair.First.UnitPrice == pair.Second.UnitPrice);
    }

    /// <summary>The same line rules as a new sale, plus a valid amount for an explicit price correction.</summary>
    private static void ValidateLines(IReadOnlyList<CorrectionLine> lines)
    {
        SaleLineRules.EnsureValidProductList(lines.Select(l => l.ProductId).ToList());
        foreach (CorrectionLine line in lines)
        {
            SaleLineRules.EnsureValidQuantity(line.ProductId, line.Quantity);
            if (line.UnitPrice is { } price)
            {
                MoneyRules.EnsureValid(price, "Unit price", allowZero: false);
            }
        }
    }

    /// <summary>What a correction changes: the sale's lines and total, and the customer's balance by the difference.</summary>
    private sealed record CorrectionPlan(
        IReadOnlyList<SaleItemSnapshot> PreviousItems,
        IReadOnlyList<SaleItemSnapshot> PlannedItems,
        decimal PreviousTotal,
        decimal NewTotal,
        decimal OutstandingBefore)
    {
        public decimal Difference => NewTotal - PreviousTotal;
    }
}
