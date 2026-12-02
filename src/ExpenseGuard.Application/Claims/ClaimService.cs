using ExpenseGuard.Application.Abstractions;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace ExpenseGuard.Application.Claims;

public sealed class ClaimService(
    IAppDbContext db,
    TimeProvider timeProvider,
    ICurrentUser currentUser,
    PolicyCheckService policyCheck)
{
    private const string EntityName = "Claim";

    public async Task<PagedResult<ClaimSummaryDto>> ListAsync(ClaimQuery query, CancellationToken cancellationToken)
    {
        ClaimValidator.Validate(query).ThrowIfInvalid();

        var claims = db.Claims.AsNoTracking();
        if (query.EmployeeId is { } employeeId)
        {
            claims = claims.Where(c => c.EmployeeId == employeeId);
        }

        if (query.Status is { } status)
        {
            claims = claims.Where(c => c.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = SearchPattern.Contains(query.Search);
            claims = claims.Where(c => EF.Functions.Like(c.Title, pattern, SearchPattern.EscapeCharacter));
        }

        if (query.SubmittedFrom is { } from)
        {
            var start = from.StartOfDayUtc();
            claims = claims.Where(c => c.SubmittedAt >= start);
        }

        if (query.SubmittedTo is { } to)
        {
            var end = to.AddDays(1).StartOfDayUtc();
            claims = claims.Where(c => c.SubmittedAt < end);
        }

        if (query.MinTotal is { } minTotal)
        {
            claims = claims.Where(c => c.Total >= minTotal);
        }

        if (query.MaxTotal is { } maxTotal)
        {
            claims = claims.Where(c => c.Total <= maxTotal);
        }

        var summaries =
            from c in claims
            join e in db.Employees on c.EmployeeId equals e.Id
            orderby c.CreatedAt descending, c.Id descending
            select new ClaimSummaryDto(
                c.Id,
                c.EmployeeId,
                e.EmployeeNumber,
                e.DisplayName,
                c.Title,
                c.Status,
                c.Total,
                c.Lines.Count(),
                c.CreatedAt,
                c.SubmittedAt,
                c.DecidedAt,
                c.PaidAt);

        return await summaries.ToPagedResultAsync(query, cancellationToken);
    }

    public async Task<ClaimDetailDto> GetAsync(int id, CancellationToken cancellationToken) =>
        await ToDetailAsync(await LoadAsync(id, cancellationToken), cancellationToken);

    public async Task<ClaimDetailDto> CreateAsync(CreateClaimRequest request, CancellationToken cancellationToken)
    {
        ClaimValidator.Validate(request).ThrowIfInvalid();

        var employee = await db.Employees.FindRequiredAsync(request.EmployeeId!.Value, "Employee", cancellationToken);
        var claim = new ExpenseClaim(employee, request.Title!, timeProvider.GetUtcNow());
        db.Claims.Add(claim);
        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(claim, cancellationToken);
    }

    public async Task<ClaimDetailDto> UpdateAsync(int id, UpdateClaimRequest request, CancellationToken cancellationToken)
    {
        ClaimValidator.Validate(request).ThrowIfInvalid();

        var claim = await LoadAsync(id, cancellationToken);
        claim.Retitle(request.Title!, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(claim, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var claim = await LoadAsync(id, cancellationToken);
        claim.EnsureCanBeDeleted();
        db.Claims.Remove(claim);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<ExpenseLineDto> AddLineAsync(int claimId, LineRequest request, CancellationToken cancellationToken)
    {
        ClaimValidator.Validate(request).ThrowIfInvalid();

        var claim = await LoadAsync(claimId, cancellationToken);
        var category = await FindCategoryAsync(request, cancellationToken);
        var line = claim.AddLine(category, request.ToDetails(), timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return ExpenseLineDto.From(line, category);
    }

    public async Task<ExpenseLineDto> UpdateLineAsync(int claimId, int lineId, LineRequest request, CancellationToken cancellationToken)
    {
        ClaimValidator.Validate(request).ThrowIfInvalid();

        var claim = await LoadAsync(claimId, cancellationToken);
        var category = await FindCategoryAsync(request, cancellationToken);
        claim.UpdateLine(lineId, category, request.ToDetails(), timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return ExpenseLineDto.From(claim.Lines.First(l => l.Id == lineId), category);
    }

    public async Task RemoveLineAsync(int claimId, int lineId, CancellationToken cancellationToken)
    {
        var claim = await LoadAsync(claimId, cancellationToken);
        claim.RemoveLine(lineId, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<PolicyCheckDto> CheckPolicyAsync(int id, CancellationToken cancellationToken)
    {
        var claim = await LoadAsync(id, cancellationToken);
        var result = await policyCheck.CheckAsync(claim, cancellationToken);
        return new PolicyCheckDto(claim.Id, !result.HasViolations, result.Violations);
    }

    public async Task<ClaimDetailDto> SubmitAsync(int id, CancellationToken cancellationToken)
    {
        var claim = await LoadAsync(id, cancellationToken);
        ExpenseClaim.Transitions.EnsureCanTransition(claim.Status, ClaimStatus.Submitted);
        var result = await policyCheck.CheckAsync(claim, cancellationToken);
        claim.Submit(result, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(claim, cancellationToken);
    }

    public async Task<ClaimDetailDto> ApproveAsync(int id, ApproveClaimRequest? request, CancellationToken cancellationToken)
    {
        request ??= new ApproveClaimRequest(null);
        ClaimValidator.Validate(request).ThrowIfInvalid();

        var claim = await LoadAsync(id, cancellationToken);
        claim.Approve(currentUser.Name, request.Comment, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(claim, cancellationToken);
    }

    public async Task<ClaimDetailDto> RejectAsync(int id, RejectClaimRequest request, CancellationToken cancellationToken)
    {
        ClaimValidator.Validate(request).ThrowIfInvalid();

        var claim = await LoadAsync(id, cancellationToken);
        claim.Reject(currentUser.Name, request.Reason!, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(claim, cancellationToken);
    }

    public async Task<ClaimDetailDto> PayAsync(int id, PayClaimRequest? request, CancellationToken cancellationToken)
    {
        request ??= new PayClaimRequest(null);
        ClaimValidator.Validate(request).ThrowIfInvalid();

        var claim = await LoadAsync(id, cancellationToken);
        claim.MarkPaid(request.PaymentReference, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(claim, cancellationToken);
    }

    private async Task<ExpenseClaim> LoadAsync(int id, CancellationToken cancellationToken) =>
        await db.Claims
            .Include(c => c.Lines)
            .Include(c => c.Decisions)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
        ?? throw new NotFoundException(EntityName, id);

    private Task<ExpenseCategory> FindCategoryAsync(LineRequest request, CancellationToken cancellationToken) =>
        db.Categories.FindRequiredAsync(request.CategoryId!.Value, "Category", cancellationToken);

    private async Task<ClaimDetailDto> ToDetailAsync(ExpenseClaim claim, CancellationToken cancellationToken)
    {
        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == claim.EmployeeId, cancellationToken);
        var categoryIds = claim.Lines.Select(l => l.CategoryId).Distinct().ToList();
        var categories = await db.Categories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        return ClaimDetailDto.From(claim, employee, categories);
    }
}
