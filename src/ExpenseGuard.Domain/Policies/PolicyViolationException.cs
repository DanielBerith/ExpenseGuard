using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Policies;

public sealed class PolicyViolationException(IReadOnlyList<PolicyViolation> violations)
    : DomainException("policy_violation", $"The claim breaks expense policy ({violations.Count} violation{(violations.Count == 1 ? string.Empty : "s")}).")
{
    public IReadOnlyList<PolicyViolation> Violations { get; } = violations;
}
