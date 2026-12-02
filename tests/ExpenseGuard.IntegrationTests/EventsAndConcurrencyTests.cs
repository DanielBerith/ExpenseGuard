using System.Net;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseGuard.IntegrationTests;

public class DomainEventDispatchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api("approver9");

    [Fact]
    public async Task Submitting_dispatches_claim_submitted()
    {
        var submitted = await _api.SubmittedClaimAsync(amount: 33m);

        var dispatched = Assert.Single(factory.Events.Received<ClaimSubmitted>(), e => e.ClaimId == submitted.Id);
        Assert.Equal((submitted.EmployeeId, 33m), (dispatched.EmployeeId, dispatched.Total));
    }

    [Fact]
    public async Task Approving_dispatches_claim_approved_with_the_approver()
    {
        var approved = await _api.ApprovedClaimAsync();

        var dispatched = Assert.Single(factory.Events.Received<ClaimApproved>(), e => e.ClaimId == approved.Id);
        Assert.Equal("approver9", dispatched.ApprovedBy);
    }

    [Fact]
    public async Task Rejecting_dispatches_claim_rejected_with_the_reason()
    {
        var submitted = await _api.SubmittedClaimAsync();
        await _api.RejectAsync(submitted.Id, "Missing project code");

        var dispatched = Assert.Single(factory.Events.Received<ClaimRejected>(), e => e.ClaimId == submitted.Id);
        Assert.Equal("Missing project code", dispatched.Reason);
    }

    [Fact]
    public async Task Failed_submission_dispatches_nothing()
    {
        var employee = await _api.CreateEmployeeAsync();
        var claim = await _api.CreateClaimAsync(employee.Id);

        await (await _api.SubmitAsync(claim.Id)).ShouldHaveStatusAsync(HttpStatusCode.UnprocessableEntity);

        Assert.DoesNotContain(factory.Events.Received<ClaimSubmitted>(), e => e.ClaimId == claim.Id);
    }

    [Fact]
    public async Task Paying_raises_no_event()
    {
        var approved = await _api.ApprovedClaimAsync();
        var countBefore = factory.Events.Received<ClaimApproved>().Count + factory.Events.Received<ClaimSubmitted>().Count;

        await _api.PayAsync(approved.Id);

        Assert.Equal(countBefore, factory.Events.Received<ClaimApproved>().Count + factory.Events.Received<ClaimSubmitted>().Count);
    }
}

public class ConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly TestApi _api = factory.Api();

    [Fact]
    public async Task Version_increases_with_every_update()
    {
        var draft = await _api.DraftClaimAsync();
        var before = await factory.WithDbContextAsync(db => db.Claims.Where(c => c.Id == draft.Claim.Id).Select(c => c.Version).SingleAsync());

        await _api.SubmitAsync(draft.Claim.Id);

        var after = await factory.WithDbContextAsync(db => db.Claims.Where(c => c.Id == draft.Claim.Id).Select(c => c.Version).SingleAsync());
        Assert.Equal(before + 1, after);
    }

    [Fact]
    public async Task Saving_a_stale_claim_is_a_conflict()
    {
        var submitted = await _api.SubmittedClaimAsync();
        var now = factory.Time.GetUtcNow();

        await using var firstScope = factory.Services.CreateAsyncScope();
        await using var secondScope = factory.Services.CreateAsyncScope();
        var first = firstScope.ServiceProvider.GetRequiredService<ExpenseGuard.Infrastructure.Persistence.AppDbContext>();
        var second = secondScope.ServiceProvider.GetRequiredService<ExpenseGuard.Infrastructure.Persistence.AppDbContext>();
        var firstCopy = await first.Claims.Include(c => c.Decisions).SingleAsync(c => c.Id == submitted.Id);
        var secondCopy = await second.Claims.Include(c => c.Decisions).SingleAsync(c => c.Id == submitted.Id);

        firstCopy.Approve("approver1", null, now);
        await first.SaveChangesAsync();
        secondCopy.Reject("approver2", "Too expensive", now);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => second.SaveChangesAsync());
        Assert.Equal(ClaimStatus.Approved, (await _api.GetClaimAsync(submitted.Id)).Status);
    }

    [Fact]
    public async Task Stale_write_through_the_api_returns_409()
    {
        var submitted = await _api.SubmittedClaimAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ExpenseGuard.Infrastructure.Persistence.AppDbContext>();
        var stale = await db.Claims.Include(c => c.Decisions).SingleAsync(c => c.Id == submitted.Id);
        await (await _api.ApproveAsync(submitted.Id)).ShouldHaveStatusAsync(HttpStatusCode.OK);
        stale.Reject("approver2", "Too expensive", factory.Time.GetUtcNow());

        var exception = await Assert.ThrowsAsync<ConcurrencyConflictException>(() => db.SaveChangesAsync());

        Assert.Contains("changed by another request", exception.Message, StringComparison.Ordinal);
    }
}
