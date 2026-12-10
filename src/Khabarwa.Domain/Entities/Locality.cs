namespace Khabarwa.Domain.Entities;

public sealed class Locality
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BlockId { get; set; }
    public string Name { get; set; } = "";
    public string NameHindi { get; set; } = "";
    public string Slug { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
