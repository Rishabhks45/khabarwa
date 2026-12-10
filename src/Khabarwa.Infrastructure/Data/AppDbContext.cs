using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
