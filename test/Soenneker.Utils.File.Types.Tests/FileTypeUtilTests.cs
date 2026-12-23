using Soenneker.Utils.Directory.Abstract;
using Soenneker.Utils.File.Abstract;
using System;
using System.IO;
using System.Threading.Tasks;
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

    [Test]
    public void ExtensionLookupsPreserveSupportedFormatsAndIndependentCodecLists()
    {
        foreach (string ext in new[] { ".asf", ".avi", ".mov", ".mkv", ".mp4", ".wmv", ".m2ts", ".ts", ".mpegts", ".3gpp",
                     ".flv", ".wtv", ".mpeg", ".mpg", ".m4v", ".3gp", ".webm", ".divx" })
        {
            if (!_util.IsVideoExtension(ext) || !_util.IsVideoFile("movie" + ext.ToUpperInvariant()))
                throw new InvalidOperationException(ext);
        }

        if (!_util.IsAudioExtension(".E-AC3") || !_util.IsSubtitleExtension(".SsA") || !_util.IsImageFile("image.JpEg") ||
            _util.IsImageExtension("jpg") || _util.IsAudioExtension(".mp4") || _util.IsVideoExtension(".mp4x"))
            throw new InvalidOperationException("Unexpected media classification.");

        if (_util.TryGetContainerMediaSet(".MkV", out var first) != true || first is null)
            throw new InvalidOperationException("Expected MKV support.");

        first.AudioCodecs.Clear();
        first.VideoCodecs.Clear();
        if (_util.TryGetContainerMediaSet(".mkv", out var next) != true || next is null ||
            next.AudioCodecs.Count != 7 || next.VideoCodecs.Count != 9 || _util.TryGetContainerMediaSet(".mp4", out _) != false)
            throw new InvalidOperationException("Codec lists must be independent.");
    }

    [Test]
    public async Task FilteringAcrossMultipleBlocksPreservesAllVideoFiles()
    {
        string root = await Resolve<IDirectoryUtil>(true).CreateTempDirectory();
        try
        {
            for (int i = 0; i < 150; i++)
                await Resolve<IFileUtil>(true).Write(System.IO.Path.Combine(root, i + (i % 3 == 0 ? ".txt" : ".Mp4")), "");

            var files = await _util.GetAllVideoFiles(root);
            if (files.Count != 100 || files.Exists(file => file.Extension != ".Mp4"))
                throw new InvalidOperationException("Unexpected video filter result.");
        }
        finally
        {
            await Resolve<IDirectoryUtil>(true).Delete(root);
        }
    }

    [Test]
    public async Task Recursive_scan_filters_before_materializing_and_preserves_the_snapshot()
    {
        string root = await Resolve<IDirectoryUtil>(true).CreateTempDirectory();
        try
        {
            string nested = (await Resolve<IFileUtil>(true).CreateDirectory(System.IO.Path.Combine(root, "folder.mp4"))).FullName;
            await Resolve<IFileUtil>(true).Write(System.IO.Path.Combine(nested, "movie.MkV"), "abc");
            await Resolve<IFileUtil>(true).Write(System.IO.Path.Combine(nested, "movie.mp4.txt"), "");
            await Resolve<IFileUtil>(true).Write(System.IO.Path.Combine(root, "clip.TS"), "");

            var videos = await _util.GetAllVideoFiles(root);
            if (videos.Count != 2 || !videos.Exists(file => file.Name == "movie.MkV" && file.Length == 3))
                throw new InvalidOperationException("Unexpected recursive scan result.");

            int count = 0;
            await foreach (FileInfo file in _util.EnumerateVideoFiles(root))
            {
                if (!videos.Exists(video => video.FullName == file.FullName))
                    throw new InvalidOperationException("Unexpected snapshot entry.");

                if (++count == 1)
                    await Resolve<IFileUtil>(true).Write(System.IO.Path.Combine(nested, "later.mp4"), "");
            }

            if (count != 2 || (await _util.GetAllVideoFiles(System.IO.Path.Combine(root, "missing"))).Count != 0)
                throw new InvalidOperationException("Unexpected snapshot size.");
        }
        finally
        {
            await Resolve<IDirectoryUtil>(true).Delete(root);
        }
    }
}
