using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;
internal static class LocalRegionValidation
{
    internal static async Task<bool> ValidAsync(AppDbContext db,Guid? district,Guid? subdivision,Guid? block,CancellationToken ct)
    {
        if(subdivision is null)return block is null;
        if(district is null || !await db.Subdivisions.AnyAsync(x=>x.Id==subdivision && x.DistrictId==district && x.IsActive,ct))return false;
        return block is null || await db.Blocks.AnyAsync(x=>x.Id==block && x.SubdivisionId==subdivision && x.IsActive,ct);
    }
}
