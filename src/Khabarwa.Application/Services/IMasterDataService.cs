using Khabarwa.Application.Contracts.Masters;

namespace Khabarwa.Application.Services;

public interface IMasterDataService
{
    Task<IReadOnlyList<RegionItem>> RegionsAsync(RegionLevel level, Guid? parentId, bool includeInactive, CancellationToken ct);
    Task<IReadOnlyList<CategoryItem>> CategoriesAsync(bool includeInactive, CancellationToken ct);
    Task<(MasterResult Result, CategoryItem? Item)> SaveCategoryAsync(Guid? id, CategoryRequest request, CancellationToken ct);
    Task<(MasterResult Result, RegionItem? Item)> SaveRegionAsync(RegionLevel level, Guid? id, RegionRequest request, CancellationToken ct);
}
