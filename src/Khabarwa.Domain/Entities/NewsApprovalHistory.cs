using Khabarwa.Domain.Enums;

namespace Khabarwa.Domain.Entities;

public sealed class NewsApprovalHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ArticleId { get; set; }
    public Guid ActorId { get; set; }
    public NewsStatus FromStatus { get; set; }
    public NewsStatus ToStatus { get; set; }
    public int Version { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
