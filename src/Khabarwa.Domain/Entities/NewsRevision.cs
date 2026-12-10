namespace Khabarwa.Domain.Entities;

public sealed class NewsRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ArticleId { get; set; }
    public Guid EditorId { get; set; }
    public int Version { get; set; } = 1;
    public string SnapshotJson { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
