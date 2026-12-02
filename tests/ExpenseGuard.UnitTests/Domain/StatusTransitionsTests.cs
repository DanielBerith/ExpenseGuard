using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.UnitTests.Domain;

public class StatusTransitionsTests
{
    public static TheoryData<ClaimStatus, ClaimStatus, bool> ClaimTransitionMatrix()
    {
        var allowed = new HashSet<(ClaimStatus, ClaimStatus)>
        {
            (ClaimStatus.Draft, ClaimStatus.Submitted),
            (ClaimStatus.Submitted, ClaimStatus.Approved),
            (ClaimStatus.Submitted, ClaimStatus.Rejected),
            (ClaimStatus.Approved, ClaimStatus.Paid),
        };

        var data = new TheoryData<ClaimStatus, ClaimStatus, bool>();
        foreach (var from in Enum.GetValues<ClaimStatus>())
        {
            foreach (var to in Enum.GetValues<ClaimStatus>())
            {
                data.Add(from, to, allowed.Contains((from, to)));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ClaimTransitionMatrix))]
    public void Claim_transitions_follow_the_lifecycle(ClaimStatus from, ClaimStatus to, bool expected)
    {
        Assert.Equal(expected, ExpenseClaim.Transitions.CanTransition(from, to));
    }

    [Theory]
    [InlineData(ClaimStatus.Rejected)]
    [InlineData(ClaimStatus.Paid)]
    public void Rejected_and_paid_are_final(ClaimStatus status)
    {
        Assert.True(ExpenseClaim.Transitions.IsFinal(status));
        Assert.Empty(ExpenseClaim.Transitions.AllowedFrom(status));
    }

    [Fact]
    public void Allowed_targets_are_listed_in_enum_order()
    {
        Assert.Equal([ClaimStatus.Approved, ClaimStatus.Rejected], ExpenseClaim.Transitions.AllowedFrom(ClaimStatus.Submitted));
    }

    [Fact]
    public void Ensure_can_transition_throws_with_both_statuses_in_the_message()
    {
        var exception = Assert.Throws<InvalidStatusTransitionException>(
            () => ExpenseClaim.Transitions.EnsureCanTransition(ClaimStatus.Draft, ClaimStatus.Paid));

        Assert.Equal("Expense claim", exception.EntityName);
        Assert.Equal("Draft", exception.From);
        Assert.Equal("Paid", exception.To);
        Assert.Equal("invalid_status_transition", exception.Code);
        Assert.Contains("Draft", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Paid", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Allowing_the_same_source_twice_merges_the_targets()
    {
        var transitions = new StatusTransitions<ClaimStatus>("Test")
            .Allow(ClaimStatus.Draft, ClaimStatus.Submitted)
            .Allow(ClaimStatus.Draft, ClaimStatus.Rejected);

        Assert.True(transitions.CanTransition(ClaimStatus.Draft, ClaimStatus.Submitted));
        Assert.True(transitions.CanTransition(ClaimStatus.Draft, ClaimStatus.Rejected));
        Assert.Equal(2, transitions.AllowedFrom(ClaimStatus.Draft).Count);
    }

    [Fact]
    public void A_status_without_rules_allows_nothing()
    {
        var transitions = new StatusTransitions<ClaimStatus>("Test");

        Assert.False(transitions.CanTransition(ClaimStatus.Draft, ClaimStatus.Submitted));
        Assert.True(transitions.IsFinal(ClaimStatus.Draft));
    }
}
