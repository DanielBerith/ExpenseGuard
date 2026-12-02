namespace ExpenseGuard.Domain.Common;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
