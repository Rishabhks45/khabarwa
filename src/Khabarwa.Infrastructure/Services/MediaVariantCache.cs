using Khabarwa.Application.Contracts.Media;
using Microsoft.Extensions.Caching.Memory;

namespace Khabarwa.Infrastructure.Services;

// Dedicated per-process size-limited cache; not used for authorization decisions.
public sealed class MediaVariantCache:IDisposable
{
    private const int Limit=32*1024*1024;
    private readonly MemoryCache cache=new(new MemoryCacheOptions{SizeLimit=Limit});
    public MediaContent? Get(Guid id,bool social)=>cache.TryGetValue((id,social),out MediaContent? value)?value:null;
    public void Set(Guid id,bool social,MediaContent value)
    {
        // Avoid admitting oversized derivatives. Size includes estimated entry overhead.
        var size=value.Bytes.LongLength+256;
        if(size>1024*1024)return;
        cache.Set((id,social),value,new MemoryCacheEntryOptions{Size=size,AbsoluteExpirationRelativeToNow=TimeSpan.FromMinutes(10)});
    }
    public void Dispose()=>cache.Dispose();
}
