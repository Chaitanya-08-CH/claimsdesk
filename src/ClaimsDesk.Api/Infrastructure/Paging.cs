using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Api.Infrastructure;

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public sealed record PageRequest(int Page, int PageSize)
{
    public const int DefaultSize = 25;
    public const int MaxSize = 100;

    public static PageRequest Read(Validator validator, int? page, int? pageSize)
    {
        if (page is < 1 or > 1_000_000)
        {
            validator.Add("page", "Use a page number from 1.");
        }

        if (pageSize is < 1 or > MaxSize)
        {
            validator.Add("pageSize", $"Use a page size from 1 to {MaxSize}.");
        }

        return new PageRequest(page ?? 1, pageSize ?? DefaultSize);
    }

    public async Task<PagedResponse<T>> ToPageAsync<T>(IQueryable<T> ordered, CancellationToken cancellationToken)
    {
        var total = await ordered.CountAsync(cancellationToken);
        var items = await ordered.Skip((Page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
        return new PagedResponse<T>(items, Page, PageSize, total);
    }
}
