using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AntigravityQuotaTracker
{
    public sealed class QuotaService
    {
        private readonly string? _cachedAgyPath;

        public QuotaService()
        {
            _cachedAgyPath = ResolveAgyPath();
        }

        public async Task<QuotaSnapshot> FetchAsync(CancellationToken cancellationToken = default)
        {
            var agyPath = _cachedAgyPath ?? ResolveAgyPath();
            if (string.IsNullOrEmpty(agyPath))
            {
                return new QuotaSnapshot
                {
                    Error = "agy.exe ei leitud (PATH / WinGet)."
                };
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = agyPath,
                    Arguments = "usage --output-format json",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using var process = new Process { StartInfo = psi };
                process.Start();

                var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

                try
                {
                    await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    return new QuotaSnapshot { Error = "agy usage päring aegus (15s)." };
                }

                var stdout = await stdoutTask.ConfigureAwait(false);
                var stderr = await stderrTask.ConfigureAwait(false);

                if (process.ExitCode != 0)
                {
                    var errText = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                    return new QuotaSnapshot
                    {
                        Error = $"agy usage viga ({process.ExitCode}): {Truncate(errText.Trim(), 120)}"
                    };
                }

                return ParseJson(stdout);
            }
            catch (Exception ex)
            {
                return new QuotaSnapshot
                {
                    Error = $"Lugemise viga: {ex.Message}"
                };
            }
        }

        private static QuotaSnapshot ParseJson(string json)
        {
            var snapshot = new QuotaSnapshot { FetchedAt = DateTimeOffset.Now };

            if (string.IsNullOrWhiteSpace(json))
            {
                snapshot.Error = "Tühi vastus agy usage käsust.";
                return snapshot;
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("command", out var cmd) ||
                !cmd.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("groups", out var groupsElem) ||
                groupsElem.ValueKind != JsonValueKind.Array)
            {
                snapshot.Error = "Ootamatu JSON formaat.";
                return snapshot;
            }

            foreach (var gElem in groupsElem.EnumerateArray())
            {
                var group = new QuotaGroup
                {
                    Name = GetString(gElem, "name"),
                    Description = GetString(gElem, "description")
                };

                if (gElem.TryGetProperty("buckets", out var bucketsElem) &&
                    bucketsElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var bElem in bucketsElem.EnumerateArray())
                    {
                        var bucket = new QuotaBucket
                        {
                            Id = GetString(bElem, "id"),
                            Name = GetString(bElem, "name"),
                            Description = GetString(bElem, "description"),
                            Window = GetString(bElem, "window"),
                            RemainingFraction = bElem.TryGetProperty("remaining_fraction", out var rf) &&
                                                rf.ValueKind == JsonValueKind.Number
                                ? rf.GetDouble()
                                : 1.0
                        };

                        var resetStr = GetString(bElem, "reset_time");
                        if (!string.IsNullOrWhiteSpace(resetStr) &&
                            DateTimeOffset.TryParse(resetStr, out var resetTime))
                        {
                            bucket.ResetTime = resetTime;
                        }

                        group.Buckets.Add(bucket);
                    }
                }

                snapshot.Groups.Add(group);
            }

            if (snapshot.Groups.Count == 0)
                snapshot.Error = "Ühtegi limiidigruppi ei leitud.";

            return snapshot;
        }

        private static string GetString(JsonElement elem, string prop)
        {
            return elem.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String
                ? val.GetString() ?? string.Empty
                : string.Empty;
        }

        private static string Truncate(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        private static string? ResolveAgyPath()
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var candidates = new[]
            {
                Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "agy.exe"),
                Path.Combine(localAppData, "Programs", "Antigravity", "agy.exe"),
                Path.Combine(localAppData, "agy", "agy.exe")
            };

            foreach (var c in candidates)
            {
                if (File.Exists(c))
                    return c;
            }

            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim(), "agy.exe");
                    if (File.Exists(candidate))
                        return candidate;
                }
                catch { }
            }

            return null;
        }
    }
}
