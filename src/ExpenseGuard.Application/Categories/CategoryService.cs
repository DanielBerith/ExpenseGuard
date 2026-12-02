using ExpenseGuard.Application.Abstractions;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace ExpenseGuard.Application.Categories;

public sealed class CategoryService(IAppDbContext db)
{
    private const string EntityName = "Category";

    public async Task<PagedResult<CategoryDto>> ListAsync(CategoryQuery query, CancellationToken cancellationToken)
    {
        CategoryValidator.Validate(query).ThrowIfInvalid();

        var categories = db.Categories.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = SearchPattern.Contains(query.Search);
            categories = categories.Where(c =>
                EF.Functions.Like(c.Name, pattern, SearchPattern.EscapeCharacter)
                || EF.Functions.Like(c.Code, pattern, SearchPattern.EscapeCharacter));
        }

        if (query.Kind is { } kind)
        {
            categories = categories.Where(c => c.Kind == kind);
        }

        if (query.IsActive is { } isActive)
        {
            categories = categories.Where(c => c.IsActive == isActive);
        }

        return await categories
            .OrderBy(c => c.Code)
            .ToPagedResultAsync(query, CategoryDto.From, cancellationToken);
    }

    public async Task<CategoryDto> GetAsync(int id, CancellationToken cancellationToken) =>
        CategoryDto.From(await db.Categories.AsNoTracking().FindRequiredAsync(id, EntityName, cancellationToken));

    public async Task<CategoryDto> CreateAsync(CreateCategoryRequest request, CancellationToken cancellationToken)
    {
        CategoryValidator.Validate(request).ThrowIfInvalid();

        var category = new ExpenseCategory(request.Code!, request.Name!, request.Kind!.Value, request.ToPolicy());
        if (await db.Categories.AnyAsync(c => c.Code == category.Code, cancellationToken))
        {
            throw new ConflictException($"Category code {category.Code} is already in use.");
        }

        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        return CategoryDto.From(category);
    }

    public async Task<CategoryDto> UpdateAsync(int id, UpdateCategoryRequest request, CancellationToken cancellationToken)
    {
        CategoryValidator.Validate(request).ThrowIfInvalid();

        var category = await db.Categories.FindRequiredAsync(id, EntityName, cancellationToken);
        category.Rename(request.Name!);
        category.ChangePolicy(request.ToPolicy());
        await db.SaveChangesAsync(cancellationToken);
        return CategoryDto.From(category);
    }

    public async Task<CategoryDto> DeactivateAsync(int id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FindRequiredAsync(id, EntityName, cancellationToken);
        category.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return CategoryDto.From(category);
    }

    public async Task<CategoryDto> ActivateAsync(int id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FindRequiredAsync(id, EntityName, cancellationToken);
        category.Activate();
        await db.SaveChangesAsync(cancellationToken);
        return CategoryDto.From(category);
    }
}
