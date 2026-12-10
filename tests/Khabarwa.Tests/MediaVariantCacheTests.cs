using Khabarwa.Application.Contracts.Media;
using Khabarwa.Infrastructure.Services;
using Xunit;

namespace Khabarwa.Tests;
public sealed class MediaVariantCacheTests
{
    [Fact]
    public void Variants_are_separate_and_oversized_entries_are_not_cached()
    {
        using var cache=new MediaVariantCache();
        var id=Guid.NewGuid();
        var thumb=new MediaContent([1,2,3],"image/webp");
        var social=new MediaContent([4,5,6],"image/jpeg");
        cache.Set(id,false,thumb);
        cache.Set(id,true,social);
        Assert.Same(thumb,cache.Get(id,false));
        Assert.Same(social,cache.Get(id,true));
        Assert.Null(cache.Get(Guid.NewGuid(),false));
        var large=Guid.NewGuid();
        cache.Set(large,false,new MediaContent(new byte[1024*1024],"image/webp"));
        Assert.Null(cache.Get(large,false));
    }
}
