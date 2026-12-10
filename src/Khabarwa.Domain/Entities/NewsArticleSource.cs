namespace Khabarwa.Domain.Entities;

public sealed class NewsArticleSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ArticleId { get; set; }
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
}
