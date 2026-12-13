using Soenneker.Utils.File.Types.Abstract;
using Soenneker.Tests.HostedUnit;


namespace Soenneker.Utils.File.Types.Tests;

[ClassDataSource<Host>(Shared = SharedType.PerTestSession)]
public class FileTypeUtilTests : HostedUnitTest
{
    private readonly IFileTypeUtil _util;

    public FileTypeUtilTests(Host host) : base(host)
    {
        _util = Resolve<IFileTypeUtil>(true);
    }

    [Test]
    public void Video_lookup_matches_extensions_case_insensitively()
    {
        if (!_util.IsVideoFile("video.Mp4") || _util.IsVideoFile("video.mp4.txt") || _util.IsVideoFile("video"))
            throw new System.InvalidOperationException("Video file extension lookup failed.");
    }
}
