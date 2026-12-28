namespace PortfolioRisk.Domain;

public sealed class PortfolioTransaction
{
    private PortfolioTransaction() { }

    public PortfolioTransaction(
        Guid id,
        Guid portfolioId,
        Guid organizationId,
        string ticker,
        string side,
        decimal quantity,
        decimal price,
        decimal fees,
        DateOnly tradeDate,
        string? notes,
        DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("Transaction id is required.", nameof(id));
        if (portfolioId == Guid.Empty) throw new ArgumentException("Portfolio id is required.", nameof(portfolioId));
        if (organizationId == Guid.Empty) throw new ArgumentException("Organization id is required.", nameof(organizationId));
        if (string.IsNullOrWhiteSpace(ticker)) throw new ArgumentException("Ticker is required.", nameof(ticker));
        var normalizedSide = (side ?? string.Empty).Trim().ToUpperInvariant();
        if (normalizedSide is not ("BUY" or "SELL" or "DIVIDEND"))
            throw new ArgumentException("Side must be BUY, SELL, or DIVIDEND.", nameof(side));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be > 0.");
        if (price < 0) throw new ArgumentOutOfRangeException(nameof(price), "Price must be >= 0.");
        if (fees < 0) throw new ArgumentOutOfRangeException(nameof(fees), "Fees must be >= 0.");

        Id = id;
        PortfolioId = portfolioId;
        OrganizationId = organizationId;
        Ticker = ticker.Trim().ToUpperInvariant();
        Side = normalizedSide;
        Quantity = quantity;
        Price = price;
        Fees = fees;
        TradeDate = tradeDate;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid PortfolioId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Ticker { get; private set; } = string.Empty;
    public string Side { get; private set; } = string.Empty; // BUY|SELL|DIVIDEND
    public decimal Quantity { get; private set; }
    public decimal Price { get; private set; }
    public decimal Fees { get; private set; }
    public DateOnly TradeDate { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public void SoftDelete(DateTimeOffset utcNow)
    {
        if (IsDeleted) return;
        IsDeleted = true;
        DeletedAtUtc = utcNow;
    }
}
