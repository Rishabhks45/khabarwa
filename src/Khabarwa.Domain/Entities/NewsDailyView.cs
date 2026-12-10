namespace Khabarwa.Domain.Entities;
public sealed class NewsDailyView
{
    public Guid ArticleId { get; set; }
    public DateOnly Day { get; set; }
    public long Views { get; set; }
}
