using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;
using ExpenseGuard.Domain.Policies;

namespace ExpenseGuard.UnitTests.Domain;

public class ExpenseClaimTests
{
    private static readonly DateTimeOffset Later = TestData.Now.AddHours(2);

    [Fact]
    public void New_claim_is_a_draft_owned_by_the_employee()
    {
        var claim = new ExpenseClaim(TestData.Employee(7), "  Trip  ", TestData.Now);

        Assert.Equal(ClaimStatus.Draft, claim.Status);
        Assert.Equal(7, claim.EmployeeId);
        Assert.Equal("Trip", claim.Title);
        Assert.Equal(0m, claim.Total);
        Assert.Equal(TestData.Now, claim.CreatedAt);
        Assert.Equal(TestData.Now, claim.UpdatedAt);
        Assert.Null(claim.SubmittedAt);
        Assert.True(claim.IsEditable);
        Assert.Empty(claim.DomainEvents);
    }

    [Fact]
    public void Inactive_employee_cannot_raise_a_claim()
    {
        var exception = Assert.Throws<BusinessRuleException>(() => new ExpenseClaim(TestData.Employee(active: false), "Trip", TestData.Now));

        Assert.Equal("employee_inactive", exception.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Claim_needs_a_title(string title)
    {
        Assert.Throws<BusinessRuleException>(() => new ExpenseClaim(TestData.Employee(), title, TestData.Now));
    }

    [Fact]
    public void Claim_title_has_a_maximum_length()
    {
        Assert.Throws<BusinessRuleException>(() =>
            new ExpenseClaim(TestData.Employee(), new string('x', ExpenseClaim.TitleMaxLength + 1), TestData.Now));
    }

    [Fact]
    public void Adding_lines_updates_the_total_and_the_change_time()
    {
        var claim = TestData.Claim();
        var category = TestData.Category();

        claim.AddLine(category, TestData.Line(12.50m), TestData.Now);
        claim.AddLine(category, TestData.Line(7.25m), Later);

        Assert.Equal(2, claim.Lines.Count);
        Assert.Equal(19.75m, claim.Total);
        Assert.Equal(Later, claim.UpdatedAt);
    }

    [Fact]
    public void Mileage_line_amount_is_calculated_and_mixed_with_standard_lines()
    {
        var claim = TestData.Claim();

        claim.AddLine(TestData.Category(), TestData.Line(10m), TestData.Now);
        var mileage = claim.AddLine(TestData.MileageCategory(rate: 0.5m), TestData.Distance(30m), TestData.Now);

        Assert.Equal(15m, mileage.Amount);
        Assert.Equal(25m, claim.Total);
    }

    [Fact]
    public void Lines_cannot_be_added_once_submitted()
    {
        var claim = TestData.SubmittedClaim();

        var exception = Assert.Throws<BusinessRuleException>(() => claim.AddLine(TestData.Category(), TestData.Line(), Later));

        Assert.Equal("claim_not_editable", exception.Code);
    }

    [Fact]
    public void A_claim_has_a_maximum_number_of_lines()
    {
        var claim = TestData.Claim();
        var category = TestData.Category();
        for (var i = 0; i < ExpenseClaim.MaxLines; i++)
        {
            claim.AddLine(category, TestData.Line(1m), TestData.Now);
        }

        var exception = Assert.Throws<BusinessRuleException>(() => claim.AddLine(category, TestData.Line(1m), TestData.Now));

        Assert.Equal("too_many_lines", exception.Code);
        Assert.Equal(ExpenseClaim.MaxLines, claim.Lines.Count);
    }

    [Fact]
    public void Updating_a_line_changes_its_values_and_the_total()
    {
        var category = TestData.Category();
        var claim = TestData.ClaimWithLines(category, 10m, 20m);

        claim.UpdateLine(2, category, TestData.Line(35m, TestData.Today.AddDays(-1), receipt: false, description: "Taxi"), Later);

        var line = claim.Lines.Single(l => l.Id == 2);
        Assert.Equal(35m, line.Amount);
        Assert.Equal("Taxi", line.Description);
        Assert.False(line.HasReceipt);
        Assert.Equal(TestData.Today.AddDays(-1), line.ExpenseDate);
        Assert.Equal(45m, claim.Total);
        Assert.Equal(Later, claim.UpdatedAt);
    }

    [Fact]
    public void A_line_can_switch_from_standard_to_mileage()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m);
        var mileage = TestData.MileageCategory();

        claim.UpdateLine(1, mileage, TestData.Distance(100m), Later);

        var line = Assert.Single(claim.Lines);
        Assert.Equal(mileage.Id, line.CategoryId);
        Assert.Equal(100m, line.DistanceKm);
        Assert.Equal(45m, line.Amount);
    }

    [Fact]
    public void Updating_an_unknown_line_is_not_found()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m);

        var exception = Assert.Throws<NotFoundException>(() => claim.UpdateLine(99, TestData.Category(), TestData.Line(), Later));

        Assert.Equal(99, exception.Key);
    }

    [Fact]
    public void Removing_a_line_recalculates_the_total()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m, 20m, 30m);

        claim.RemoveLine(2, Later);

        Assert.Equal(2, claim.Lines.Count);
        Assert.Equal(40m, claim.Total);
        Assert.DoesNotContain(claim.Lines, l => l.Id == 2);
    }

    [Fact]
    public void Removing_an_unknown_line_is_not_found()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m);

        Assert.Throws<NotFoundException>(() => claim.RemoveLine(5, Later));
        Assert.Single(claim.Lines);
    }

    [Fact]
    public void Retitle_changes_the_title_of_a_draft()
    {
        var claim = TestData.Claim();

        claim.Retitle("Conference", Later);

        Assert.Equal("Conference", claim.Title);
        Assert.Equal(Later, claim.UpdatedAt);
    }

    [Fact]
    public void Retitle_is_not_allowed_after_submission()
    {
        var claim = TestData.SubmittedClaim();

        Assert.Throws<BusinessRuleException>(() => claim.Retitle("Conference", Later));
    }

    [Fact]
    public void Submit_without_violations_moves_to_submitted_and_raises_an_event()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m, 5.5m);

        claim.Submit(PolicyCheckResult.Passed, Later);

        Assert.Equal(ClaimStatus.Submitted, claim.Status);
        Assert.Equal(Later, claim.SubmittedAt);
        Assert.False(claim.IsEditable);
        var submitted = Assert.IsType<ClaimSubmitted>(Assert.Single(claim.DomainEvents));
        Assert.Equal(claim.Id, submitted.ClaimId);
        Assert.Equal(claim.EmployeeId, submitted.EmployeeId);
        Assert.Equal(15.5m, submitted.Total);
        Assert.Equal(Later, submitted.OccurredAt);
    }

    [Fact]
    public void Submit_with_violations_is_rejected_and_the_claim_stays_a_draft()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m);
        var violation = new PolicyViolation(ViolationCodes.ReceiptMissing, "Receipt missing.", [1]);

        var exception = Assert.Throws<PolicyViolationException>(() => claim.Submit(new PolicyCheckResult([violation]), Later));

        Assert.Equal(ClaimStatus.Draft, claim.Status);
        Assert.Null(claim.SubmittedAt);
        Assert.Empty(claim.DomainEvents);
        Assert.Equal(violation, Assert.Single(exception.Violations));
        Assert.Equal("policy_violation", exception.Code);
    }

    [Fact]
    public void Policy_violation_message_counts_the_violations()
    {
        var violations = new[]
        {
            new PolicyViolation(ViolationCodes.ReceiptMissing, "a", [1]),
            new PolicyViolation(ViolationCodes.FutureDate, "b", [1]),
        };

        Assert.Contains("2 violations", new PolicyViolationException(violations).Message, StringComparison.Ordinal);
        Assert.Contains("1 violation)", new PolicyViolationException([violations[0]]).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_submitted_claim_cannot_be_submitted_again()
    {
        var claim = TestData.SubmittedClaim();

        Assert.Throws<InvalidStatusTransitionException>(() => claim.Submit(PolicyCheckResult.Passed, Later));
    }

    [Fact]
    public void Approve_records_a_decision_and_raises_an_event()
    {
        var claim = TestData.SubmittedClaim();

        claim.Approve("approver1", " Looks fine ", Later);

        Assert.Equal(ClaimStatus.Approved, claim.Status);
        Assert.Equal(Later, claim.DecidedAt);
        var decision = Assert.Single(claim.Decisions);
        Assert.Equal(DecisionOutcome.Approved, decision.Outcome);
        Assert.Equal("approver1", decision.DecidedBy);
        Assert.Equal("Looks fine", decision.Comment);
        Assert.Equal(ExpenseClaim.ApprovalLevel, decision.Level);
        var approved = Assert.IsType<ClaimApproved>(Assert.Single(claim.DomainEvents));
        Assert.Equal("approver1", approved.ApprovedBy);
        Assert.Equal(claim.Total, approved.Total);
    }

    [Fact]
    public void Approve_without_a_comment_stores_no_comment()
    {
        var claim = TestData.SubmittedClaim();

        claim.Approve("approver1", "  ", Later);

        Assert.Null(Assert.Single(claim.Decisions).Comment);
    }

    [Fact]
    public void Approve_comment_has_a_maximum_length()
    {
        var claim = TestData.SubmittedClaim();

        Assert.Throws<BusinessRuleException>(() => claim.Approve("approver1", new string('x', ClaimDecision.CommentMaxLength + 1), Later));
        Assert.Equal(ClaimStatus.Submitted, claim.Status);
    }

    [Fact]
    public void A_draft_cannot_be_approved()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m);

        Assert.Throws<InvalidStatusTransitionException>(() => claim.Approve("approver1", null, Later));
        Assert.Empty(claim.Decisions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Reject_needs_a_reason(string reason)
    {
        var claim = TestData.SubmittedClaim();

        Assert.Throws<BusinessRuleException>(() => claim.Reject("approver1", reason, Later));
        Assert.Equal(ClaimStatus.Submitted, claim.Status);
        Assert.Empty(claim.Decisions);
    }

    [Fact]
    public void Reject_records_the_reason_and_raises_an_event()
    {
        var claim = TestData.SubmittedClaim();

        claim.Reject("approver2", " Duplicate of an earlier claim ", Later);

        Assert.Equal(ClaimStatus.Rejected, claim.Status);
        var decision = Assert.Single(claim.Decisions);
        Assert.Equal(DecisionOutcome.Rejected, decision.Outcome);
        Assert.Equal("Duplicate of an earlier claim", decision.Comment);
        var rejected = Assert.IsType<ClaimRejected>(Assert.Single(claim.DomainEvents));
        Assert.Equal("approver2", rejected.RejectedBy);
        Assert.Equal("Duplicate of an earlier claim", rejected.Reason);
    }

    [Fact]
    public void An_approved_claim_cannot_be_rejected()
    {
        var claim = TestData.ApprovedClaim();

        Assert.Throws<InvalidStatusTransitionException>(() => claim.Reject("approver1", "Changed my mind", Later));
    }

    [Fact]
    public void Mark_paid_stores_the_payment_reference_and_time()
    {
        var claim = TestData.ApprovedClaim();

        claim.MarkPaid(" PAY-0001 ", Later);

        Assert.Equal(ClaimStatus.Paid, claim.Status);
        Assert.Equal("PAY-0001", claim.PaymentReference);
        Assert.Equal(Later, claim.PaidAt);
        Assert.Empty(claim.DomainEvents);
    }

    [Fact]
    public void Mark_paid_without_a_reference_is_allowed()
    {
        var claim = TestData.ApprovedClaim();

        claim.MarkPaid(null, Later);

        Assert.Null(claim.PaymentReference);
    }

    [Fact]
    public void Payment_reference_has_a_maximum_length()
    {
        var claim = TestData.ApprovedClaim();

        Assert.Throws<BusinessRuleException>(() => claim.MarkPaid(new string('x', ExpenseClaim.PaymentReferenceMaxLength + 1), Later));
    }

    [Fact]
    public void A_submitted_claim_cannot_be_paid()
    {
        Assert.Throws<InvalidStatusTransitionException>(() => TestData.SubmittedClaim().MarkPaid(null, Later));
    }

    [Fact]
    public void A_rejected_claim_cannot_be_paid()
    {
        var claim = TestData.SubmittedClaim();
        claim.Reject("approver1", "Not allowed", Later);

        Assert.Throws<InvalidStatusTransitionException>(() => claim.MarkPaid(null, Later));
    }

    [Fact]
    public void A_paid_claim_cannot_be_paid_again()
    {
        var claim = TestData.ApprovedClaim();
        claim.MarkPaid(null, Later);

        Assert.Throws<InvalidStatusTransitionException>(() => claim.MarkPaid(null, Later));
    }

    [Fact]
    public void Only_drafts_can_be_deleted()
    {
        TestData.Claim().EnsureCanBeDeleted();

        var exception = Assert.Throws<BusinessRuleException>(TestData.SubmittedClaim().EnsureCanBeDeleted);

        Assert.Equal("claim_not_deletable", exception.Code);
    }

    [Fact]
    public void Clearing_domain_events_empties_the_list()
    {
        var claim = TestData.ClaimWithLines(TestData.Category(), 10m);
        claim.Submit(PolicyCheckResult.Passed, Later);

        claim.ClearDomainEvents();

        Assert.Empty(claim.DomainEvents);
    }
}
