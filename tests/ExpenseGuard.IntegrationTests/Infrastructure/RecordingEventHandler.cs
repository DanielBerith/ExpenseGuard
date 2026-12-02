using System.Collections.Concurrent;
using ExpenseGuard.Application.Abstractions;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.IntegrationTests.Infrastructure;

/// <summary>Stands in for the future event subscribers and remembers what was dispatched.</summary>
public sealed class RecordingEventHandler :
    IDomainEventHandler<ClaimSubmitted>,
    IDomainEventHandler<ClaimApproved>,
    IDomainEventHandler<ClaimRejected>
{
    private readonly ConcurrentQueue<IDomainEvent> _events = new();

    public IReadOnlyList<T> Received<T>()
        where T : IDomainEvent =>
        _events.OfType<T>().ToList();

    public Task HandleAsync(ClaimSubmitted domainEvent, CancellationToken cancellationToken) => Record(domainEvent);

    public Task HandleAsync(ClaimApproved domainEvent, CancellationToken cancellationToken) => Record(domainEvent);

    public Task HandleAsync(ClaimRejected domainEvent, CancellationToken cancellationToken) => Record(domainEvent);

    private Task Record(IDomainEvent domainEvent)
    {
        _events.Enqueue(domainEvent);
        return Task.CompletedTask;
    }
}
