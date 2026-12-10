using System.ComponentModel.DataAnnotations;

namespace Khabarwa.UI.Components;

public sealed class MasterFormModel
{
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [Required, StringLength(120)] public string NameHindi { get; set; } = "";
    [Required, StringLength(120), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$", ErrorMessage = "Use lowercase letters, numbers and hyphens.")]
    public string Slug { get; set; } = "";
    public bool IsActive { get; set; } = true;
    [Range(0, 10000)] public int SortOrder { get; set; }
}
