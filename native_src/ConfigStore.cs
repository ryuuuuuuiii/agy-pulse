using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace AGYPulse
{
    public class AppConfig
    {
        public double? X { get; set; }
        public double? Y { get; set; }
        public string LayerMode { get; set; }
        public string Hotkey { get; set; }
        public bool AutoDismiss { get; set; }
        public bool Compact { get; set; }
        public string Theme { get; set; }
        public double GlassOpacity { get; set; }
        public bool BlurEnabled { get; set; }
        public int RefreshSec { get; set; }
        public long DailyTokenGoal { get; set; }
        public string Timeframe { get; set; }
        public string MetricMode { get; set; }
        public string ActiveTab { get; set; }
        public string QuickNote { get; set; }
        public string DisplayName { get; set; }

        public AppConfig()
        {
            LayerMode = "overlay";
            Hotkey = "win+j";
            AutoDismiss = true;
            Compact = false;
            Theme = "cosmic";
            GlassOpacity = 0.50;
            BlurEnabled = true;
            RefreshSec = 4;
            DailyTokenGoal = 100000000L;
            Timeframe = "today";
            MetricMode = "tokens";
            ActiveTab = "overview";
            QuickNote = "";
            string winUser = Environment.UserName;
            DisplayName = string.IsNullOrWhiteSpace(winUser) ? "User" : winUser;
        }
    }

    public class ThemePalette
    {
        public string Id;
        public string Label;
        public Color Accent1;
        public Color Accent2;
        public Color Accent3;
        public Color Aurora1;
        public Color Aurora2;
        public Color Rim;
    }

    public static class ConfigStore
    {
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        public static readonly string DataDir = Path.Combine(AppDir, "data");
        public static readonly string AssetsDir = Path.Combine(AppDir, "assets");
        public static readonly string ConfigPath = Path.Combine(DataDir, "config.json");
        public static readonly string IconPath = Path.Combine(AssetsDir, "agy_pulse.ico");

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        public static readonly Dictionary<string, ThemePalette> Themes = new Dictionary<string, ThemePalette>(StringComparer.OrdinalIgnoreCase)
        {
            {
                "cosmic", new ThemePalette
                {
                    Id = "cosmic", Label = "Cosmic",
                    Accent1 = ColorFromHex("#38BDF8"), Accent2 = ColorFromHex("#818CF8"), Accent3 = ColorFromHex("#34D399"),
                    Aurora1 = Color.FromArgb(64, 56, 189, 248), Aurora2 = Color.FromArgb(56, 129, 140, 248),
                    Rim = Color.FromArgb(72, 186, 226, 255)
                }
            },
            {
                "violet", new ThemePalette
                {
                    Id = "violet", Label = "Violet",
                    Accent1 = ColorFromHex("#C084FC"), Accent2 = ColorFromHex("#F472B6"), Accent3 = ColorFromHex("#38BDF8"),
                    Aurora1 = Color.FromArgb(68, 192, 132, 252), Aurora2 = Color.FromArgb(56, 244, 114, 182),
                    Rim = Color.FromArgb(74, 216, 180, 254)
                }
            },
            {
                "emerald", new ThemePalette
                {
                    Id = "emerald", Label = "Emerald",
                    Accent1 = ColorFromHex("#34D399"), Accent2 = ColorFromHex("#22D3EE"), Accent3 = ColorFromHex("#A7F3D0"),
                    Aurora1 = Color.FromArgb(64, 52, 211, 153), Aurora2 = Color.FromArgb(52, 34, 211, 238),
                    Rim = Color.FromArgb(72, 110, 231, 183)
                }
            },
            {
                "sakura", new ThemePalette
                {
                    Id = "sakura", Label = "Sakura",
                    Accent1 = ColorFromHex("#FB7185"), Accent2 = ColorFromHex("#FBBF24"), Accent3 = ColorFromHex("#C084FC"),
                    Aurora1 = Color.FromArgb(66, 251, 113, 133), Aurora2 = Color.FromArgb(50, 251, 191, 36),
                    Rim = Color.FromArgb(72, 253, 164, 175)
                }
            }
        };

        public static ThemePalette GetTheme(string id)
        {
            ThemePalette p;
            if (!string.IsNullOrEmpty(id) && Themes.TryGetValue(id, out p)) return p;
            return Themes["cosmic"];
        }

        public static Color ColorFromHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return Colors.White;
            hex = hex.TrimStart('#');
            if (hex.Length == 6)
            {
                byte r = byte.Parse(hex.Substring(0, 2), NumberStyles.HexNumber);
                byte g = byte.Parse(hex.Substring(2, 2), NumberStyles.HexNumber);
                byte b = byte.Parse(hex.Substring(4, 2), NumberStyles.HexNumber);
                return Color.FromRgb(r, g, b);
            }
            if (hex.Length == 8)
            {
                byte a = byte.Parse(hex.Substring(0, 2), NumberStyles.HexNumber);
                byte r = byte.Parse(hex.Substring(2, 2), NumberStyles.HexNumber);
                byte g = byte.Parse(hex.Substring(4, 2), NumberStyles.HexNumber);
                byte b = byte.Parse(hex.Substring(6, 2), NumberStyles.HexNumber);
                return Color.FromArgb(a, r, g, b);
            }
            return Colors.White;
        }

        public static AppConfig Load()
        {
            Directory.CreateDirectory(DataDir);
            var cfg = new AppConfig();
            if (!File.Exists(ConfigPath)) return cfg;
            try
            {
                var raw = File.ReadAllText(ConfigPath, Encoding.UTF8);
                var dict = Json.Deserialize<Dictionary<string, object>>(raw);
                if (dict == null) return cfg;

                cfg.X = GetDoubleNull(dict, "x");
                cfg.Y = GetDoubleNull(dict, "y");
                cfg.LayerMode = GetStr(dict, "layer_mode", cfg.LayerMode);
                if (cfg.LayerMode != "overlay" && cfg.LayerMode != "desktop" && cfg.LayerMode != "top")
                    cfg.LayerMode = "overlay";
                cfg.Hotkey = GetStr(dict, "hotkey", cfg.Hotkey);
                cfg.AutoDismiss = GetBool(dict, "auto_dismiss", cfg.AutoDismiss);
                cfg.Compact = GetBool(dict, "compact", cfg.Compact);
                cfg.Theme = GetStr(dict, "theme", cfg.Theme);
                cfg.GlassOpacity = Math.Max(0.22, Math.Min(0.88, GetDouble(dict, "glass_opacity", cfg.GlassOpacity)));
                cfg.BlurEnabled = GetBool(dict, "blur_enabled", cfg.BlurEnabled);
                cfg.RefreshSec = Math.Max(2, Math.Min(30, GetInt(dict, "refresh_sec", cfg.RefreshSec)));
                cfg.DailyTokenGoal = Math.Max(1000000L, GetLong(dict, "daily_token_goal", cfg.DailyTokenGoal));
                cfg.Timeframe = GetStr(dict, "timeframe", cfg.Timeframe);
                cfg.MetricMode = GetStr(dict, "metric_mode", cfg.MetricMode);
                if (cfg.MetricMode != "tokens" && cfg.MetricMode != "writes" && cfg.MetricMode != "reads") cfg.MetricMode = "tokens";
                cfg.ActiveTab = GetStr(dict, "active_tab", cfg.ActiveTab);
                cfg.QuickNote = GetStr(dict, "quick_note", cfg.QuickNote);
                cfg.DisplayName = GetStr(dict, "display_name", cfg.DisplayName);
                if (string.IsNullOrWhiteSpace(cfg.DisplayName))
                    cfg.DisplayName = string.IsNullOrWhiteSpace(Environment.UserName) ? "User" : Environment.UserName;
            }
            catch { }
            return cfg;
        }

        public static void Save(AppConfig cfg)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                var dict = new Dictionary<string, object>
                {
                    { "x", cfg.X },
                    { "y", cfg.Y },
                    { "layer_mode", cfg.LayerMode },
                    { "hotkey", cfg.Hotkey },
                    { "auto_dismiss", cfg.AutoDismiss },
                    { "compact", cfg.Compact },
                    { "theme", cfg.Theme },
                    { "glass_opacity", Math.Round(cfg.GlassOpacity, 2) },
                    { "blur_enabled", cfg.BlurEnabled },
                    { "refresh_sec", cfg.RefreshSec },
                    { "daily_token_goal", cfg.DailyTokenGoal },
                    { "timeframe", cfg.Timeframe },
                    { "metric_mode", cfg.MetricMode ?? "tokens" },
                    { "active_tab", cfg.ActiveTab },
                    { "quick_note", cfg.QuickNote ?? "" },
                    { "display_name", cfg.DisplayName ?? Environment.UserName }
                };
                var tmp = ConfigPath + ".tmp";
                File.WriteAllText(tmp, Json.Serialize(dict), Encoding.UTF8);
                if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
                File.Move(tmp, ConfigPath);
            }
            catch { }
        }

        private static string GetStr(Dictionary<string, object> d, string k, string def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null) return v.ToString();
            return def;
        }

        private static bool GetBool(Dictionary<string, object> d, string k, bool def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                bool b;
                if (bool.TryParse(v.ToString(), out b)) return b;
            }
            return def;
        }

        private static int GetInt(Dictionary<string, object> d, string k, int def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        private static long GetLong(Dictionary<string, object> d, string k, long def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        private static double GetDouble(Dictionary<string, object> d, string k, double def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        private static double? GetDoubleNull(Dictionary<string, object> d, string k)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { }
            }
            return null;
        }

        public static string FmtTokens(long v)
        {
            if (v >= 1000000000L) return (v / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + "B";
            if (v >= 100000000L) return (v / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + "M";
            if (v >= 1000000L) return (v / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + "M";
            if (v >= 100000L) return (v / 1e3).ToString("0", CultureInfo.InvariantCulture) + "K";
            if (v >= 1000L) return (v / 1e3).ToString("0.0", CultureInfo.InvariantCulture) + "K";
            return v.ToString(CultureInfo.InvariantCulture);
        }

        public static string FmtBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            const double KB = 1024.0;
            const double MB = KB * 1024.0;
            const double GB = MB * 1024.0;
            const double TB = GB * 1024.0;
            if (bytes >= TB) return (bytes / TB).ToString("0.00", CultureInfo.InvariantCulture) + " TB";
            if (bytes >= GB * 100) return (bytes / GB).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= GB) return (bytes / GB).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= MB * 100) return (bytes / MB).ToString("0", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= MB) return (bytes / MB).ToString("0.1", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= KB) return (bytes / KB).ToString("0", CultureInfo.InvariantCulture) + " KB";
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        public static string FmtInt(long v)
        {
            return v.ToString("#,##0", CultureInfo.InvariantCulture).Replace(",", ".");
        }

        public static string FmtDuration(long sec)
        {
            if (sec < 0) sec = 0;
            long d = sec / 86400;
            long h = (sec % 86400) / 3600;
            long m = (sec % 3600) / 60;
            if (d > 0) return string.Format("{0}h {1}j", d, h);
            if (h > 0) return string.Format("{0}j {1}m", h, m);
            return string.Format("{0}m", m);
        }

        public static string FmtRelTime(double unixTs)
        {
            if (unixTs <= 0) return "";
            double now = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            long diff = Math.Max(0L, (long)(now - unixTs));
            if (diff < 60) return "baru saja";
            if (diff < 3600) return string.Format("{0}m lalu", diff / 60);
            if (diff < 86400) return string.Format("{0}j lalu", diff / 3600);
            return string.Format("{0}h lalu", diff / 86400);
        }
    }
}
