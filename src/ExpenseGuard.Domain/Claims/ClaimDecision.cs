using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Claims;

public enum DecisionOutcome
{
    Approved,
    Rejected,
}

/// <summary>
/// An approval or rejection of a claim. Each decision carries an approval level so a chain of
/// approvers can be recorded later; today every claim has a single level.
/// </summary>
public sealed class ClaimDecision : Entity
{
    public const int DecidedByMaxLength = 100;
    public const int CommentMaxLength = 500;

    private ClaimDecision()
    {
    }

    internal ClaimDecision(int level, DecisionOutcome outcome, string decidedBy, string? comment, DateTimeOffset decidedAt)
    {
        Level = level;
        Outcome = outcome;
        DecidedBy = Guard.Text(decidedBy, "Decided by", DecidedByMaxLength);
        Comment = Guard.OptionalText(comment, "Comment", CommentMaxLength);
        DecidedAt = decidedAt;
    }

    public int ClaimId { get; private set; }

    public int Level { get; private set; }

    public DecisionOutcome Outcome { get; private set; }

    public string DecidedBy { get; private set; } = string.Empty;

    public string? Comment { get; private set; }

    public DateTimeOffset DecidedAt { get; private set; }
}
