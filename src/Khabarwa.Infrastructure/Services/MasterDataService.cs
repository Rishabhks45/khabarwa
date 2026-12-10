using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;

public sealed class MasterDataService(AppDbContext db) : IMasterDataService
{
    public async Task<IReadOnlyList<RegionItem>> RegionsAsync(RegionLevel level, Guid? parentId, bool includeInactive, CancellationToken ct)
    {
        IQueryable<Guid> activeParents = level switch
        {
            RegionLevel.Division => ActiveStateIds(),
            RegionLevel.District => ActiveDivisionIds(),
            RegionLevel.Subdivision => ActiveDistrictIds(),
            RegionLevel.Block => ActiveSubdivisionIds(),
            RegionLevel.Locality => ActiveBlockIds(),
            _ => ActiveStateIds()
        };
        return level switch
        {
            RegionLevel.State => await db.States.AsNoTracking()
                .Where(x => (includeInactive || x.IsActive))
                .OrderBy(x => x.Name).Select(x => new RegionItem(x.Id, null, x.Name, x.NameHindi, x.Slug, x.IsActive)).ToListAsync(ct),
            RegionLevel.Division => await db.Divisions.AsNoTracking()
                .Where(x => (!parentId.HasValue || x.StateId == parentId.Value) && (includeInactive || x.IsActive && activeParents.Contains(x.StateId)))
                .OrderBy(x => x.Name).Select(x => new RegionItem(x.Id, x.StateId, x.Name, x.NameHindi, x.Slug, x.IsActive)).ToListAsync(ct),
            RegionLevel.District => await db.Districts.AsNoTracking()
                .Where(x => (!parentId.HasValue || x.DivisionId == parentId.Value) && (includeInactive || x.IsActive && activeParents.Contains(x.DivisionId)))
                .OrderBy(x => x.Name).Select(x => new RegionItem(x.Id, x.DivisionId, x.Name, x.NameHindi, x.Slug, x.IsActive)).ToListAsync(ct),
            RegionLevel.Subdivision => await db.Subdivisions.AsNoTracking()
                .Where(x => (!parentId.HasValue || x.DistrictId == parentId.Value) && (includeInactive || x.IsActive && activeParents.Contains(x.DistrictId)))
                .OrderBy(x => x.Name).Select(x => new RegionItem(x.Id, x.DistrictId, x.Name, x.NameHindi, x.Slug, x.IsActive)).ToListAsync(ct),
            RegionLevel.Block => await db.Blocks.AsNoTracking()
                .Where(x => (!parentId.HasValue || x.SubdivisionId == parentId.Value) && (includeInactive || x.IsActive && activeParents.Contains(x.SubdivisionId)))
                .OrderBy(x => x.Name).Select(x => new RegionItem(x.Id, x.SubdivisionId, x.Name, x.NameHindi, x.Slug, x.IsActive)).ToListAsync(ct),
            RegionLevel.Locality => await db.Localities.AsNoTracking()
                .Where(x => (!parentId.HasValue || x.BlockId == parentId.Value) && (includeInactive || x.IsActive && activeParents.Contains(x.BlockId)))
                .OrderBy(x => x.Name).Select(x => new RegionItem(x.Id, x.BlockId, x.Name, x.NameHindi, x.Slug, x.IsActive)).ToListAsync(ct),
            _ => []
        };
    }

    private IQueryable<Guid> ActiveStateIds() => db.States.Where(x => x.IsActive).Select(x => x.Id);
    private IQueryable<Guid> ActiveDivisionIds()
    {
        var parents = ActiveStateIds();
        return db.Divisions.Where(x => x.IsActive && parents.Contains(x.StateId)).Select(x => x.Id);
    }
    private IQueryable<Guid> ActiveDistrictIds()
    {
        var parents = ActiveDivisionIds();
        return db.Districts.Where(x => x.IsActive && parents.Contains(x.DivisionId)).Select(x => x.Id);
    }
    private IQueryable<Guid> ActiveSubdivisionIds()
    {
        var parents = ActiveDistrictIds();
        return db.Subdivisions.Where(x => x.IsActive && parents.Contains(x.DistrictId)).Select(x => x.Id);
    }
    private IQueryable<Guid> ActiveBlockIds()
    {
        var parents = ActiveSubdivisionIds();
        return db.Blocks.Where(x => x.IsActive && parents.Contains(x.SubdivisionId)).Select(x => x.Id);
    }

    public async Task<IReadOnlyList<CategoryItem>> CategoriesAsync(bool includeInactive, CancellationToken ct) =>
        await db.NewsCategories.AsNoTracking().Where(x => includeInactive || x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new CategoryItem(x.Id, x.Name, x.NameHindi, x.Slug, x.IsActive, x.SortOrder)).ToListAsync(ct);

    public async Task<(MasterResult Result, CategoryItem? Item)> SaveCategoryAsync(Guid? id, CategoryRequest request, CancellationToken ct)
    {
        var entity = id.HasValue ? await db.NewsCategories.SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new NewsCategory();
        if (entity is null) return (MasterResult.NotFound, null);
        entity.Name = request.Name.Trim();
        entity.NameHindi = request.NameHindi.Trim();
        entity.Slug = request.Slug;
        entity.IsActive = request.IsActive;
        entity.SortOrder = request.SortOrder;
        if (!id.HasValue) db.NewsCategories.Add(entity);
        if (!await SaveAsync(ct)) return (MasterResult.Conflict, null);
        return (MasterResult.Success, new CategoryItem(entity.Id, entity.Name, entity.NameHindi, entity.Slug, entity.IsActive, entity.SortOrder));
    }

    public Task<(MasterResult Result, RegionItem? Item)> SaveRegionAsync(RegionLevel level, Guid? id, RegionRequest request, CancellationToken ct) =>
        level switch
        {
            RegionLevel.State => SaveStateAsync(id, request, ct),
            RegionLevel.Division => SaveDivisionAsync(id, request, ct),
            RegionLevel.District => SaveDistrictAsync(id, request, ct),
            RegionLevel.Subdivision => SaveSubdivisionAsync(id, request, ct),
            RegionLevel.Block => SaveBlockAsync(id, request, ct),
            RegionLevel.Locality => SaveLocalityAsync(id, request, ct),
            _ => Task.FromResult<(MasterResult, RegionItem?)>((MasterResult.InvalidParent, null))
        };

    private async Task<(MasterResult, RegionItem?)> SaveStateAsync(Guid? id, RegionRequest request, CancellationToken ct)
    {
        if (request.ParentId is not null) return (MasterResult.InvalidParent, null);
        var entity = id.HasValue ? await db.States.SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new State();
        if (entity is null) return (MasterResult.NotFound, null);
        entity.Name = request.Name.Trim();
        entity.NameHindi = request.NameHindi.Trim();
        entity.Slug = request.Slug;
        entity.IsActive = request.IsActive;
        if (!id.HasValue) db.States.Add(entity);
        if (!await SaveAsync(ct)) return (MasterResult.Conflict, null);
        return (MasterResult.Success, new RegionItem(entity.Id, null, entity.Name, entity.NameHindi, entity.Slug, entity.IsActive));
    }

    private async Task<(MasterResult, RegionItem?)> SaveDivisionAsync(Guid? id, RegionRequest request, CancellationToken ct)
    {
        if (request.ParentId is not Guid parent || !await db.States.AnyAsync(x => x.Id == parent, ct)) return (MasterResult.InvalidParent, null);
        var entity = id.HasValue ? await db.Divisions.SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new Division();
        if (entity is null) return (MasterResult.NotFound, null);
        // Existing region identity cannot silently move to a different parent.
        if (id.HasValue && entity.StateId != parent) return (MasterResult.InvalidParent, null);
        entity.StateId = parent;
        entity.Name = request.Name.Trim();
        entity.NameHindi = request.NameHindi.Trim();
        entity.Slug = request.Slug;
        entity.IsActive = request.IsActive;
        if (!id.HasValue) db.Divisions.Add(entity);
        if (!await SaveAsync(ct)) return (MasterResult.Conflict, null);
        return (MasterResult.Success, new RegionItem(entity.Id, entity.StateId, entity.Name, entity.NameHindi, entity.Slug, entity.IsActive));
    }

    private async Task<(MasterResult, RegionItem?)> SaveDistrictAsync(Guid? id, RegionRequest request, CancellationToken ct)
    {
        if (request.ParentId is not Guid parent || !await db.Divisions.AnyAsync(x => x.Id == parent, ct)) return (MasterResult.InvalidParent, null);
        var entity = id.HasValue ? await db.Districts.SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new District();
        if (entity is null) return (MasterResult.NotFound, null);
        // Existing region identity cannot silently move to a different parent.
        if (id.HasValue && entity.DivisionId != parent) return (MasterResult.InvalidParent, null);
        entity.DivisionId = parent;
        entity.Name = request.Name.Trim();
        entity.NameHindi = request.NameHindi.Trim();
        entity.Slug = request.Slug;
        entity.IsActive = request.IsActive;
        if (!id.HasValue) db.Districts.Add(entity);
        if (!await SaveAsync(ct)) return (MasterResult.Conflict, null);
        return (MasterResult.Success, new RegionItem(entity.Id, entity.DivisionId, entity.Name, entity.NameHindi, entity.Slug, entity.IsActive));
    }

    private async Task<(MasterResult, RegionItem?)> SaveSubdivisionAsync(Guid? id, RegionRequest request, CancellationToken ct)
    {
        if (request.ParentId is not Guid parent || !await db.Districts.AnyAsync(x => x.Id == parent, ct)) return (MasterResult.InvalidParent, null);
        var entity = id.HasValue ? await db.Subdivisions.SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new Subdivision();
        if (entity is null) return (MasterResult.NotFound, null);
        // Existing region identity cannot silently move to a different parent.
        if (id.HasValue && entity.DistrictId != parent) return (MasterResult.InvalidParent, null);
        entity.DistrictId = parent;
        entity.Name = request.Name.Trim();
        entity.NameHindi = request.NameHindi.Trim();
        entity.Slug = request.Slug;
        entity.IsActive = request.IsActive;
        if (!id.HasValue) db.Subdivisions.Add(entity);
        if (!await SaveAsync(ct)) return (MasterResult.Conflict, null);
        return (MasterResult.Success, new RegionItem(entity.Id, entity.DistrictId, entity.Name, entity.NameHindi, entity.Slug, entity.IsActive));
    }

    private async Task<(MasterResult, RegionItem?)> SaveBlockAsync(Guid? id, RegionRequest request, CancellationToken ct)
    {
        if (request.ParentId is not Guid parent || !await db.Subdivisions.AnyAsync(x => x.Id == parent, ct)) return (MasterResult.InvalidParent, null);
        var entity = id.HasValue ? await db.Blocks.SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new Block();
        if (entity is null) return (MasterResult.NotFound, null);
        // Existing region identity cannot silently move to a different parent.
        if (id.HasValue && entity.SubdivisionId != parent) return (MasterResult.InvalidParent, null);
        entity.SubdivisionId = parent;
        entity.Name = request.Name.Trim();
        entity.NameHindi = request.NameHindi.Trim();
        entity.Slug = request.Slug;
        entity.IsActive = request.IsActive;
        if (!id.HasValue) db.Blocks.Add(entity);
        if (!await SaveAsync(ct)) return (MasterResult.Conflict, null);
        return (MasterResult.Success, new RegionItem(entity.Id, entity.SubdivisionId, entity.Name, entity.NameHindi, entity.Slug, entity.IsActive));
    }

    private async Task<(MasterResult, RegionItem?)> SaveLocalityAsync(Guid? id, RegionRequest request, CancellationToken ct)
    {
        if (request.ParentId is not Guid parent || !await db.Blocks.AnyAsync(x => x.Id == parent, ct)) return (MasterResult.InvalidParent, null);
        var entity = id.HasValue ? await db.Localities.SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new Locality();
        if (entity is null) return (MasterResult.NotFound, null);
        // Existing region identity cannot silently move to a different parent.
        if (id.HasValue && entity.BlockId != parent) return (MasterResult.InvalidParent, null);
        entity.BlockId = parent;
        entity.Name = request.Name.Trim();
        entity.NameHindi = request.NameHindi.Trim();
        entity.Slug = request.Slug;
        entity.IsActive = request.IsActive;
        if (!id.HasValue) db.Localities.Add(entity);
        if (!await SaveAsync(ct)) return (MasterResult.Conflict, null);
        return (MasterResult.Success, new RegionItem(entity.Id, entity.BlockId, entity.Name, entity.NameHindi, entity.Slug, entity.IsActive));
    }

    private async Task<bool> SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
