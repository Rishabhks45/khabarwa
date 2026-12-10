using Khabarwa.Application.Contracts.Advertising;
namespace Khabarwa.Application.Services;

public interface IAdvertisementService
{
    AdvertisementSettings Settings();
    string? AdsTxt();
    Task<IReadOnlyList<AdvertisementPlacementItem>> ListAsync(CancellationToken ct);
    Task<IReadOnlyList<PublicAdvertisement>> ActiveAsync(CancellationToken ct);
    Task<(AdvertisementResult Result,AdvertisementPlacementItem? Item)> SaveAsync(string key,SaveAdvertisementRequest request,CancellationToken ct);
}
