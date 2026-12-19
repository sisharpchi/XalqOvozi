using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using XalqOvozi.Application;
using XalqOvozi.Domain;

namespace XalqOvozi.Infrastructure;

public sealed record MediaSettings
{
    public string Path { get; init; } = ".demo/media";
    public string Probe { get; init; } = "ffprobe";
    public int MinimumFreeMiB { get; init; } = 128;
}

public sealed record StagedMedia(string Key, string Name, long Size, string Hash, byte[] Signature);
public sealed class PrivateMedia
{
    private readonly MediaSettings settings;
    private readonly ILogger<PrivateMedia> logger;
    private readonly SemaphoreSlim capacity = new(4);
    public string Root { get; }

    public PrivateMedia(MediaSettings settings, ILogger<PrivateMedia> logger)
    {
        this.settings = settings;
        this.logger = logger;
        Root = Path.GetFullPath(settings.Path);
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Path.Combine(Root, "staging"));
    }

    public async Task<IDisposable> Reserve(CancellationToken ct)
    {
        if (!await capacity.WaitAsync(0, ct))
            throw new AppProblem(429, "Yuklashlar ko‘paydi. Birozdan keyin qayta urinib ko‘ring.");
        try
        {
            var drivePath = OperatingSystem.IsWindows() ? Path.GetPathRoot(Root)! : Root;
            var floor = Math.Max(0, settings.MinimumFreeMiB) * 1024L * 1024L;
            if (new DriveInfo(drivePath).AvailableFreeSpace < floor + 4 * Input.VideoLimit)
                throw new AppProblem(503, "Faylni saqlash uchun joy yetarli emas. Keyinroq urinib ko‘ring.");
            return new UploadSlot(capacity);
        }
        catch
        {
            capacity.Release();
            throw;
        }
    }

    public async Task<StagedMedia> Stage(Stream source, string name, long limit, CancellationToken ct)
    {
        var key = Guid.NewGuid().ToString("N");
        var path = StagingPath(key);
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        byte[] signature = new byte[256];
        long size = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Options = FileOptions.Asynchronous
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using var file = new FileStream(path, options);
            int read;
            while ((read = await source.ReadAsync(buffer.AsMemory(), ct)) != 0)
            {
                if (size + read > limit)
                    throw TooLarge();
                if (size < signature.Length)
                    buffer.AsSpan(0, Math.Min(read, signature.Length - (int)size)).CopyTo(signature.AsSpan((int)size));
                size += read;
                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
            }
            if (size == 0)
                throw new AppProblem(400, "Yozuv bo‘sh. Qayta yozing yoki boshqa faylni tanlang.", "media");
            return new StagedMedia(key, Sanitize(name), size, Convert.ToHexString(hash.GetHashAndReset()), signature);
        }
        catch
        {
            Remove(path);
            throw;
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    public async Task<string> Validate(StagedMedia media, MediaType type, CancellationToken ct)
    {
        if (media.Size > (type == MediaType.Audio ? Input.AudioLimit : Input.VideoLimit))
            throw TooLarge();
        var format = Container(media.Signature);
        if (format is null || type == MediaType.Video && format is not ("matroska" or "mov"))
            throw Unsupported();

        var info = new ProcessStartInfo(settings.Probe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        string[] arguments =
        [
            "-v", "error", "-max_alloc", "33554432", "-protocol_whitelist", "file", "-f", format,
            "-i", StagingPath(media.Key), "-count_packets", "-show_entries",
            "stream=codec_type,codec_name,nb_read_packets:format=format_name", "-of", "json"
        ];
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var probe = new Process { StartInfo = info };
        try { probe.Start(); }
        catch (Win32Exception)
        {
            logger.LogError("The configured ffprobe executable could not be started.");
            throw new AppProblem(503, "Yozuvni tekshirish xizmati vaqtincha ishlamayapti.");
        }

        try
        {
            var output = ReadBounded(probe.StandardOutput, 8192, timeout.Token);
            var errors = ReadBounded(probe.StandardError, 4096, timeout.Token);
            await probe.WaitForExitAsync(timeout.Token);
            var json = await output;
            if (probe.ExitCode != 0 || (await errors).Length != 0)
                throw Unsupported();
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("streams", out var streams) || streams.GetArrayLength() is < 1 or > 2)
                throw Unsupported();

            var audio = 0;
            var video = 0;
            foreach (var stream in streams.EnumerateArray())
            {
                if (!stream.TryGetProperty("nb_read_packets", out var packets) ||
                    !int.TryParse(packets.GetString(), out var packetCount) || packetCount <= 0 ||
                    !stream.TryGetProperty("codec_name", out var codec))
                    throw Unsupported();
                var kind = stream.GetProperty("codec_type").GetString();
                var name = codec.GetString();
                if (kind == "audio" && AudioCodec(format, name))
                    audio++;
                else if (kind == "video" && VideoCodec(format, name))
                    video++;
                else
                    throw Unsupported();
            }
            if (audio > 1 || video > 1 || (type == MediaType.Audio ? audio != 1 || video != 0 : video != 1))
                throw Unsupported();
        }
        catch (JsonException) { throw Unsupported(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Unsupported(); }
        finally
        {
            if (!probe.HasExited)
                probe.Kill(entireProcessTree: true);
        }

        return format switch
        {
            "matroska" => type == MediaType.Audio ? "audio/webm" : "video/webm",
            "mov" => type == MediaType.Audio ? "audio/mp4" : "video/mp4",
            "wav" => "audio/wav",
            "ogg" => "audio/ogg",
            _ => "audio/mpeg"
        };
    }

    private static async Task<string> ReadBounded(StreamReader reader, int limit, CancellationToken ct)
    {
        var output = new StringBuilder();
        var buffer = new char[1024];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), ct)) != 0)
        {
            if (output.Length + read > limit)
                throw Unsupported();
            output.Append(buffer, 0, read);
        }
        return output.ToString();
    }

    private static string? Container(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 }) &&
            bytes.IndexOf(new byte[] { 0x42, 0x82, 0x84, (byte)'w', (byte)'e', (byte)'b', (byte)'m' }) >= 0)
            return "matroska";
        if (bytes[4..].StartsWith("ftyp"u8)) return "mov";
        if (bytes.StartsWith("OggS"u8)) return "ogg";
        if (bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WAVE"u8)) return "wav";
        if (bytes.StartsWith("ID3"u8) || bytes[0] == 0xff && (bytes[1] & 0xe0) == 0xe0) return "mp3";
        return null;
    }

    private static bool AudioCodec(string format, string? codec) => format switch
    {
        "matroska" or "ogg" => codec is "opus" or "vorbis",
        "mov" => codec is "aac" or "opus" or "alac",
        "wav" => codec is "pcm_s16le" or "pcm_s24le" or "pcm_f32le" or "pcm_u8",
        "mp3" => codec == "mp3",
        _ => false
    };

    private static bool VideoCodec(string format, string? codec) => format switch
    {
        "matroska" => codec is "vp8" or "vp9" or "av1",
        "mov" => codec is "h264" or "hevc" or "av1",
        _ => false
    };

    public void Finalize(StagedMedia media) => File.Move(StagingPath(media.Key), FinalPath(media.Key));
    public void Discard(StagedMedia media) => Remove(StagingPath(media.Key));
    public void DiscardFinal(StagedMedia media) => Remove(FinalPath(media.Key));
    private string StagingPath(string key) => Path.Combine(Root, "staging", key + ".part");

    public string FinalPath(string key)
    {
        if (!Guid.TryParseExact(key, "N", out _))
            throw new InvalidOperationException("Invalid stored media key.");
        return Path.Combine(Root, key + ".media");
    }

    internal void Remove(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Media cleanup deferred ({ErrorType}).", ex.GetType().Name);
        }
    }

    private static string Sanitize(string name)
    {
        var basename = Path.GetFileName(name.Replace('\\', '/'));
        var clean = new string(basename.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_').TakeLast(150).ToArray());
        return string.IsNullOrWhiteSpace(clean) ? "yozuv" : clean.Trim();
    }

    private static AppProblem Unsupported() => new(415, "Yozuv formati yaroqsiz yoki qo‘llab-quvvatlanmaydi. Boshqa yozuvni tanlang.", "media");
    public static AppProblem TooLarge() => new(413, "Fayl juda katta. Ovoz uchun 15 MB, video uchun 50 MB gacha.", "media");

    private sealed class UploadSlot(SemaphoreSlim capacity) : IDisposable
    {
        public void Dispose() => capacity.Release();
    }
}

public sealed class MediaCleanup(PrivateMedia media, IServiceScopeFactory scopes, ILogger<MediaCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var cutoff = DateTime.UtcNow.AddHours(-24);
                foreach (var file in Directory.EnumerateFiles(Path.Combine(media.Root, "staging"), "*.part"))
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                        media.Remove(file);
                foreach (var batch in Directory.EnumerateFiles(media.Root, "*.media")
                             .Where(path => File.GetLastWriteTimeUtc(path) < cutoff).Chunk(100))
                {
                    var keys = batch.Select(Path.GetFileNameWithoutExtension).ToArray();
                    var referenced = (await db.Files.Where(x => keys.Contains(x.StorageKey))
                        .Select(x => x.StorageKey).ToListAsync(stoppingToken)).ToHashSet();
                    foreach (var path in batch)
                        if (!referenced.Contains(Path.GetFileNameWithoutExtension(path)))
                            media.Remove(path);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Media cleanup will retry ({ErrorType}).", ex.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
