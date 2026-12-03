using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Models;

namespace BoxerSemanticModel.Services;

public interface ICalendarTypesService
{
    Task<CacheAwareResult<CalendarTypesResponseDto>> GetCalendarTypesAsync(CancellationToken cancellationToken = default);
}

public sealed class CalendarTypesService(ICacheService cache) : ICalendarTypesService
{
    public static readonly IReadOnlyList<CalendarTypeItemDto> StandardCalendarTypes =
    [
        new CalendarTypeItemDto(1, "Boxer Fiscal"),
        new CalendarTypeItemDto(2, "Gregorian"),
        new CalendarTypeItemDto(3, "Standard Fiscal"),
        new CalendarTypeItemDto(4, "Retail Fiscal"),
        new CalendarTypeItemDto(5, "4-4-5 Fiscal"),

    ];

    public async Task<CacheAwareResult<CalendarTypesResponseDto>> GetCalendarTypesAsync(CancellationToken cancellationToken = default)
    {
        var key = CacheKeys.CalendarTypes();
        var cached = await cache.TryGetAsync<CalendarTypesResponseDto>(key, cancellationToken);
        if (cached is not null)
        {
            return new CacheAwareResult<CalendarTypesResponseDto>(cached, FromCache: true, key);
        }

        var response = new CalendarTypesResponseDto(StandardCalendarTypes, StandardCalendarTypes.Count);
        await cache.SetAsync(key, response, cancellationToken);
        return new CacheAwareResult<CalendarTypesResponseDto>(response, FromCache: false, key);
    }
}
