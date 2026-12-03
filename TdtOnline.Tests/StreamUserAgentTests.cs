using TdtOnline.Services;

namespace TdtOnline.Tests;

public class StreamUserAgentTests
{
    [Theory]
    [InlineData("https://liveingesta318.cdnmedia.tv/101televisionlive/smil:sevillaott.smil/playlist.m3u8")]
    [InlineData("https://LIVEINGESTA118.CDNMEDIA.TV/x.m3u8")]
    [InlineData("https://cdnmedia.tv/x.m3u8")]
    public void CdnmediaGoesAsSmartTv(string url) =>
        Assert.Equal(StreamUserAgent.SmartTv, StreamUserAgent.For(url));

    [Theory]
    [InlineData("https://rtvelivestream.akamaized.net/la1.m3u8")]
    [InlineData("https://notcdnmedia.tv/x.m3u8")]
    [InlineData("https://cdnmedia.tv.example.com/x.m3u8")]
    [InlineData("no es una direccion")]
    [InlineData("")]
    [InlineData(null)]
    public void OthersKeepTheDefault(string? url) =>
        Assert.Equal(StreamUserAgent.Default, StreamUserAgent.For(url));
}
