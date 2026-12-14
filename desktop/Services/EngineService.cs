using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Ignite.Desktop.Models;

namespace Ignite.Desktop.Services
{
    public class EngineService
    {
        private const int ProcessTimeoutSeconds = 60;
        private readonly string _coreExecutablePath;
        private readonly string _cacheDirectory;

        public EngineService()
        {
            _coreExecutablePath = ResolveCoreExecutablePath();
            _cacheDirectory = Path.Combine(Path.GetTempPath(), "IgniteMedical_Cache");
            Directory.CreateDirectory(_cacheDirectory);
            CleanupStaleCacheFiles();
        }

        public void CleanupStaleCacheFiles(TimeSpan? maxAge = null)
        {
            DateTime cutoffUtc = DateTime.UtcNow - (maxAge ?? TimeSpan.FromHours(24));
            foreach (string pattern in new[] { "result_*.json", "sym_*.json" })
            {
                try
                {
                    foreach (string file in Directory.EnumerateFiles(_cacheDirectory, pattern))
                    {
                        try
                        {
                            if (File.GetLastWriteTimeUtc(file) < cutoffUtc)
                                File.Delete(file);
                        }
                        catch
                        {
                            // Best-effort cleanup of stale cache files
                        }
                    }
                }
                catch
                {
                    // Ignore inaccessible cache directory
                }
            }
        }

        public string CacheDirectory => _cacheDirectory;

        public string CoreExecutablePath => _coreExecutablePath;

        public bool IsEngineAvailable =>
            !string.IsNullOrWhiteSpace(_coreExecutablePath) && File.Exists(_coreExecutablePath);

        public string GetCacheFilePath(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                throw new ArgumentException("Der Cache-Dateiname darf nicht leer sein.", nameof(fileName));

            return Path.Combine(_cacheDirectory, fileName);
        }

        private static string ResolveCoreExecutablePath()
        {
            string baseDir = AppContext.BaseDirectory;
            DirectoryInfo? dir = new DirectoryInfo(baseDir);

            // Search AppContext.BaseDirectory and up to 5 parent directory levels
            for (int level = 0; level <= 5 && dir != null; level++)
            {
                string directCandidate = Path.Combine(dir.FullName, "ignite-core.exe");
                if (File.Exists(directCandidate))
                    return Path.GetFullPath(directCandidate);

                string coreSubCandidate = Path.Combine(dir.FullName, "core", "ignite-core.exe");
                if (File.Exists(coreSubCandidate))
                    return Path.GetFullPath(coreSubCandidate);

                dir = dir.Parent;
            }

            // Search directories listed in PATH
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(pathEnv))
            {
                foreach (string rawEntry in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    string entry = rawEntry.Trim().Trim('"');
                    if (string.IsNullOrWhiteSpace(entry))
                        continue;

                    try
                    {
                        string candidate = Path.Combine(entry, "ignite-core.exe");
                        if (File.Exists(candidate))
                            return Path.GetFullPath(candidate);
                    }
                    catch
                    {
                        // Ignore malformed PATH entries
                    }
                }
            }

            return Path.GetFullPath(Path.Combine(baseDir, "ignite-core.exe"));
        }

        public async Task<AnalysisResult?> RunAnalysisAsync(
            string imagePath,
            double kFactor,
            double kernelFactor,
            string thresholdMode,
            bool vascular,
            bool perfusion,
            int[]? roi = null,
            string? luaScriptPath = null,
            bool reconstruct3d = true,
            CancellationToken cancellationToken = default)
        {
            if (!IsEngineAvailable)
            {
                throw new FileNotFoundException(
                    $"Die Go-Engine 'ignite-core.exe' wurde nicht gefunden unter: {_coreExecutablePath}. Bitte zuerst 'go build' in core/ ausführen.",
                    _coreExecutablePath);
            }

            string outJson = GetCacheFilePath($"result_{Guid.NewGuid():N}.json");
            var inv = CultureInfo.InvariantCulture;

            var args = new List<string>
            {
                "-mode=cli",
                $"-input={Path.GetFullPath(imagePath)}",
                $"-output={outJson}",
                $"-maskdir={_cacheDirectory}",
                $"-k={kFactor.ToString("F2", inv)}",
                $"-kernel={kernelFactor.ToString("F3", inv)}",
                $"-threshmode={thresholdMode}",
                $"-vascular={(vascular ? "true" : "false")}",
                $"-perfusion={(perfusion ? "true" : "false")}",
                $"-reconstruct3d={(reconstruct3d ? "true" : "false")}"
            };

            if (roi != null && roi.Length == 4)
            {
                args.Add($"-roi={roi[0]},{roi[1]},{roi[2]},{roi[3]}");
            }

            if (!string.IsNullOrWhiteSpace(luaScriptPath) && File.Exists(luaScriptPath))
            {
                args.Add($"-lua={Path.GetFullPath(luaScriptPath)}");
            }

            try
            {
                await RunCoreProcessAsync(args, "Die Bildanalyse", cancellationToken);

                if (!File.Exists(outJson))
                {
                    throw new InvalidOperationException("Die Bildanalyse hat keine Ergebnisdatei erzeugt.");
                }

                string jsonContent = await File.ReadAllTextAsync(outJson, Encoding.UTF8, cancellationToken);
                return JsonSerializer.Deserialize<AnalysisResult>(jsonContent);
            }
            finally
            {
                TryDeleteTempFile(outJson);
            }
        }

        public async Task<BilateralResult?> RunBilateralSymmetryAsync(
            string leftPath,
            string rightPath,
            float thresholdDelta = 15.0f,
            CancellationToken cancellationToken = default)
        {
            if (!IsEngineAvailable)
            {
                throw new FileNotFoundException(
                    $"Die Go-Engine 'ignite-core.exe' wurde nicht gefunden unter: {_coreExecutablePath}.",
                    _coreExecutablePath);
            }

            string outJson = GetCacheFilePath($"sym_{Guid.NewGuid():N}.json");
            var inv = CultureInfo.InvariantCulture;

            var args = new List<string>();
            if (string.Equals(Path.GetFullPath(leftPath), Path.GetFullPath(rightPath), StringComparison.OrdinalIgnoreCase))
            {
                // Single dual-limb image -> automated limb split
                args.Add("-mode=split-symmetry");
                args.Add($"-input={Path.GetFullPath(leftPath)}");
                args.Add($"-output={outJson}");
                args.Add($"-threshdelta={thresholdDelta.ToString("F1", inv)}");
            }
            else
            {
                // Two separate contralateral images
                args.Add("-mode=symmetry");
                args.Add($"-left={Path.GetFullPath(leftPath)}");
                args.Add($"-right={Path.GetFullPath(rightPath)}");
                args.Add($"-output={outJson}");
                args.Add($"-threshdelta={thresholdDelta.ToString("F1", inv)}");
            }

            try
            {
                await RunCoreProcessAsync(args, "Der bilaterale Vergleich", cancellationToken);

                if (!File.Exists(outJson))
                {
                    throw new InvalidOperationException("Der bilaterale Vergleich hat keine Ergebnisdatei erzeugt.");
                }

                string jsonContent = await File.ReadAllTextAsync(outJson, Encoding.UTF8, cancellationToken);
                return JsonSerializer.Deserialize<BilateralResult>(jsonContent);
            }
            finally
            {
                TryDeleteTempFile(outJson);
            }
        }

        private async Task RunCoreProcessAsync(
            IReadOnlyList<string> argumentList,
            string operationName,
            CancellationToken cancellationToken = default)
        {
            string? workingDir = Path.GetDirectoryName(_coreExecutablePath);
            if (string.IsNullOrWhiteSpace(workingDir) || !Directory.Exists(workingDir))
                workingDir = AppContext.BaseDirectory;

            var psi = new ProcessStartInfo
            {
                FileName = _coreExecutablePath,
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (string arg in argumentList)
            {
                psi.ArgumentList.Add(arg);
            }

            using var process = new Process { StartInfo = psi };
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(ProcessTimeoutSeconds));
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            if (!process.Start())
            {
                throw new InvalidOperationException($"{operationName} konnte nicht gestartet werden ('{_coreExecutablePath}').");
            }

            // Start async stream reads BEFORE WaitForExitAsync to prevent stdout/stderr buffer deadlock
            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(linkedCts.Token);
            Task<string> stderrTask = process.StandardError.ReadToEndAsync(linkedCts.Token);

            try
            {
                await process.WaitForExitAsync(linkedCts.Token);
                await Task.WhenAll(stdoutTask, stderrTask);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Best-effort process tree termination on cancellation/timeout
                }

                if (cancellationToken.IsCancellationRequested)
                    throw;

                throw new TimeoutException($"{operationName} hat das Zeitlimit von {ProcessTimeoutSeconds} Sekunden überschritten.");
            }

            string stdout = await stdoutTask;
            string stderr = await stderrTask;

            if (process.ExitCode != 0)
            {
                string detail = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : stdout.Trim();
                throw new InvalidOperationException($"{operationName} ist fehlgeschlagen (Exit-Code {process.ExitCode}): {detail}");
            }
        }

        private static void TryDeleteTempFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best-effort cleanup of temporary JSON output
            }
        }
    }
}
