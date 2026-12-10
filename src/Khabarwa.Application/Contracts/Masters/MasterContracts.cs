using System.ComponentModel.DataAnnotations;

namespace Khabarwa.Application.Contracts.Masters;

public sealed record RegionItem(Guid Id, Guid? ParentId, string Name, string NameHindi, string Slug, bool IsActive);
public sealed record CategoryItem(Guid Id, string Name, string NameHindi, string Slug, bool IsActive, int SortOrder);
public sealed record CategoryRequest(
    [Required, StringLength(120)] string Name,
    [Required, StringLength(120)] string NameHindi,
    [Required, StringLength(120), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$")] string Slug,
    bool IsActive,
    [Range(0, 10000)] int SortOrder);
public sealed record RegionRequest(
    Guid? ParentId,
    [Required, StringLength(120)] string Name,
    [Required, StringLength(120)] string NameHindi,
    [Required, StringLength(120), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$")] string Slug,
    bool IsActive);
public enum RegionLevel { State, Division, District, Subdivision, Block, Locality }
public enum MasterResult { Success, NotFound, Conflict, InvalidParent }
