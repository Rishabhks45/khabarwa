namespace Khabarwa.Domain.Entities;

public sealed class Block
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SubdivisionId { get; set; }
    public string Name { get; set; } = "";
    public string NameHindi { get; set; } = "";
    public string Slug { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
