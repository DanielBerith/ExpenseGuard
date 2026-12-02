using ExpenseGuard.Domain.Common;
using static System.FormattableString;

namespace ExpenseGuard.Domain.Policies;

/// <summary>Checks the lines of a claim against the policy of each line's category. Has no database access.</summary>
public sealed class ExpensePolicyEvaluator
{
    public PolicyCheckResult Evaluate(PolicyCheckInput input)
    {
        var violations = new List<PolicyViolation>();

        if (!input.EmployeeIsActive)
        {
            violations.Add(new PolicyViolation(ViolationCodes.EmployeeInactive, "The employee is inactive and cannot submit claims.", []));
        }

        if (input.Lines.Count == 0)
        {
            violations.Add(new PolicyViolation(ViolationCodes.EmptyClaim, "A claim needs at least one line before it can be submitted.", []));
            return new PolicyCheckResult(violations);
        }

        foreach (var line in input.Lines.OrderBy(l => l.ExpenseDate).ThenBy(l => l.LineId))
        {
            CheckLine(line, CategoryOf(line, input), input.Today, violations);
        }

        CheckDailyLimits(input, violations);
        return new PolicyCheckResult(violations);
    }

    private static PolicyCategory CategoryOf(PolicyLine line, PolicyCheckInput input) =>
        input.Categories.TryGetValue(line.CategoryId, out var category)
            ? category
            : throw new InvalidOperationException($"Category {line.CategoryId} was not supplied to the policy check.");

    private static void CheckLine(PolicyLine line, PolicyCategory category, DateOnly today, List<PolicyViolation> violations)
    {
        if (!category.IsActive)
        {
            violations.Add(new PolicyViolation(
                ViolationCodes.CategoryInactive,
                $"Line {line.LineId}: category {category.Name} is no longer active.",
                [line.LineId],
                category.Id,
                line.ExpenseDate));
        }

        if (line.ExpenseDate > today)
        {
            violations.Add(new PolicyViolation(
                ViolationCodes.FutureDate,
                Invariant($"Line {line.LineId}: the expense date {line.ExpenseDate:yyyy-MM-dd} is in the future."),
                [line.LineId],
                category.Id,
                line.ExpenseDate));
        }

        if (category.Policy.ExceedsMaxPerLine(line.Amount))
        {
            var max = category.Policy.MaxPerLine!.Value;
            violations.Add(new PolicyViolation(
                ViolationCodes.MaxPerLineExceeded,
                $"Line {line.LineId}: {Money.Format(line.Amount)} is more than the {category.Name} maximum of {Money.Format(max)} per line.",
                [line.LineId],
                category.Id,
                line.ExpenseDate,
                line.Amount,
                max));
        }

        if (category.Policy.IsReceiptRequired(line.Amount) && !line.HasReceipt)
        {
            var threshold = category.Policy.ReceiptRequiredAbove!.Value;
            violations.Add(new PolicyViolation(
                ViolationCodes.ReceiptMissing,
                $"Line {line.LineId}: a receipt is required for {category.Name} amounts above {Money.Format(threshold)}.",
                [line.LineId],
                category.Id,
                line.ExpenseDate,
                line.Amount,
                threshold));
        }
    }

    private static void CheckDailyLimits(PolicyCheckInput input, List<PolicyViolation> violations)
    {
        var days = input.Lines
            .GroupBy(l => (l.CategoryId, l.ExpenseDate))
            .OrderBy(g => g.Key.ExpenseDate)
            .ThenBy(g => g.Key.CategoryId);

        foreach (var day in days)
        {
            var category = input.Categories[day.Key.CategoryId];
            if (category.Policy.DailyLimit is not { } limit)
            {
                continue;
            }

            var claimed = day.Sum(l => l.Amount);
            var alreadyClaimed = input.PriorSpend
                .Where(p => p.CategoryId == day.Key.CategoryId && p.ExpenseDate == day.Key.ExpenseDate)
                .Sum(p => p.Amount);
            var total = claimed + alreadyClaimed;
            if (total <= limit)
            {
                continue;
            }

            var date = day.Key.ExpenseDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var message = alreadyClaimed > 0m
                ? $"{category.Name} on {date}: {Money.Format(total)} including {Money.Format(alreadyClaimed)} on other claims is more than the daily limit of {Money.Format(limit)}."
                : $"{category.Name} on {date}: {Money.Format(total)} is more than the daily limit of {Money.Format(limit)}.";

            violations.Add(new PolicyViolation(
                ViolationCodes.DailyLimitExceeded,
                message,
                day.Select(l => l.LineId).Order().ToList(),
                category.Id,
                day.Key.ExpenseDate,
                total,
                limit));
        }
    }
}
