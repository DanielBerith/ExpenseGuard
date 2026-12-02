using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Common;
using ExpenseGuard.Domain.Employees;
using ExpenseGuard.Domain.Policies;

namespace ExpenseGuard.Domain.Claims;

public sealed class ExpenseClaim : AggregateRoot
{
    public const int TitleMaxLength = 150;
    public const int MaxLines = 200;
    public const int PaymentReferenceMaxLength = 50;
    public const int ApprovalLevel = 1;

    public static readonly StatusTransitions<ClaimStatus> Transitions = new StatusTransitions<ClaimStatus>("Expense claim")
        .Allow(ClaimStatus.Draft, ClaimStatus.Submitted)
        .Allow(ClaimStatus.Submitted, ClaimStatus.Approved, ClaimStatus.Rejected)
        .Allow(ClaimStatus.Approved, ClaimStatus.Paid);

    private readonly List<ExpenseLine> _lines = [];
    private readonly List<ClaimDecision> _decisions = [];

    private ExpenseClaim()
    {
    }

    public ExpenseClaim(Employee employee, string title, DateTimeOffset now)
    {
        if (!employee.IsActive)
        {
            throw new BusinessRuleException("employee_inactive", $"Employee {employee.EmployeeNumber} is inactive and cannot raise claims.");
        }

        EmployeeId = employee.Id;
        Title = Guard.Text(title, "Title", TitleMaxLength);
        Status = ClaimStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public int EmployeeId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public ClaimStatus Status { get; private set; }

    public decimal Total { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public string? PaymentReference { get; private set; }

    public IReadOnlyList<ExpenseLine> Lines => _lines;

    public IReadOnlyList<ClaimDecision> Decisions => _decisions;

    public bool IsEditable => Status == ClaimStatus.Draft;

    public void Retitle(string title, DateTimeOffset now)
    {
        EnsureEditable();
        Title = Guard.Text(title, "Title", TitleMaxLength);
        UpdatedAt = now;
    }

    public ExpenseLine AddLine(ExpenseCategory category, LineDetails details, DateTimeOffset now)
    {
        EnsureEditable();
        if (_lines.Count >= MaxLines)
        {
            throw new BusinessRuleException("too_many_lines", $"A claim can have at most {MaxLines} lines.");
        }

        var line = new ExpenseLine(category, details);
        _lines.Add(line);
        Recalculate(now);
        return line;
    }

    public void UpdateLine(int lineId, ExpenseCategory category, LineDetails details, DateTimeOffset now)
    {
        EnsureEditable();
        FindLine(lineId).Apply(category, details);
        Recalculate(now);
    }

    public void RemoveLine(int lineId, DateTimeOffset now)
    {
        EnsureEditable();
        _lines.Remove(FindLine(lineId));
        Recalculate(now);
    }

    public void EnsureCanBeDeleted()
    {
        if (!IsEditable)
        {
            throw new BusinessRuleException("claim_not_deletable", $"Claim {Id} is {Status}; only draft claims can be deleted.");
        }
    }

    /// <summary>Submits the claim. The policy check must have been run against the current lines.</summary>
    public void Submit(PolicyCheckResult policyCheck, DateTimeOffset now)
    {
        Transitions.EnsureCanTransition(Status, ClaimStatus.Submitted);
        if (policyCheck.HasViolations)
        {
            throw new PolicyViolationException(policyCheck.Violations);
        }

        Status = ClaimStatus.Submitted;
        SubmittedAt = now;
        UpdatedAt = now;
        Raise(new ClaimSubmitted(Id, EmployeeId, Total, now));
    }

    public void Approve(string approvedBy, string? comment, DateTimeOffset now)
    {
        Transitions.EnsureCanTransition(Status, ClaimStatus.Approved);
        var decision = RecordDecision(DecisionOutcome.Approved, approvedBy, comment, now);
        Status = ClaimStatus.Approved;
        Raise(new ClaimApproved(Id, EmployeeId, Total, decision.DecidedBy, now));
    }

    public void Reject(string rejectedBy, string reason, DateTimeOffset now)
    {
        Transitions.EnsureCanTransition(Status, ClaimStatus.Rejected);
        var trimmedReason = Guard.Text(reason, "Rejection reason", ClaimDecision.CommentMaxLength);
        var decision = RecordDecision(DecisionOutcome.Rejected, rejectedBy, trimmedReason, now);
        Status = ClaimStatus.Rejected;
        Raise(new ClaimRejected(Id, EmployeeId, decision.DecidedBy, trimmedReason, now));
    }

    public void MarkPaid(string? paymentReference, DateTimeOffset now)
    {
        Transitions.EnsureCanTransition(Status, ClaimStatus.Paid);
        PaymentReference = Guard.OptionalText(paymentReference, "Payment reference", PaymentReferenceMaxLength);
        Status = ClaimStatus.Paid;
        PaidAt = now;
        UpdatedAt = now;
    }

    private ClaimDecision RecordDecision(DecisionOutcome outcome, string decidedBy, string? comment, DateTimeOffset now)
    {
        var decision = new ClaimDecision(ApprovalLevel, outcome, decidedBy, comment, now);
        _decisions.Add(decision);
        DecidedAt = now;
        UpdatedAt = now;
        return decision;
    }

    private void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new BusinessRuleException("claim_not_editable", $"Claim {Id} is {Status} and can no longer be changed.");
        }
    }

    private ExpenseLine FindLine(int lineId) =>
        _lines.FirstOrDefault(l => l.Id == lineId) ?? throw new NotFoundException("Expense line", lineId);

    private void Recalculate(DateTimeOffset now)
    {
        Total = _lines.Sum(l => l.Amount);
        UpdatedAt = now;
    }
}
