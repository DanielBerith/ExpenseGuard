using ExpenseGuard.Application.Audit;
using ExpenseGuard.Application.Categories;
using ExpenseGuard.Application.Claims;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Application.Employees;
using ExpenseGuard.Application.Reports;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Claims;

namespace ExpenseGuard.UnitTests.Application;

public class EmployeeValidatorTests
{
    private static readonly CreateEmployeeRequest Valid = new("E-001", "Employee 001", "user1@example.com", "Department A");

    [Fact]
    public void Valid_request_passes()
    {
        Assert.True(EmployeeValidator.Validate(Valid).IsValid);
    }

    [Fact]
    public void Every_field_is_required()
    {
        var result = EmployeeValidator.Validate(new CreateEmployeeRequest(null, null, null, null));

        Assert.Equal(["department", "displayName", "email", "employeeNumber"], result.Errors.Keys.Order());
    }

    [Theory]
    [InlineData("E 001")]
    [InlineData("E/001")]
    [InlineData("E_001")]
    public void Employee_number_allows_letters_digits_and_dashes_only(string number)
    {
        Assert.Contains("employeeNumber", EmployeeValidator.Validate(Valid with { EmployeeNumber = number }).Errors.Keys);
    }

    [Fact]
    public void Email_must_be_valid()
    {
        Assert.Contains("email", EmployeeValidator.Validate(Valid with { Email = "user1.example.com" }).Errors.Keys);
    }

    [Fact]
    public void Update_checks_name_email_and_department()
    {
        var result = EmployeeValidator.Validate(new UpdateEmployeeRequest("", "bad", new string('x', 101)));

        Assert.Equal(["department", "displayName", "email"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Query_limits_search_length_and_paging()
    {
        var result = EmployeeValidator.Validate(new EmployeeQuery(Search: new string('x', 101), Page: 0));

        Assert.Equal(["page", "search"], result.Errors.Keys.Order());
    }
}

public class CategoryValidatorTests
{
    private static readonly CreateCategoryRequest Valid = new("MEALS", "Meals", CategoryKind.Standard, 60m, 100m, 25m, null);

    [Fact]
    public void Valid_request_passes()
    {
        Assert.True(CategoryValidator.Validate(Valid).IsValid);
    }

    [Fact]
    public void Code_name_and_kind_are_required()
    {
        var result = CategoryValidator.Validate(new CreateCategoryRequest(null, null, null, null, null, null, null));

        Assert.Equal(["code", "kind", "name"], result.Errors.Keys.Order());
    }

    [Theory]
    [InlineData("M")]
    [InlineData("MEALS AND DRINKS")]
    [InlineData("MEALS!")]
    public void Code_must_be_two_or_more_safe_characters(string code)
    {
        Assert.Contains("code", CategoryValidator.Validate(Valid with { Code = code }).Errors.Keys);
    }

    [Fact]
    public void Unknown_kind_is_rejected()
    {
        Assert.Contains("kind", CategoryValidator.Validate(Valid with { Kind = (CategoryKind)7 }).Errors.Keys);
    }

    [Fact]
    public void Limits_must_be_positive_money_values()
    {
        var result = CategoryValidator.Validate(Valid with { MaxPerLine = 0m, DailyLimit = 10.555m, ReceiptRequiredAbove = -1m });

        Assert.Equal(["dailyLimit", "maxPerLine", "receiptRequiredAbove"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Receipt_threshold_may_be_zero()
    {
        Assert.True(CategoryValidator.Validate(Valid with { ReceiptRequiredAbove = 0m }).IsValid);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0.4512, true)]
    [InlineData(0.45123, false)]
    [InlineData(100.01, false)]
    public void Mileage_rate_is_positive_with_up_to_four_decimals(double rate, bool valid)
    {
        var request = Valid with { Kind = CategoryKind.Mileage, MileageRatePerKm = (decimal)rate };

        Assert.Equal(valid, CategoryValidator.Validate(request).IsValid);
    }

    [Fact]
    public void Kind_and_rate_mismatch_is_left_to_the_domain()
    {
        Assert.True(CategoryValidator.Validate(Valid with { MileageRatePerKm = 0.45m }).IsValid);
    }

    [Fact]
    public void Update_requires_a_name_and_checks_limits()
    {
        var result = CategoryValidator.Validate(new UpdateCategoryRequest(" ", -5m, null, null, null));

        Assert.Equal(["maxPerLine", "name"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Query_rejects_an_unknown_kind()
    {
        Assert.Contains("kind", CategoryValidator.Validate(new CategoryQuery(Kind: (CategoryKind)9)).Errors.Keys);
    }
}

public class ClaimValidatorTests
{
    private static readonly LineRequest ValidLine = new(1, new DateOnly(2026, 3, 1), "Lunch", 12.5m, null, true);

    [Fact]
    public void Create_needs_an_employee_and_a_title()
    {
        var result = ClaimValidator.Validate(new CreateClaimRequest(null, " "));

        Assert.Equal(["employeeId", "title"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Create_title_has_a_maximum_length()
    {
        var result = ClaimValidator.Validate(new CreateClaimRequest(1, new string('x', ExpenseClaim.TitleMaxLength + 1)));

        Assert.Equal(["title"], result.Errors.Keys);
    }

    [Fact]
    public void Update_needs_a_title()
    {
        Assert.False(ClaimValidator.Validate(new UpdateClaimRequest(null)).IsValid);
    }

    [Fact]
    public void Valid_line_passes()
    {
        Assert.True(ClaimValidator.Validate(ValidLine).IsValid);
    }

    [Fact]
    public void Line_needs_category_date_and_description()
    {
        var result = ClaimValidator.Validate(ValidLine with { CategoryId = null, ExpenseDate = null, Description = null });

        Assert.Equal(["categoryId", "description", "expenseDate"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Line_date_before_2000_is_rejected()
    {
        Assert.Contains("expenseDate", ClaimValidator.Validate(ValidLine with { ExpenseDate = new DateOnly(1999, 12, 31) }).Errors.Keys);
    }

    [Fact]
    public void Line_needs_an_amount_or_a_distance()
    {
        var errors = ClaimValidator.Validate(ValidLine with { Amount = null }).Errors;

        Assert.Equal(["Give an amount, or a distance for mileage."], errors["amount"]);
    }

    [Fact]
    public void Line_cannot_have_both_amount_and_distance()
    {
        var errors = ClaimValidator.Validate(ValidLine with { DistanceKm = 12m }).Errors;

        Assert.Equal(["Give either an amount or a distance, not both."], errors["amount"]);
    }

    [Fact]
    public void Line_with_only_a_distance_passes()
    {
        Assert.True(ClaimValidator.Validate(ValidLine with { Amount = null, DistanceKm = 12.5m }).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1_000_000.01)]
    [InlineData(10.001)]
    public void Line_amount_must_be_a_sensible_money_value(double amount)
    {
        Assert.Contains("amount", ClaimValidator.Validate(ValidLine with { Amount = (decimal)amount }).Errors.Keys);
    }

    [Fact]
    public void Line_distance_cannot_exceed_the_maximum()
    {
        var request = ValidLine with { Amount = null, DistanceKm = ExpenseLine.MaxDistanceKm + 1 };

        Assert.Contains("distanceKm", ClaimValidator.Validate(request).Errors.Keys);
    }

    [Fact]
    public void Missing_receipt_flag_means_no_receipt()
    {
        Assert.False((ValidLine with { HasReceipt = null }).ToDetails().HasReceipt);
    }

    [Fact]
    public void Reject_needs_a_reason()
    {
        Assert.Contains("reason", ClaimValidator.Validate(new RejectClaimRequest("  ")).Errors.Keys);
        Assert.True(ClaimValidator.Validate(new RejectClaimRequest("Duplicate")).IsValid);
    }

    [Fact]
    public void Approve_comment_and_payment_reference_have_maximum_lengths()
    {
        Assert.False(ClaimValidator.Validate(new ApproveClaimRequest(new string('x', 501))).IsValid);
        Assert.False(ClaimValidator.Validate(new PayClaimRequest(new string('x', 51))).IsValid);
        Assert.True(ClaimValidator.Validate(new ApproveClaimRequest(null)).IsValid);
        Assert.True(ClaimValidator.Validate(new PayClaimRequest(null)).IsValid);
    }

    [Fact]
    public void Query_checks_dates_totals_and_status()
    {
        var query = new ClaimQuery(
            EmployeeId: 0,
            Status: (ClaimStatus)42,
            SubmittedFrom: new DateOnly(2026, 3, 10),
            SubmittedTo: new DateOnly(2026, 3, 1),
            MinTotal: 50m,
            MaxTotal: 10m);

        var result = ClaimValidator.Validate(query);

        Assert.Equal(["employeeId", "maxTotal", "status", "submittedTo"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Query_totals_cannot_be_negative()
    {
        Assert.Contains("minTotal", ClaimValidator.Validate(new ClaimQuery(MinTotal: -1m)).Errors.Keys);
    }
}

public class ReportAndAuditQueryTests
{
    [Fact]
    public void Monthly_totals_query_without_values_is_valid()
    {
        Assert.True(ReportService.Validate(new MonthlyTotalsQuery()).IsValid);
    }

    [Fact]
    public void Month_without_year_is_rejected()
    {
        Assert.Equal(["year"], ReportService.Validate(new MonthlyTotalsQuery(Month: 3)).Errors.Keys);
    }

    [Theory]
    [InlineData(1999, 1, "year")]
    [InlineData(2026, 13, "month")]
    [InlineData(2026, 0, "month")]
    public void Year_and_month_must_be_in_range(int year, int month, string field)
    {
        Assert.Contains(field, ReportService.Validate(new MonthlyTotalsQuery(year, month)).Errors.Keys);
    }

    [Fact]
    public void Report_filters_must_be_positive_ids()
    {
        var result = ReportService.Validate(new MonthlyTotalsQuery(2026, 3, EmployeeId: 0, CategoryId: -1));

        Assert.Equal(["categoryId", "employeeId"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Audit_query_checks_its_date_range_and_paging()
    {
        var result = AuditService.Validate(new AuditQuery(From: new DateOnly(2026, 3, 2), To: new DateOnly(2026, 3, 1), PageSize: 500));

        Assert.Equal(["pageSize", "to"], result.Errors.Keys.Order());
    }

    [Fact]
    public void Audit_query_rejects_an_unknown_action()
    {
        Assert.Contains("action", AuditService.Validate(new AuditQuery(Action: (ExpenseGuard.Domain.Auditing.AuditAction)8)).Errors.Keys);
    }
}

public class PagingAndSearchTests
{
    private sealed record Query(int? Page, int? PageSize) : IPagedQuery;

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(1, 10, 1)]
    [InlineData(10, 10, 1)]
    [InlineData(11, 10, 2)]
    [InlineData(100, 20, 5)]
    public void Total_pages_rounds_up(int total, int pageSize, int expected)
    {
        Assert.Equal(expected, new PagedResult<int>([], 1, pageSize, total).TotalPages);
    }

    [Fact]
    public void Next_and_previous_flags_follow_the_page()
    {
        var first = new PagedResult<int>([], 1, 10, 25);
        var last = new PagedResult<int>([], 3, 10, 25);

        Assert.False(first.HasPreviousPage);
        Assert.True(first.HasNextPage);
        Assert.True(last.HasPreviousPage);
        Assert.False(last.HasNextPage);
    }

    [Fact]
    public void In_memory_paging_uses_defaults()
    {
        var items = Enumerable.Range(1, 45).ToList();

        var page = items.ToPagedResult(new Query(null, null));

        Assert.Equal(1, page.Page);
        Assert.Equal(Paged.DefaultPageSize, page.PageSize);
        Assert.Equal(Enumerable.Range(1, 20), page.Items);
        Assert.Equal(45, page.TotalCount);
    }

    [Fact]
    public void In_memory_paging_returns_the_requested_slice()
    {
        var page = Enumerable.Range(1, 45).ToList().ToPagedResult(new Query(3, 20));

        Assert.Equal(Enumerable.Range(41, 5), page.Items);
    }

    [Fact]
    public void Page_after_the_end_is_empty_but_keeps_the_total()
    {
        var page = Enumerable.Range(1, 5).ToList().ToPagedResult(new Query(4, 2));

        Assert.Empty(page.Items);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
    }

    [Fact]
    public void Search_pattern_escapes_like_wildcards()
    {
        Assert.Equal("100\\%", SearchPattern.Escape("100%"));
        Assert.Equal("a\\_b", SearchPattern.Escape("a_b"));
        Assert.Equal("c\\\\d", SearchPattern.Escape("c\\d"));
    }

    [Fact]
    public void Contains_pattern_trims_and_wraps_in_wildcards()
    {
        Assert.Equal("%lunch%", SearchPattern.Contains("  lunch "));
        Assert.Equal("%50\\%%", SearchPattern.Contains("50%"));
    }

    [Fact]
    public void Exact_pattern_has_no_wildcards()
    {
        Assert.Equal("Department A", SearchPattern.Exact(" Department A "));
    }
}
