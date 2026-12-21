using System;
using System.Collections.Generic;
using System.Collections.Frozen;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Soenneker.Extensions.ValueTask;
using Soenneker.Utils.File.Abstract;
using Soenneker.Utils.File.Types.Abstract;
using Soenneker.Utils.File.Types.Dtos;

namespace Soenneker.Utils.File.Types;

///<inheritdoc cref="IFileTypeUtil"/>
public sealed class FileTypeUtil : IFileTypeUtil
{
    // Fast, process-wide lookup tables (no per-instance cost)
    private static readonly FrozenSet<string> _videoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".asf", ".avi", ".mov", ".mkv", ".mp4", ".wmv", ".m2ts", ".ts", ".mpegts", ".3gpp",
        ".flv", ".wtv", ".mpeg", ".mpg", ".m4v", ".3gp", ".webm", ".divx"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> _videoLookup = _videoExts.GetAlternateLookup<ReadOnlySpan<char>>();

    private static readonly FrozenSet<string> _subtitleExts = new[] { ".srt", ".smi", ".ssa", ".ass", ".vtt" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> _artworkExts = new[] { ".png", ".jpeg", ".jpg", ".tbn", ".ext" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> _artworkLookup = _artworkExts.GetAlternateLookup<ReadOnlySpan<char>>();

    private static readonly FrozenSet<string> _audioExts = new[] { ".aac", ".alac", ".e-ac3", ".flac", ".mp3", ".m4a", ".wav" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, MediaFormatSet?> _containerMediaSets = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mkv"] = new MediaFormatSet
        {
            AudioCodecs =
            [
                "aac",
                "ac3",
                "flac",
                "e-ac3",
                "flac",
                "mp2",
                "mp3"
            ],

            VideoCodecs =
            [
                "h264",
                "hevc",
                "h265",
                "mpeg4",
                "msmpeg4v2",
                "msmpeg4v3",
                "vc1",
                "vp9",
                "wmv3"
            ]
        }
    };

    private readonly ILogger<FileTypeUtil> _logger;
    private readonly IFileUtil _fileUtil;

    public FileTypeUtil(ILogger<FileTypeUtil> logger, IFileUtil fileUtil)
    {
        _logger = logger;
        _fileUtil = fileUtil;
    }

    public async ValueTask<List<FileInfo>> GetAllVideoFiles(string directory)
    {
        List<FileInfo> files = await _fileUtil.GetAllFileInfoInDirectoryRecursivelySafe(directory).NoSync();

        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug("Filtering for video files in {dir}. Total files: {count}", directory, files.Count);

        // Skip non-video entries before sizing the result, including directories with no videos.
        int first = 0;
        while (first < files.Count && !IsVideoExtension(Path.GetExtension(files[first].Name.AsSpan())))
            first++;

        var result = new List<FileInfo>(files.Count - first);
        if (first < files.Count)
            result.Add(files[first]);

        for (int i = first + 1; i < files.Count; i++)
        {
            FileInfo fi = files[i];
            if (IsVideoExtension(Path.GetExtension(fi.Name.AsSpan())))
                result.Add(fi);
        }

        // If a lot were filtered out, trim backing array
        if (result.Capacity > result.Count + 32)
            result.TrimExcess();

        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug("Finished filtering. Video count: {count}", result.Count);
        return result;
    }

    public async IAsyncEnumerable<FileInfo> EnumerateVideoFiles(string directory)
    {
        List<FileInfo> files = await _fileUtil.GetAllFileInfoInDirectoryRecursivelySafe(directory).NoSync();

        for (int i = 0; i < files.Count; i++)
        {
            FileInfo fi = files[i];

            if (IsVideoExtension(Path.GetExtension(fi.Name.AsSpan())))
                yield return fi;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsSubtitleExtension(string extension) => _subtitleExts.Contains(extension);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVideoExtension(string extension) => _videoExts.Contains(extension);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsVideoExtension(ReadOnlySpan<char> extension) => _videoLookup.Contains(extension);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsImageExtension(string extension) => _artworkExts.Contains(extension);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsAudioExtension(string extension) => _audioExts.Contains(extension);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVideoFile(string pathOrFileName) => IsVideoExtension(Path.GetExtension(pathOrFileName.AsSpan()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsImageFile(string pathOrFileName) => _artworkLookup.Contains(Path.GetExtension(pathOrFileName.AsSpan()));

    public bool? TryGetContainerMediaSet(string extension, out MediaFormatSet? set)
    {
        if (!_containerMediaSets.TryGetValue(extension, out MediaFormatSet? mapped) || mapped is null)
        {
            set = null;
            return false;
        }

        set = new MediaFormatSet
        {
            AudioCodecs = [.. mapped.AudioCodecs],
            VideoCodecs = [.. mapped.VideoCodecs]
        };

        return true;
    }
}
