using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Soenneker.Extensions.ValueTask;
using Soenneker.Utils.File.Abstract;
using Soenneker.Utils.File.Types.Abstract;
using Soenneker.Utils.File.Types.Dtos;

namespace Soenneker.Utils.File.Types;

public sealed class FileTypeUtil : IFileTypeUtil
{
    private static readonly Action<ILogger, string, int, Exception?> _logFiltering =
        LoggerMessage.Define<string, int>(LogLevel.Debug, default, "Filtering for video files in {dir}. Total files: {count}",
            new LogDefineOptions { SkipEnabledCheck = true });

    private static readonly Action<ILogger, int, Exception?> _logFiltered =
        LoggerMessage.Define<int>(LogLevel.Debug, default, "Finished filtering. Video count: {count}",
            new LogDefineOptions { SkipEnabledCheck = true });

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
            _logFiltering(_logger, directory, files.Count, null);

        List<FileInfo> result = FilterVideos(files);

        if (_logger.IsEnabled(LogLevel.Debug))
            _logFiltered(_logger, result.Count, null);
        return result;
    }

    private static List<FileInfo> FilterVideos(List<FileInfo> files)
    {
        int first = 0;
        while (first < files.Count && !IsVideoExtension(Path.GetExtension(files[first].Name.AsSpan())))
            first++;

        if (first == files.Count)
            return [];

        int remaining = files.Count - first;
        if (remaining == 1)
            return [files[first]];

        // Save one bit per file so the result needs only one exact-size backing array.
        int words = ((remaining - 1) >> 6) + 1;
        ulong[]? rented = null;
        Span<ulong> matches = words <= 64 ? stackalloc ulong[words] : (rented = ArrayPool<ulong>.Shared.Rent(words)).AsSpan(0, words);
        try
        {
            int count = 0;
            for (int block = 0; block < matches.Length; block++)
            {
                int offset = block * 64;
                int length = Math.Min(64, remaining - offset);
                ulong word = block == 0 ? 1UL : 0UL; // The first file is a known match.
                for (int bit = block == 0 ? 1 : 0; bit < length; bit++)
                {
                    FileInfo file = files[first + offset + bit];
                    if (IsVideoExtension(Path.GetExtension(file.Name.AsSpan())))
                        word |= 1UL << bit;
                }

                matches[block] = word;
                count += BitOperations.PopCount(word);
            }

            if (count == remaining)
                return files.GetRange(first, remaining);

            var result = new List<FileInfo>(count);
            foreach (ulong word in matches)
            {
                ulong bits = word;
                while (bits != 0)
                {
                    result.Add(files[first + BitOperations.TrailingZeroCount(bits)]);
                    bits &= bits - 1;
                }

                first += 64;
            }

            return result;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<ulong>.Shared.Return(rented);
        }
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
    public bool IsSubtitleExtension(string extension) =>
        string.Equals(extension, ".srt", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".vtt", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".ass", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".ssa", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".smi", StringComparison.OrdinalIgnoreCase);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVideoExtension(string extension) => IsVideoExtension(extension.AsSpan());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsVideoExtension(ReadOnlySpan<char> extension) => extension.Length switch
    {
        3 => extension.Equals(".ts", StringComparison.OrdinalIgnoreCase),
        4 => extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".mov", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".avi", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".mpg", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".m4v", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".wmv", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".asf", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".flv", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".wtv", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".3gp", StringComparison.OrdinalIgnoreCase),
        5 => extension.Equals(".webm", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".mpeg", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".m2ts", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".3gpp", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".divx", StringComparison.OrdinalIgnoreCase),
        7 => extension.Equals(".mpegts", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsImageExtension(string extension) => IsImageExtension(extension.AsSpan());

    private static bool IsImageExtension(ReadOnlySpan<char> extension) =>
        extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".tbn", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".ext", StringComparison.OrdinalIgnoreCase);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsAudioExtension(string extension) =>
        string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".aac", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".m4a", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".flac", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".alac", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(extension, ".e-ac3", StringComparison.OrdinalIgnoreCase);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVideoFile(string pathOrFileName) => IsVideoExtension(Path.GetExtension(pathOrFileName.AsSpan()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsImageFile(string pathOrFileName) => IsImageExtension(Path.GetExtension(pathOrFileName.AsSpan()));

    public bool? TryGetContainerMediaSet(string extension, out MediaFormatSet? set)
    {
        ArgumentNullException.ThrowIfNull(extension, "key");
        if (!extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase))
        {
            set = null;
            return false;
        }

        set = new MediaFormatSet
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
        };

        return true;
    }
}
