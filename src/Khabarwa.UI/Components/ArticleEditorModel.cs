using System.ComponentModel.DataAnnotations;
using Khabarwa.Application.Contracts.News;

namespace Khabarwa.UI.Components;

public sealed class ArticleEditorModel
{
    [Required, StringLength(300)] public string Title { get; set; } = "";
    [Required, StringLength(200), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$")] public string Slug { get; set; } = "";
    [Required, StringLength(1200)] public string Summary { get; set; } = "";
    [Required, StringLength(100000)] public string Content { get; set; } = "";
    [Required] public Guid? CategoryId { get; set; }
    public Guid? DistrictId { get; set; }
    public Guid? SubdivisionId { get; set; }
    public Guid? BlockId { get; set; }
    [StringLength(160)] public string SeoTitle { get; set; } = "";
    [StringLength(320)] public string SeoDescription { get; set; } = "";
    [StringLength(2200)] public string SocialCaption { get; set; } = "";
    public bool IsBreakingNews { get; set; }
    public bool IsFeatured { get; set; }
    public DateTime? EventAtIst { get; set; }
    public string TagText { get; set; } = "";
    public List<Guid> AdditionalDistrictIds { get; set; } = [];
    public Guid? FeaturedMediaId { get; set; }
    public int Version { get; set; }
    public List<SourceEditorModel> Sources { get; set; } = [];

    public SaveArticleRequest ToRequest() => new(Title.Trim(), Slug.Trim(), Summary.Trim(), Content.Trim(),
        CategoryId ?? Guid.Empty, DistrictId, SeoTitle.Trim(), SeoDescription.Trim(), SocialCaption.Trim(),
        IsBreakingNews, IsFeatured, EventAtIst is DateTime time
            ? new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), TimeSpan.FromMinutes(330)).ToUniversalTime() : null,
        Sources.Select(x => new ArticleSourceInput(x.Name.Trim(), x.Url.Trim())).ToList(), Version, TagText.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList(), AdditionalDistrictIds.ToList(), FeaturedMediaId, SubdivisionId, BlockId);

    public static ArticleEditorModel From(SaveArticleRequest x) => new()
    {
        Title=x.Title, Slug=x.Slug, Summary=x.Summary, Content=x.Content, CategoryId=x.CategoryId, DistrictId=x.DistrictId,
        SeoTitle=x.SeoTitle, SeoDescription=x.SeoDescription, SocialCaption=x.SocialCaption, IsBreakingNews=x.IsBreakingNews,
        IsFeatured=x.IsFeatured, EventAtIst=x.EventAt?.ToOffset(TimeSpan.FromMinutes(330)).DateTime, Version=x.Version,
        TagText=string.Join(", ", x.Tags ?? []), AdditionalDistrictIds=x.AdditionalDistrictIds?.ToList() ?? [],
        FeaturedMediaId=x.FeaturedMediaId, SubdivisionId=x.SubdivisionId, BlockId=x.BlockId,
        Sources=x.Sources.Select(s => new SourceEditorModel { Name=s.Name, Url=s.Url }).ToList()
    };
}
public sealed class SourceEditorModel
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
}
