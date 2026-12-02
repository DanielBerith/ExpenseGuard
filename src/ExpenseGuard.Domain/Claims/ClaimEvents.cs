using ExpenseGuard.Domain.Common;

namespace ExpenseGuard.Domain.Claims;

public sealed record ClaimSubmitted(int ClaimId, int EmployeeId, decimal Total, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ClaimApproved(int ClaimId, int EmployeeId, decimal Total, string ApprovedBy, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ClaimRejected(int ClaimId, int EmployeeId, string RejectedBy, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;
