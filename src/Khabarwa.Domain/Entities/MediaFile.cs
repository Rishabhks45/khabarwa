namespace Khabarwa.Domain.Entities;

public sealed class MediaFile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string OriginalName { get; set; } = "";
    public string AltText { get; set; } = "";
    public string Credit { get; set; } = "";
    public string RightsNote { get; set; } = "";
    public string ContentType { get; set; } = "image/webp";
    public int Width { get; set; }
    public int Height { get; set; }
    public long SizeBytes { get; set; }
    public byte[] Content { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}
