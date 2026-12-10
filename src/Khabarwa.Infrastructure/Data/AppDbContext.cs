using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Data;

// Phase 1 has no application tables; the first feature that owns data adds its model and migration.
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
