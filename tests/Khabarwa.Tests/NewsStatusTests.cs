using Khabarwa.Domain.Enums;
using Xunit;

namespace Khabarwa.Tests;

public class NewsStatusTests
{
    [Fact]
    public void DefaultStatus_IsDraft()
    {
        Assert.Equal(NewsStatus.Draft, default(NewsStatus));
    }
}
