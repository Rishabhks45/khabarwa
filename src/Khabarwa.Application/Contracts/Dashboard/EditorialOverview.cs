namespace Khabarwa.Application.Contracts.Dashboard;

public sealed record EditorialOverview(int States, int Divisions, int Districts, int Categories, int? ActiveStaff, int? InactiveStaff);
