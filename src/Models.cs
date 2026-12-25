using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AntigravityQuotaTracker
{
    public sealed class QuotaBucket
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Window { get; set; } = string.Empty;
        public double RemainingFraction { get; set; } = 1.0;
        public DateTimeOffset? ResetTime { get; set; }

        public int RemainingPercent => (int)Math.Round(Math.Clamp(RemainingFraction, 0.0, 1.0) * 100.0);
        public int UsedPercent => 100 - RemainingPercent;
    }

    public sealed class QuotaGroup
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<QuotaBucket> Buckets { get; set; } = new List<QuotaBucket>();

        public QuotaBucket? Weekly => Buckets.Find(b =>
            string.Equals(b.Window, "weekly", StringComparison.OrdinalIgnoreCase) ||
            b.Id.Contains("weekly", StringComparison.OrdinalIgnoreCase));

        public QuotaBucket? FiveHour => Buckets.Find(b =>
            string.Equals(b.Window, "5h", StringComparison.OrdinalIgnoreCase) ||
            b.Id.Contains("5h", StringComparison.OrdinalIgnoreCase));
    }

    public sealed class QuotaSnapshot
    {
        public DateTimeOffset FetchedAt { get; set; } = DateTimeOffset.Now;
        public List<QuotaGroup> Groups { get; set; } = new List<QuotaGroup>();
        public string? Error { get; set; }

        public bool IsSuccess => string.IsNullOrEmpty(Error) && Groups.Count > 0;
    }

    public sealed class AppSettings
    {
        public string SelectedGroupName { get; set; } = "Gemini Models";
        public bool ShowUsedPercent { get; set; } = false; // false = remaining % (alles), true = used % (kasutatud)
        public bool DockToTaskbar { get; set; } = true;
        public bool ShowWidgets { get; set; } = true;
        public bool ClickThrough { get; set; } = false;
        public bool CompactMode { get; set; } = false;
        public int PollIntervalSeconds { get; set; } = 60;
        public double TopOffset { get; set; } = 10;
        public double IconGap { get; set; } = 8;
        public double CustomWeeklyLeft { get; set; } = 6;
        public double CustomWeeklyTop { get; set; } = 10;
        public double CustomFiveHourLeft { get; set; } = 6;
        public double CustomFiveHourTop { get; set; } = 54;
        public double Opacity { get; set; } = 1.0;

        public static string AppDataDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "antigravity-quota-tracker");

        private static string SettingsPath => Path.Combine(AppDataDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                    if (loaded != null)
                        return loaded;
                }
            }
            catch
            {
                // Fall back to defaults if settings file is unreadable.
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppDataDir);
                var json = JsonSerializer.Serialize(this, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(SettingsPath, json);
            }
            catch
            {
                // Best-effort persistence.
            }
        }
    }
}
