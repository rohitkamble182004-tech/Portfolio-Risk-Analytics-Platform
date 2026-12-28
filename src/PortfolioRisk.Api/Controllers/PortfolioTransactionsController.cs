using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/portfolios/{portfolioId:guid}/transactions")]
[Authorize]
public sealed class PortfolioTransactionsController(PortfolioRiskDbContext db, ITenantContext tenantContext) : ControllerBase
{
    public sealed record RecordTransactionRequest(string Ticker, string Side, decimal Quantity, decimal Price, decimal Fees = 0m, DateOnly? TradeDate = null, string? Notes = null);

    [HttpGet]
    [Authorize(Policy = PermissionConstants.PortfolioRead)]
    public async Task<IActionResult> List(Guid portfolioId, [FromQuery] int skip = 0, [FromQuery] int take = 100, CancellationToken cancellationToken = default)
    {
        var orgId = tenantContext.OrganizationId;
        if (orgId is null || orgId == Guid.Empty) return Forbid();
        var organizationId = orgId.Value;
        var exists = await db.Portfolios.AsNoTracking().AnyAsync(p => p.Id == portfolioId && p.OrganizationId == organizationId, cancellationToken);
        if (!exists) return NotFound();

        take = Math.Clamp(take, 1, 200);
        skip = Math.Max(0, skip);
        var query = db.PortfolioTransactions.AsNoTracking()
            .Where(t => t.PortfolioId == portfolioId && t.OrganizationId == organizationId && !t.IsDeleted)
            .OrderByDescending(t => t.TradeDate).ThenByDescending(t => t.CreatedAtUtc);

        var total = await query.CountAsync(cancellationToken);
        var items = await query.Skip(skip).Take(take)
            .Select(t => new { t.Id, t.Ticker, t.Side, t.Quantity, t.Price, t.Fees, total = (t.Quantity * t.Price) + (t.Side == "BUY" ? t.Fees : -t.Fees), tradeDate = t.TradeDate, t.Notes, t.CreatedAtUtc })
            .ToListAsync(cancellationToken);

        return Ok(new { items, total, skip, take });
    }

    [HttpPost]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> Create(Guid portfolioId, [FromBody] RecordTransactionRequest request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId;
        if (orgId is null || orgId == Guid.Empty) return Forbid();
        var organizationId = orgId.Value;
        var portfolio = await db.Portfolios.Include(p => p.Holdings).FirstOrDefaultAsync(p => p.Id == portfolioId && p.OrganizationId == organizationId, cancellationToken);
        if (portfolio is null) return NotFound();

        string ticker;
        string side;
        try
        {
            ticker = (request.Ticker ?? string.Empty).Trim().ToUpperInvariant();
            side = (request.Side ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(ticker)) return Problem(title: "Invalid transaction", detail: "Ticker is required.", statusCode: 400);
            if (side is not ("BUY" or "SELL" or "DIVIDEND")) return Problem(title: "Invalid transaction", detail: "Side must be BUY, SELL, or DIVIDEND.", statusCode: 400);
            if (request.Quantity <= 0) return Problem(title: "Invalid transaction", detail: "Quantity must be > 0.", statusCode: 400);
            if (request.Price < 0) return Problem(title: "Invalid transaction", detail: "Price must be >= 0.", statusCode: 400);
            if (request.Fees < 0) return Problem(title: "Invalid transaction", detail: "Fees must be >= 0.", statusCode: 400);
        }
        catch (Exception ex)
        {
            return Problem(title: "Invalid transaction", detail: ex.Message, statusCode: 400);
        }

        var holding = portfolio.Holdings.FirstOrDefault(h => string.Equals(h.Ticker, ticker, StringComparison.OrdinalIgnoreCase));
        if (side == "SELL")
        {
            var heldQty = holding?.Quantity ?? 0m;
            if (request.Quantity > heldQty)
                return Problem(title: "Invalid SELL", detail: $"Cannot sell {request.Quantity} {ticker}; only {heldQty} held.", statusCode: 400);
        }

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        var entity = new PortfolioTransaction(Guid.NewGuid(), portfolioId, organizationId, ticker, side, request.Quantity, request.Price, request.Fees, request.TradeDate ?? DateOnly.FromDateTime(DateTime.UtcNow.Date), request.Notes, DateTimeOffset.UtcNow);
        db.PortfolioTransactions.Add(entity);

        // Update holdings (weighted avg cost on BUY; reduce qty on SELL)
        if (side == "BUY")
        {
            if (holding is null)
            {
                var newHolding = Holding.Create(portfolioId, organizationId, ticker, request.Quantity, request.Price, "equity");
                db.Holdings.Add(newHolding);
                portfolio.Holdings.Add(newHolding);
            }
            else
            {
                var newQty = holding.Quantity + request.Quantity;
                var newAvg = newQty == 0 ? request.Price : ((holding.AvgCost * holding.Quantity) + (request.Price * request.Quantity)) / newQty;
                holding.Update(newQty, newAvg, holding.AssetClass);
            }
        }
        else if (side == "SELL" && holding is not null)
        {
            var newQty = holding.Quantity - request.Quantity;
            if (newQty <= 0m)
            {
                db.Holdings.Remove(holding);
            }
            else
            {
                holding.Update(newQty, holding.AvgCost, holding.AssetClass); // avg cost unchanged on sell
            }
        }
        // DIVIDEND: record only (no holding quantity change)

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new { entity.Id, entity.Ticker, entity.Side, entity.Quantity, entity.Price, entity.Fees, tradeDate = entity.TradeDate, entity.Notes, entity.CreatedAtUtc });
    }

    [HttpDelete("{transactionId:guid}")]
    [Authorize(Policy = PermissionConstants.PortfolioWrite)]
    public async Task<IActionResult> Delete(Guid portfolioId, Guid transactionId, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId;
        if (orgId is null || orgId == Guid.Empty) return Forbid();
        var organizationId = orgId.Value;
        var entity = await db.PortfolioTransactions.FirstOrDefaultAsync(t => t.Id == transactionId && t.PortfolioId == portfolioId && t.OrganizationId == organizationId && !t.IsDeleted, cancellationToken);
        if (entity is null) return NotFound();
        entity.SoftDelete(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
