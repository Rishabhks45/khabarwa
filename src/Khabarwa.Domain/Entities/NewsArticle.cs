using Khabarwa.Domain.Enums;

namespace Khabarwa.Domain.Entities;

public sealed class NewsArticle
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AuthorId { get; set; }
    public Guid CategoryId { get; set; }
    public Guid? FeaturedMediaId { get; set; }
    public Guid? DistrictId { get; set; }
    public Guid? SubdivisionId { get; set; }
    public Guid? BlockId { get; set; }
    public string Title { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Content { get; set; } = "";
    public string? EnglishTitle { get; set; }
    public string? EnglishSummary { get; set; }
    public string? EnglishContent { get; set; }
    public int? EnglishSourceVersion { get; set; }
    public string SeoTitle { get; set; } = "";
    public string SeoDescription { get; set; } = "";
    public string SocialCaption { get; set; } = "";
    public NewsStatus Status { get; set; }
    public NewsOrigin Origin { get; set; }
    public string Fingerprint { get; set; } = "";
    public bool IsBreakingNews { get; set; }
    public bool IsFeatured { get; set; }
    public DateTimeOffset? EventAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string[] Tags { get; set; } = [];
    public int Version { get; set; } = 1;
}
