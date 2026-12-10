using Khabarwa.Application.Contracts.Dashboard;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;

public sealed class EditorialOverviewService(AppDbContext db) : IEditorialOverviewService
{
    public async Task<EditorialOverview> GetAsync(bool includeStaff, CancellationToken ct)
    {
        var states = db.States.Where(x => x.IsActive).Select(x => x.Id);
        var divisions = db.Divisions.Where(x => x.IsActive && states.Contains(x.StateId)).Select(x => x.Id);
        var districts = db.Districts.Where(x => x.IsActive && divisions.Contains(x.DivisionId));
        var stateCount = await states.CountAsync(ct);
        var divisionCount = await divisions.CountAsync(ct);
        var districtCount = await districts.CountAsync(ct);
        var categories = await db.NewsCategories.CountAsync(x => x.IsActive, ct);
        int? active = null, inactive = null;
        if (includeStaff)
        {
            active = await db.Users.CountAsync(x => x.Role == UserRole.BackOfficeUser && x.IsActive, ct);
            inactive = await db.Users.CountAsync(x => x.Role == UserRole.BackOfficeUser && !x.IsActive, ct);
        }
        return new EditorialOverview(stateCount, divisionCount, districtCount, categories, active, inactive);
    }
}
