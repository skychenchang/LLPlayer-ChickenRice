using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using FlyleafLib;
using FlyleafLib.ChickenRice;
using SevenZip;

namespace LLPlayer.Services;

public enum ChickenRiceInstallError
{
    Network,
    DiskSpace,
    NoPackage,
    Incomplete,
    Checksum,
    CorruptPackage,
    TargetLocked
}

/// <summary>User-facing failure of the installer; <see cref="Args"/> are passed to the localized message.</summary>
public sealed class ChickenRiceInstallException : Exception
{
    public ChickenRiceInstallError Code { get; }
    public object[] Args { get; }

    public ChickenRiceInstallException(ChickenRiceInstallError code, params object[] args)
        : base(code.ToString())
    {
        Code = code;
        Args = args;
    }
}

public sealed record ChickenRiceAsset(string Name, long Size, string Url);

public sealed record ChickenRicePackagePlan(
    string PackageId,
    string ZipName,
    string Sha256,
    long TotalSize,
    IReadOnlyList<ChickenRiceAsset> Parts);

public sealed record ChickenRiceInstallProgress(string Stage, double Fraction, string Detail);

/// <summary>
/// Installs one "translate" split-zip package of TransWithAI ChickenRice:
/// manifest → resumable part download → SHA-256 → background extraction → atomic replace.
/// </summary>
public sealed class ChickenRiceInstaller
{
    public static string TargetDirectory => ChickenRiceConfig.DefaultEngineDirectory;

    /// <summary>Kept next to the engine (same volume) so the final move is always a rename.</summary>
    public static string StagingDirectory => TargetDirectory + ".staging";

    // A 5 GB download must not be cut by a fixed request timeout; cancellation is user-driven.
    private static readonly HttpClient Http = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    static ChickenRiceInstaller()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("LLPlayer-ChickenRice/1.0");
    }

    public async Task InstallAsync(
        string packageId, IProgress<ChickenRiceInstallProgress> progress, CancellationToken token)
    {
        ChickenRicePackagePlan plan = await ResolveAsync(packageId, progress, token);
        CheckDiskSpace(plan);

        try
        {
            List<string> parts = await DownloadAsync(plan, progress, token);
            await InstallFromPartsAsync(plan, parts, progress, token);
        }
        catch (OperationCanceledException)
        {
            // Explicit cancel: drop the partial download to free the disk.
            DeleteStaging();
            throw;
        }
    }

    /// <summary>Reads the package manifest, which lists the ordered parts and the SHA-256 of the whole zip.</summary>
    public async Task<ChickenRicePackagePlan> ResolveAsync(
        string packageId, IProgress<ChickenRiceInstallProgress> progress, CancellationToken token)
    {
        progress.Report(new("resolving", 0, packageId));

        string zipName = ChickenRiceCatalog.AssetBase(packageId);
        string prefix = $"https://github.com/{ChickenRiceCatalog.Repo}/releases/";

        // "latest/download" redirects to the newest release, so no (rate-limited) API call is needed.
        string[] bases =
        [
            prefix + "latest/download/",
            prefix + $"download/{ChickenRiceCatalog.DefaultTag}/"
        ];

        Exception last = new InvalidOperationException("No release base tried");

        foreach (string urlBase in bases)
        {
            try
            {
                string manifestUrl = urlBase + Uri.EscapeDataString(zipName) + ".manifest";
                string json = await Http.GetStringAsync(manifestUrl, token);
                ChickenRiceManifest manifest = ChickenRiceManifestParser.Parse(json);

                if (!manifest.Name.Equals(zipName, StringComparison.OrdinalIgnoreCase))
                {
                    last = new FormatException($"Manifest describes '{manifest.Name}', expected '{zipName}'");
                    continue;
                }

                List<ChickenRiceAsset> parts = [];
                for (int i = 0; i < manifest.Chunks.Length; i++)
                {
                    long size = i < manifest.Chunks.Length - 1
                        ? manifest.ChunkSize
                        : manifest.Size - manifest.ChunkSize * (manifest.Chunks.Length - 1);

                    parts.Add(new ChickenRiceAsset(manifest.Chunks[i], size, urlBase + Uri.EscapeDataString(manifest.Chunks[i])));
                }

                return new ChickenRicePackagePlan(packageId, zipName, manifest.Sha256, manifest.Size, parts);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                last = ex;
            }
        }

        throw new ChickenRiceInstallException(ChickenRiceInstallError.Network, packageId, last.Message);
    }

    /// <summary>Downloads every part into the staging folder, resuming partial files. Returns the ordered part paths.</summary>
    public async Task<List<string>> DownloadAsync(
        ChickenRicePackagePlan plan, IProgress<ChickenRiceInstallProgress> progress, CancellationToken token)
    {
        Directory.CreateDirectory(StagingDirectory);

        List<string> paths = plan.Parts.Select(p => Path.Combine(StagingDirectory, p.Name)).ToList();

        long done = 0;
        for (int i = 0; i < plan.Parts.Count; i++)
        {
            if (File.Exists(paths[i]))
                done += Math.Min(new FileInfo(paths[i]).Length, plan.Parts[i].Size);
        }

        Stopwatch throttle = Stopwatch.StartNew();
        object reportLock = new();
        void Report()
        {
            lock (reportLock)
            {
                if (throttle.ElapsedMilliseconds < 200)
                    return;

                throttle.Restart();
                double fraction = plan.TotalSize > 0 ? Math.Clamp(done / (double)plan.TotalSize, 0, 1) : 0;
                progress.Report(new("downloading", fraction,
                    $"{done / 1024 / 1024} / {plan.TotalSize / 1024 / 1024} MB"));
            }
        }

        progress.Report(new("downloading", plan.TotalSize > 0 ? Math.Clamp(done / (double)plan.TotalSize, 0, 1) : 0,
            $"{done / 1024 / 1024} / {plan.TotalSize / 1024 / 1024} MB"));

        // Two parts in flight: GitHub serves split parts from independent CDN
        // connections, and serial downloads leave most of the bandwidth idle.
        // Two is conservative enough for rate-limited mirrors.
        using SemaphoreSlim gate = new(2);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token);

        Task RunPartAsync(int i)
        {
            return Task.Run(async () =>
            {
                await gate.WaitAsync(linked.Token);
                try
                {
                    await DownloadPartAsync(plan.Parts[i], paths[i], bytes =>
                    {
                        Interlocked.Add(ref done, bytes);
                        Report();
                    }, linked.Token);
                }
                finally
                {
                    gate.Release();
                }
            }, linked.Token);
        }

        Task whenAll = Task.WhenAll(System.Linq.Enumerable.Range(0, plan.Parts.Count).Select(RunPartAsync));
        _ = whenAll.ContinueWith(
            t => { if (t.IsFaulted) linked.Cancel(); },
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

        try
        {
            await whenAll;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            // The cancel came from the sibling-failure hookup, not the user:
            // surface the real error so staging is kept for a resumable retry.
            throw whenAll.Exception!.GetBaseException();
        }

        return paths;
    }

    /// <summary>Verifies the concatenated package and replaces the engine directory atomically.</summary>
    public async Task InstallFromPartsAsync(
        ChickenRicePackagePlan plan, IReadOnlyList<string> parts,
        IProgress<ChickenRiceInstallProgress> progress, CancellationToken token)
    {
        progress.Report(new("verifying", 1, ""));

        string actualHash;
        using (MultiPartStream stream = new(parts))
            actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stream, token));

        if (!actualHash.Equals(plan.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            // A checksum mismatch means the parts are damaged beyond resume: drop them.
            DeleteStaging();
            throw new ChickenRiceInstallException(ChickenRiceInstallError.Checksum, plan.PackageId);
        }

        progress.Report(new("extracting", 0, ""));

        string extractDir = Path.Combine(StagingDirectory, "extract");
        if (Directory.Exists(extractDir))
            Directory.Delete(extractDir, true);

        Directory.CreateDirectory(extractDir);

        SevenZipBase.SetLibraryPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lib", "7z.dll"));

        // Extraction takes minutes: keep it off the UI thread.
        await Task.Run(() =>
        {
            using MultiPartStream stream = new(parts);
            using SevenZipExtractor extractor = new(stream);
            extractor.Extracting += (_, e) =>
                progress.Report(new("extracting", e.PercentDone / 100.0, ""));
            extractor.ExtractArchive(extractDir);
        }, token);

        string? infer = Directory.EnumerateFiles(extractDir, "infer.exe", SearchOption.AllDirectories).FirstOrDefault();
        if (infer is null)
            throw new ChickenRiceInstallException(ChickenRiceInstallError.CorruptPackage, plan.PackageId);

        progress.Report(new("installing", 1, TargetDirectory));

        try
        {
            ReplaceDirectory(Path.GetDirectoryName(infer)!, TargetDirectory);
        }
        catch (IOException ex)
        {
            throw new ChickenRiceInstallException(ChickenRiceInstallError.TargetLocked, ex.Message);
        }

        DeleteStaging();
        progress.Report(new("done", 1, TargetDirectory));
    }

    private static async Task DownloadPartAsync(
        ChickenRiceAsset part, string partPath, Action<long> onBytes, CancellationToken token)
    {
        Exception? transient = null;

        for (int attempt = 0; attempt < 4; attempt++)
        {
            token.ThrowIfCancellationRequested();

            long have = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
            if (have > part.Size)
            {
                // Longer than expected: corrupt, start over.
                File.Delete(partPath);
                have = 0;
            }

            if (have == part.Size)
                return;

            try
            {
                using HttpRequestMessage request = new(HttpMethod.Get, part.Url);
                if (have > 0)
                    request.Headers.Range = new RangeHeaderValue(have, null);

                using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                // Check the status before touching the file: a transient 5xx must
                // not discard bytes already downloaded, the retry resumes from them.
                response.EnsureSuccessStatusCode();

                if (have > 0 && response.StatusCode != HttpStatusCode.PartialContent)
                {
                    // Server ignored the range and sends the whole part: restart from zero.
                    File.Delete(partPath);
                    continue;
                }

                await using Stream remote = await response.Content.ReadAsStreamAsync(token);
                await using FileStream file = new(partPath,
                    have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);

                byte[] buffer = new byte[1 << 16];
                int read;
                while ((read = await remote.ReadAsync(buffer, token)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), token);
                    onBytes(read);
                }

                transient = null;
                break;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                // Transient failure: the partial file is kept and the next attempt resumes it.
                transient = ex;
                if (attempt == 3)
                    break;
            }
        }

        long length = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
        if (length != part.Size)
        {
            // Retries exhausted on a network/stream error: report it as the localized
            // network failure instead of letting a raw English exception reach the UI.
            if (transient is not null)
                throw new ChickenRiceInstallException(ChickenRiceInstallError.Network, part.Name, transient.Message);

            throw new ChickenRiceInstallException(ChickenRiceInstallError.Incomplete, part.Name, length, part.Size);
        }
    }

    private static void CheckDiskSpace(ChickenRicePackagePlan plan)
    {
        // Staging holds the compressed parts (TotalSize) plus the extracted engine
        // (~1.6x TotalSize), so a 2x estimate lets the disk fill up mid-extraction.
        long need = plan.TotalSize * 3;
        long free = FreeSpace(TargetDirectory);

        if (free > 0 && free < need)
            throw new ChickenRiceInstallException(ChickenRiceInstallError.DiskSpace,
                need / 1024 / 1024 / 1024, free / 1024 / 1024 / 1024);
    }

    private static void ReplaceDirectory(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        string backup = target + ".old";
        if (Directory.Exists(backup))
            Directory.Delete(backup, true);

        bool hadPrevious = Directory.Exists(target);
        if (hadPrevious)
            Directory.Move(target, backup);

        try
        {
            Directory.Move(source, target);
        }
        catch
        {
            if (hadPrevious && !Directory.Exists(target) && Directory.Exists(backup))
                Directory.Move(backup, target);
            throw;
        }

        if (Directory.Exists(backup))
            Directory.Delete(backup, true);
    }

    public static void DeleteStaging()
    {
        try
        {
            if (Directory.Exists(StagingDirectory))
                Directory.Delete(StagingDirectory, true);
        }
        catch
        {
            // Best effort only.
        }
    }

    private static long FreeSpace(string path)
    {
        try
        {
            string dir = path;
            while (!Directory.Exists(dir) && !string.IsNullOrEmpty(dir))
                dir = Path.GetDirectoryName(dir) ?? "";

            string root = Path.GetPathRoot(string.IsNullOrEmpty(dir) ? AppDomain.CurrentDomain.BaseDirectory : dir)!;
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Read-only, seekable stream over the ordered split parts: the whole zip is never materialized.</summary>
    private sealed class MultiPartStream : Stream
    {
        private readonly string[] _paths;
        private readonly long[] _lengths;
        private readonly long[] _offsets;
        private readonly long _length;
        private FileStream? _current;
        private int _currentIndex = -1;
        private long _position;

        public MultiPartStream(IReadOnlyList<string> parts)
        {
            _paths = parts.ToArray();
            _lengths = new long[_paths.Length];
            _offsets = new long[_paths.Length];

            for (int i = 0; i < _paths.Length; i++)
            {
                _offsets[i] = _length;
                _lengths[i] = new FileInfo(_paths[i]).Length;
                _length += _lengths[i];
            }
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set => Seek(value, SeekOrigin.Begin);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= _length || count == 0)
                return 0;

            int index = IndexOf(_position);
            if (_currentIndex != index)
            {
                _current?.Dispose();
                _current = new FileStream(_paths[index], FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.RandomAccess);
                _currentIndex = index;
            }

            long within = _position - _offsets[index];
            int toRead = (int)Math.Min(count, _lengths[index] - within);

            // A seek may have landed inside the part that is already open: the
            // underlying file position must follow the logical position, otherwise
            // zip readers that jump back within one part get misplaced bytes.
            if (_current!.Position != within)
                _current.Position = within;

            int read = _current!.Read(buffer, offset, toRead);
            if (read == 0)
                throw new EndOfStreamException($"Unexpected end of {Path.GetFileName(_paths[index])}");

            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target = origin switch
            {
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => offset
            };

            if (target < 0)
                throw new IOException("Seek before the start of the package");

            _position = target;
            return _position;
        }

        private int IndexOf(long position)
        {
            // Binary search: zip readers seek a lot while extracting, and the
            // linear scan shows up in profiles once packages have many parts.
            int lo = 0;
            int hi = _offsets.Length - 1;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (position < _offsets[mid] + _lengths[mid])
                    hi = mid;
                else
                    lo = mid + 1;
            }

            return lo;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _current?.Dispose();

            base.Dispose(disposing);
        }
    }
}
