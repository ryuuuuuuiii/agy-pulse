using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AGYPulse
{
    public class ModelStat
    {
        public string Name;
        public long Tokens;
        public long Active;
        public int Turns;
        public string ColorHex;
        public double Share;
    }

    public class SeriesPoint
    {
        public string Label;
        public string DateText;
        public long Tokens;
        public int Turns;
    }

    public class UsageBucket
    {
        public long InputTokens;
        public long CacheTokens;
        public long OutputTokens;
        public long TotalTokens;
        public long ActiveTokens;
        public double CacheHitPct;
        public int Turns;
        public int UserPrompts;
        public int ToolCalls;
        public int FileEdits;
        public int FileReads;
        public int Conversations;
        public List<ModelStat> Models = new List<ModelStat>();
        public List<SeriesPoint> Series = new List<SeriesPoint>();
    }

    public class SessionItem
    {
        public string Id;
        public string Title;
        public string Workspace;
        public int Steps;
        public bool Running;
        public double ModifiedTs;
        public long TotalTokens;
        public string Model;
    }

    public class AgySnapshot
    {
        public bool Connected;
        public int TotalConversationsDb;
        public int TranscriptCount;
        public int ActiveAgents;
        public int StreakDays;
        public string ActiveModelLabel;
        public string ActiveModelColor;
        public long Window5hResetSec;
        public Dictionary<string, UsageBucket> Buckets = new Dictionary<string, UsageBucket>();
        public List<SessionItem> Sessions = new List<SessionItem>();
        public double ScanMs;
    }

    public class AgyTelemetryEngine
    {
        private static readonly string AgyRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini", "antigravity"
        );
        private static readonly string BrainDir = Path.Combine(AgyRoot, "brain");
        private static readonly string SummariesDb = Path.Combine(AgyRoot, "conversation_summaries.db");
        private static readonly string[] DayNamesId = { "Min", "Sen", "Sel", "Rab", "Kam", "Jum", "Sab" };
        private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private struct EventRec
        {
            public long Ts;
            public long InTok;
            public long CacheTok;
            public long OutTok;
            public int Tools;
            public int FileEdits;
            public int FileReads;
            public string RawModel;
        }

        private class CachedFile
        {
            public long MtimeTicks;
            public long Size;
            public List<EventRec> Events = new List<EventRec>();
            public List<long> UserTs = new List<long>();
            public long LastTs;
            public string LastModel = "";
            // Compact all-time rollup for old (>15 days) conversations so we never retain their event arrays in RAM
            public bool CompactedOld;
            public long OldInTok, OldCacheTok, OldOutTok;
            public int OldTurns, OldUserPrompts, OldToolCalls, OldFileEdits, OldFileReads;
            public Dictionary<string, Tuple<long, long, int, string>> OldModels;
            public HashSet<string> OldDays;
        }

        private readonly object _lock = new object();
        private readonly Dictionary<string, CachedFile> _cache = new Dictionary<string, CachedFile>(StringComparer.OrdinalIgnoreCase);
        private AgySnapshot _lastSnapshot;
        private DateTime _lastAggUtc = DateTime.MinValue;

        // Native Windows 11 built-in winsqlite3.dll (zero external DLL needed!)
        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int SQLITE_OPEN_READONLY = 0x00000001;
        private const int SQLITE_OPEN_URI = 0x00000040;

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr ppDb, int flags, IntPtr zVfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_busy_timeout(IntPtr db, int ms);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSql, int nByte, out IntPtr ppStmt, IntPtr pzTail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_column_int64(IntPtr stmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

        private static byte[] ToUtf8Z(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            var res = new byte[b.Length + 1];
            Buffer.BlockCopy(b, 0, res, 0, b.Length);
            return res;
        }

        private static string ColStr(IntPtr stmt, int col)
        {
            IntPtr p = sqlite3_column_text(stmt, col);
            if (p == IntPtr.Zero) return "";
            int len = 0;
            while (Marshal.ReadByte(p, len) != 0) len++;
            if (len == 0) return "";
            var buf = new byte[len];
            Marshal.Copy(p, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private static void NormalizeModel(string raw, out string family, out string pretty, out string color)
        {
            if (string.IsNullOrEmpty(raw) || raw == "unknown" || raw.StartsWith("MODEL_PLACEHOLDER", StringComparison.OrdinalIgnoreCase))
            {
                family = "Antigravity Core";
                pretty = "Antigravity Core";
                color = "#64748B";
                return;
            }
            string low = raw.ToLowerInvariant();
            family = raw;
            color = "#60A5FA";
            if (low.Contains("gemini-4-neon")) { family = "Gemini 4 Neon"; color = "#38BDF8"; }
            else if (low.Contains("gemini-4-hydrogen")) { family = "Gemini 4 Hydrogen"; color = "#34D399"; }
            else if (low.Contains("gemini-4-carbon")) { family = "Gemini 4 Carbon"; color = "#A78BFA"; }
            else if (low.Contains("gemini-3.8-flash")) { family = "Gemini 3.8 Flash"; color = "#FBBF24"; }
            else if (low.Contains("gemini-flash")) { family = "Gemini Flash"; color = "#FBBF24"; }
            else if (low.Contains("gemini-helium")) { family = "Gemini Helium"; color = "#818CF8"; }
            else if (low.Contains("orchestrator")) { family = "Orchestrator"; color = "#F472B6"; }
            else if (low.Contains("claude-sonnet")) { family = "Claude Sonnet"; color = "#FB923C"; }
            else if (low.Contains("claude-opus")) { family = "Claude Opus"; color = "#F43F5E"; }

            string tier = "";
            if (low.EndsWith("xhigh")) tier = "XHigh";
            else if (low.EndsWith("tiered-high") || low.EndsWith("high")) tier = "High";
            else if (low.EndsWith("medium")) tier = "Medium";
            else if (low.EndsWith("low")) tier = "Low";
            else if (low.EndsWith("thinking")) tier = "Thinking";

            pretty = string.IsNullOrEmpty(tier) ? family : (family + " · " + tier);
        }

        // Ultra-fast allocation-free field extractors for JSONL lines
        private static long ExtractLongField(string line, string keyToken)
        {
            int idx = line.IndexOf(keyToken, StringComparison.Ordinal);
            if (idx < 0) return 0;
            int p = idx + keyToken.Length;
            int len = line.Length;
            while (p < len && (line[p] == ' ' || line[p] == ':' || line[p] == '"')) p++;
            long val = 0;
            while (p < len)
            {
                char c = line[p];
                if (c >= '0' && c <= '9') { val = val * 10 + (c - '0'); p++; }
                else break;
            }
            return val;
        }

        private static string ExtractStringField(string line, string keyToken)
        {
            int idx = line.IndexOf(keyToken, StringComparison.Ordinal);
            if (idx < 0) return "";
            int p = idx + keyToken.Length;
            int len = line.Length;
            while (p < len && (line[p] == ' ' || line[p] == ':')) p++;
            if (p >= len || line[p] != '"') return "";
            p++;
            int start = p;
            while (p < len && line[p] != '"')
            {
                if (line[p] == '\\' && p + 1 < len) p += 2;
                else p++;
            }
            return p > start ? line.Substring(start, p - start) : "";
        }

        private static int CountToolCalls(string line)
        {
            int idx = line.IndexOf("\"tool_calls\"", StringComparison.Ordinal);
            if (idx < 0) return 0;
            int open = line.IndexOf('[', idx);
            if (open < 0) return 0;
            int count = 0;
            int pos = open;
            while ((pos = line.IndexOf("\"name\"", pos + 1, StringComparison.Ordinal)) >= 0)
            {
                count++;
                if (count > 64) break;
            }
            return count;
        }

        private static int CountFileEdits(string line)
        {
            int idx = line.IndexOf("\"tool_calls\"", StringComparison.Ordinal);
            if (idx < 0) return 0;
            int open = line.IndexOf('[', idx);
            if (open < 0) return 0;
            int edits = 0;
            foreach (var tok in new[] { "\"write_file\"", "\"edit_file\"", "\"write_to_file\"", "\"replace_file_content\"", "\"multi_replace_file_content\"" })
            {
                int pos = open;
                while ((pos = line.IndexOf(tok, pos + 1, StringComparison.Ordinal)) >= 0)
                {
                    edits++;
                    if (edits > 64) return edits;
                }
            }
            return edits;
        }

        private static int CountFileReads(string line)
        {
            int idx = line.IndexOf("\"tool_calls\"", StringComparison.Ordinal);
            if (idx < 0) return 0;
            int open = line.IndexOf('[', idx);
            if (open < 0) return 0;
            int reads = 0;
            foreach (var tok in new[] { "\"read_file\"", "\"view_file\"", "\"view_file_outline\"", "\"grep_search\"", "\"find_by_name\"", "\"list_dir\"" })
            {
                int pos = open;
                while ((pos = line.IndexOf(tok, pos + 1, StringComparison.Ordinal)) >= 0)
                {
                    reads++;
                    if (reads > 64) return reads;
                }
            }
            return reads;
        }

        private static long ParseIsoUnix(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return 0;
            DateTimeOffset dto;
            if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dto))
                return (long)(dto.UtcDateTime - UnixEpoch).TotalSeconds;
            return 0;
        }

        private static CachedFile ParseTranscript(string path, long mtimeTicks, long size)
        {
            var cf = new CachedFile { MtimeTicks = mtimeTicks, Size = size };
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8, true, 16384))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.Length < 10 || line[0] != '{') continue;
                    bool hasTok = line.IndexOf("\"input_tokens\"", StringComparison.Ordinal) >= 0
                               || line.IndexOf("\"output_tokens\"", StringComparison.Ordinal) >= 0;
                    bool isUser = line.IndexOf("\"USER_INPUT\"", StringComparison.Ordinal) >= 0;
                    if (!hasTok && !isUser) continue;

                    long ts = ParseIsoUnix(ExtractStringField(line, "\"created_at\""));
                    if (ts > cf.LastTs) cf.LastTs = ts;

                    if (isUser)
                    {
                        cf.UserTs.Add(ts);
                    }
                    if (hasTok)
                    {
                        string rawM = ExtractStringField(line, "\"model\"");
                        if (!string.IsNullOrEmpty(rawM))
                        {
                            rawM = string.Intern(rawM);
                            if (!rawM.StartsWith("MODEL_PLACEHOLDER", StringComparison.OrdinalIgnoreCase))
                                cf.LastModel = rawM;
                        }

                        cf.Events.Add(new EventRec
                        {
                            Ts = ts,
                            InTok = ExtractLongField(line, "\"input_tokens\""),
                            CacheTok = ExtractLongField(line, "\"cache_read_tokens\""),
                            OutTok = ExtractLongField(line, "\"output_tokens\""),
                            Tools = CountToolCalls(line),
                            FileEdits = CountFileEdits(line),
                            FileReads = CountFileReads(line),
                            RawModel = rawM
                        });
                    }
                }
            }
            // Compact transcripts older than 15 days into tiny summary struct to keep RAM tiny
            DateTime cutoff15d = DateTime.UtcNow.AddDays(-15);
            long cutoffUnix = (long)(cutoff15d - UnixEpoch).TotalSeconds;
            if (cf.LastTs > 0 && cf.LastTs < cutoffUnix)
            {
                cf.CompactedOld = true;
                cf.OldUserPrompts = cf.UserTs.Count;
                cf.OldModels = new Dictionary<string, Tuple<long, long, int, string>>();
                cf.OldDays = new HashSet<string>();
                foreach (var ev in cf.Events)
                {
                    cf.OldInTok += ev.InTok;
                    cf.OldCacheTok += ev.CacheTok;
                    cf.OldOutTok += ev.OutTok;
                    cf.OldTurns++;
                    cf.OldToolCalls += ev.Tools;
                    cf.OldFileEdits += ev.FileEdits;
                    cf.OldFileReads += ev.FileReads;
                    if (ev.Ts > 0)
                        cf.OldDays.Add(UnixEpoch.AddSeconds(ev.Ts).ToLocalTime().ToString("yyyy-MM-dd"));
                    string fam, pr, col;
                    NormalizeModel(ev.RawModel, out fam, out pr, out col);
                    Tuple<long, long, int, string> cur;
                    long tot = ev.InTok + ev.CacheTok + ev.OutTok;
                    long act = ev.InTok + ev.OutTok;
                    if (cf.OldModels.TryGetValue(fam, out cur))
                        cf.OldModels[fam] = Tuple.Create(cur.Item1 + tot, cur.Item2 + act, cur.Item3 + 1, cur.Item4);
                    else
                        cf.OldModels[fam] = Tuple.Create(tot, act, 1, col);
                }
                cf.Events.Clear();
                cf.Events.TrimExcess();
                cf.UserTs.Clear();
                cf.UserTs.TrimExcess();
            }
            return cf;
        }

        private static string ExtractWorkspaceName(string wsJson)
        {
            if (string.IsNullOrEmpty(wsJson)) return "Global";
            int q1 = wsJson.IndexOf('"');
            if (q1 < 0) return "Global";
            int q2 = wsJson.IndexOf('"', q1 + 1);
            if (q2 <= q1) return "Global";
            string uri = Uri.UnescapeDataString(wsJson.Substring(q1 + 1, q2 - q1 - 1));
            uri = uri.Replace("file:///", "").Replace("file://", "").TrimEnd('/', '\\');
            int slash = uri.LastIndexOfAny(new[] { '/', '\\' });
            return slash >= 0 && slash + 1 < uri.Length ? uri.Substring(slash + 1) : uri;
        }

        private class DbSummaryResult
        {
            public int TotalCount;
            public int RunningCount;
            public List<SessionItem> Recent = new List<SessionItem>();
        }

        private static DbSummaryResult ReadSummariesDb()
        {
            var res = new DbSummaryResult();
            if (!File.Exists(SummariesDb)) return res;

            IntPtr db = IntPtr.Zero;
            try
            {
                string uriPath = "file:///" + SummariesDb.Replace("\\", "/") + "?mode=ro";
                if (sqlite3_open_v2(ToUtf8Z(uriPath), out db, SQLITE_OPEN_READONLY | SQLITE_OPEN_URI, IntPtr.Zero) != SQLITE_OK)
                    return res;

                sqlite3_busy_timeout(db, 800);

                // Total count
                IntPtr stmt;
                if (sqlite3_prepare_v2(db, ToUtf8Z("SELECT COUNT(*) FROM conversation_summaries"), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                {
                    if (sqlite3_step(stmt) == SQLITE_ROW) res.TotalCount = (int)sqlite3_column_int64(stmt, 0);
                    sqlite3_finalize(stmt);
                }

                // Recent 12 sessions
                string sql = "SELECT conversation_id, title, preview, step_count, last_modified_time, workspace_uris, status, not_fully_idle " +
                             "FROM conversation_summaries ORDER BY last_modified_time DESC LIMIT 12";
                if (sqlite3_prepare_v2(db, ToUtf8Z(sql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                {
                    while (sqlite3_step(stmt) == SQLITE_ROW)
                    {
                        string cid = ColStr(stmt, 0);
                        string title = ColStr(stmt, 1).Trim();
                        string preview = ColStr(stmt, 2).Trim();
                        int steps = (int)sqlite3_column_int64(stmt, 3);
                        string modStr = ColStr(stmt, 4).Replace(" ", "T");
                        string wsUris = ColStr(stmt, 5);
                        string status = ColStr(stmt, 6);
                        long notIdle = sqlite3_column_int64(stmt, 7);

                        bool isRun = (status.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0) || (notIdle != 0);
                        if (isRun) res.RunningCount++;

                        string clean = !string.IsNullOrEmpty(title) ? title : (!string.IsNullOrEmpty(preview) ? preview : "Untitled Session");
                        clean = string.Join(" ", clean.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
                        if (clean.Length > 52) clean = clean.Substring(0, 49) + "...";

                        res.Recent.Add(new SessionItem
                        {
                            Id = cid,
                            Title = clean,
                            Workspace = ExtractWorkspaceName(wsUris),
                            Steps = steps,
                            Running = isRun,
                            ModifiedTs = ParseIsoUnix(modStr)
                        });
                    }
                    sqlite3_finalize(stmt);
                }
            }
            catch { }
            finally
            {
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
            return res;
        }

        private class ModelAcc { public long Tokens; public long Active; public int Turns; public string Color; }
        private class BucketAcc
        {
            public long InTok, CacheTok, OutTok, TotalTok, ActiveTok;
            public int Turns, UserPrompts, ToolCalls, FileEdits, FileReads;
            public HashSet<string> Convos = new HashSet<string>();
            public Dictionary<string, ModelAcc> Models = new Dictionary<string, ModelAcc>();
        }

        public AgySnapshot Collect(bool forceRescan)
        {
            lock (_lock)
            {
                var sw = Stopwatch.StartNew();
                bool changed = forceRescan;
                if (forceRescan) _cache.Clear();

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var recentlyActive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                DateTime nowUtc = DateTime.UtcNow;

                if (Directory.Exists(BrainDir))
                {
                    foreach (var dir in Directory.EnumerateDirectories(BrainDir))
                    {
                        string tPath = Path.Combine(dir, ".system_generated", "logs", "transcript.jsonl");
                        if (!File.Exists(tPath)) continue;
                        string cid = Path.GetFileName(dir);
                        seen.Add(cid);

                        try
                        {
                            var fi = new FileInfo(tPath);
                            if ((nowUtc - fi.LastWriteTimeUtc).TotalSeconds <= 75.0)
                                recentlyActive.Add(cid);

                            CachedFile cached;
                            if (_cache.TryGetValue(cid, out cached) && cached.MtimeTicks == fi.LastWriteTimeUtc.Ticks && cached.Size == fi.Length)
                                continue;

                            _cache[cid] = ParseTranscript(tPath, fi.LastWriteTimeUtc.Ticks, fi.Length);
                            changed = true;
                        }
                        catch { }
                    }
                }

                // Prune removed transcripts
                var stale = _cache.Keys.Where(k => !seen.Contains(k)).ToList();
                foreach (var k in stale) { _cache.Remove(k); changed = true; }

                var db = ReadSummariesDb();

                // Fast path (<1ms CPU!) when no transcript file changed within 30s
                if (!changed && _lastSnapshot != null && (nowUtc - _lastAggUtc).TotalSeconds < 30.0)
                {
                    _lastSnapshot.TotalConversationsDb = db.TotalCount;
                    _lastSnapshot.ActiveAgents = Math.Max(db.RunningCount, recentlyActive.Count);
                    _lastSnapshot.ScanMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                    return _lastSnapshot;
                }

                long nowUnix = (long)(nowUtc - UnixEpoch).TotalSeconds;
                DateTime nowLocal = DateTime.Now;
                DateTime todayLocalStart = nowLocal.Date;
                long todayStartUnix = (long)(todayLocalStart.ToUniversalTime() - UnixEpoch).TotalSeconds;
                long win5hStart = nowUnix - 18000L;
                long win7dStart = (long)(todayLocalStart.AddDays(-6).ToUniversalTime() - UnixEpoch).TotalSeconds;

                var accs = new Dictionary<string, BucketAcc>
                {
                    { "5h", new BucketAcc() },
                    { "today", new BucketAcc() },
                    { "7d", new BucketAcc() },
                    { "all", new BucketAcc() }
                };

                var series5h = new List<SeriesPoint>();
                for (int i = 0; i < 10; i++)
                {
                    var dt = UnixEpoch.AddSeconds(win5hStart + (i + 1) * 1800).ToLocalTime();
                    series5h.Add(new SeriesPoint { Label = dt.ToString("HH:mm") });
                }

                var seriesToday = new List<SeriesPoint>();
                for (int h = 0; h < 24; h++)
                    seriesToday.Add(new SeriesPoint { Label = h.ToString("00") });

                var series7d = new List<SeriesPoint>();
                var s7Map = new Dictionary<string, SeriesPoint>();
                for (int off = 6; off >= 0; off--)
                {
                    var d = todayLocalStart.AddDays(-off);
                    string dk = d.ToString("yyyy-MM-dd");
                    var sp = new SeriesPoint { Label = DayNamesId[(int)d.DayOfWeek], DateText = d.ToString("dd MMM") };
                    series7d.Add(sp);
                    s7Map[dk] = sp;
                }

                var dailyAll = new Dictionary<string, SeriesPoint>();
                var activeDays = new HashSet<string>();

                long latestModelTs = 0;
                string latestModelRaw = "";
                long oldest5hTs = long.MaxValue;
                var convTotals = new Dictionary<string, Tuple<long, string>>(StringComparer.OrdinalIgnoreCase);

                foreach (var kv in _cache)
                {
                    string cid = kv.Key;
                    var cf = kv.Value;
                    long cTot = 0;

                    if (!string.IsNullOrEmpty(cf.LastModel) && cf.LastTs >= latestModelTs)
                    {
                        latestModelTs = cf.LastTs;
                        latestModelRaw = cf.LastModel;
                    }

                    if (cf.CompactedOld)
                    {
                        var ball = accs["all"];
                        long oldTot = cf.OldInTok + cf.OldCacheTok + cf.OldOutTok;
                        long oldAct = cf.OldInTok + cf.OldOutTok;
                        cTot = oldTot;
                        ball.InTok += cf.OldInTok;
                        ball.CacheTok += cf.OldCacheTok;
                        ball.OutTok += cf.OldOutTok;
                        ball.TotalTok += oldTot;
                        ball.ActiveTok += oldAct;
                        ball.Turns += cf.OldTurns;
                        ball.UserPrompts += cf.OldUserPrompts;
                        ball.ToolCalls += cf.OldToolCalls;
                        ball.FileEdits += cf.OldFileEdits;
                        ball.FileReads += cf.OldFileReads;
                        if (cf.OldTurns > 0) ball.Convos.Add(cid);
                        if (cf.OldDays != null)
                        {
                            foreach (var d in cf.OldDays) activeDays.Add(d);
                        }
                        if (cf.OldModels != null)
                        {
                            foreach (var mk in cf.OldModels)
                            {
                                ModelAcc ma;
                                if (!ball.Models.TryGetValue(mk.Key, out ma))
                                {
                                    ma = new ModelAcc { Color = mk.Value.Item4 };
                                    ball.Models[mk.Key] = ma;
                                }
                                ma.Tokens += mk.Value.Item1;
                                ma.Active += mk.Value.Item2;
                                ma.Turns += mk.Value.Item3;
                            }
                        }
                        string lmFam0, lmPretty0, lmCol0;
                        NormalizeModel(cf.LastModel, out lmFam0, out lmPretty0, out lmCol0);
                        convTotals[cid] = Tuple.Create(cTot, string.IsNullOrEmpty(cf.LastModel) ? "" : lmFam0);
                        continue;
                    }

                    foreach (long uts in cf.UserTs)
                    {
                        accs["all"].UserPrompts++;
                        if (uts >= win7dStart) accs["7d"].UserPrompts++;
                        if (uts >= todayStartUnix) accs["today"].UserPrompts++;
                        if (uts >= win5hStart) accs["5h"].UserPrompts++;
                    }

                    foreach (var ev in cf.Events)
                    {
                        long tot = ev.InTok + ev.CacheTok + ev.OutTok;
                        long act = ev.InTok + ev.OutTok;
                        cTot += tot;

                        if (!string.IsNullOrEmpty(ev.RawModel) && ev.Ts >= latestModelTs && !ev.RawModel.StartsWith("MODEL_PLACEHOLDER", StringComparison.OrdinalIgnoreCase))
                        {
                            latestModelTs = ev.Ts;
                            latestModelRaw = ev.RawModel;
                        }

                        string fam, prettyM, col;
                        NormalizeModel(ev.RawModel, out fam, out prettyM, out col);

                        Action<string> addTo = (bn) =>
                        {
                            var b = accs[bn];
                            b.InTok += ev.InTok;
                            b.CacheTok += ev.CacheTok;
                            b.OutTok += ev.OutTok;
                            b.TotalTok += tot;
                            b.ActiveTok += act;
                            b.Turns++;
                            b.ToolCalls += ev.Tools;
                            b.FileEdits += ev.FileEdits;
                            b.FileReads += ev.FileReads;
                            b.Convos.Add(cid);
                            ModelAcc ma;
                            if (!b.Models.TryGetValue(fam, out ma)) { ma = new ModelAcc { Color = col }; b.Models[fam] = ma; }
                            ma.Tokens += tot;
                            ma.Active += act;
                            ma.Turns++;
                        };

                        addTo("all");

                        if (ev.Ts > 0)
                        {
                            var evLocal = UnixEpoch.AddSeconds(ev.Ts).ToLocalTime();
                            string dk = evLocal.ToString("yyyy-MM-dd");
                            activeDays.Add(dk);

                            SeriesPoint da;
                            if (!dailyAll.TryGetValue(dk, out da))
                            {
                                da = new SeriesPoint { Label = evLocal.ToString("dd/MM"), DateText = evLocal.ToString("dd MMM") };
                                dailyAll[dk] = da;
                            }
                            da.Tokens += tot;
                            da.Turns++;

                            if (ev.Ts >= win7dStart)
                            {
                                addTo("7d");
                                SeriesPoint s7;
                                if (s7Map.TryGetValue(dk, out s7)) { s7.Tokens += tot; s7.Turns++; }
                            }
                            if (ev.Ts >= todayStartUnix)
                            {
                                addTo("today");
                                int hIdx = evLocal.Hour;
                                if (hIdx >= 0 && hIdx < 24) { seriesToday[hIdx].Tokens += tot; seriesToday[hIdx].Turns++; }
                            }
                            if (ev.Ts >= win5hStart)
                            {
                                addTo("5h");
                                if (ev.Ts < oldest5hTs) oldest5hTs = ev.Ts;
                                int bIdx = (int)((ev.Ts - win5hStart) / 1800L);
                                if (bIdx < 0) bIdx = 0; if (bIdx > 9) bIdx = 9;
                                series5h[bIdx].Tokens += tot;
                                series5h[bIdx].Turns++;
                            }
                        }
                    }

                    string lmFam, lmPretty, lmCol;
                    NormalizeModel(cf.LastModel, out lmFam, out lmPretty, out lmCol);
                    convTotals[cid] = Tuple.Create(cTot, string.IsNullOrEmpty(cf.LastModel) ? "" : lmFam);
                }

                // Streak calculation
                int streak = 0;
                DateTime curDay = todayLocalStart;
                if (!activeDays.Contains(curDay.ToString("yyyy-MM-dd"))) curDay = curDay.AddDays(-1);
                while (activeDays.Contains(curDay.ToString("yyyy-MM-dd")))
                {
                    streak++;
                    curDay = curDay.AddDays(-1);
                }

                // 14-day series for All
                var seriesAll = new List<SeriesPoint>();
                for (int off = 13; off >= 0; off--)
                {
                    var d = todayLocalStart.AddDays(-off);
                    string dk = d.ToString("yyyy-MM-dd");
                    SeriesPoint da;
                    if (dailyAll.TryGetValue(dk, out da)) seriesAll.Add(da);
                    else seriesAll.Add(new SeriesPoint { Label = d.ToString("dd/MM"), DateText = d.ToString("dd MMM") });
                }

                var chartMap = new Dictionary<string, List<SeriesPoint>>
                {
                    { "5h", series5h }, { "today", seriesToday }, { "7d", series7d }, { "all", seriesAll }
                };

                var snap = new AgySnapshot
                {
                    Connected = Directory.Exists(BrainDir),
                    TotalConversationsDb = db.TotalCount,
                    TranscriptCount = seen.Count,
                    ActiveAgents = Math.Max(db.RunningCount, recentlyActive.Count),
                    StreakDays = streak,
                    Window5hResetSec = oldest5hTs < long.MaxValue ? Math.Max(0L, (oldest5hTs + 18000L) - nowUnix) : 0L
                };

                string amFam, amPretty, amCol;
                NormalizeModel(latestModelRaw, out amFam, out amPretty, out amCol);
                snap.ActiveModelLabel = amPretty;
                snap.ActiveModelColor = amCol;

                foreach (var kv in accs)
                {
                    var a = kv.Value;
                    long denom = a.InTok + a.CacheTok;
                    double cachePct = denom > 0 ? Math.Round(((double)a.CacheTok / denom) * 100.0, 1) : 0.0;
                    var models = a.Models
                        .Select(m => new ModelStat
                        {
                            Name = m.Key,
                            Tokens = m.Value.Tokens,
                            Active = m.Value.Active,
                            Turns = m.Value.Turns,
                            ColorHex = m.Value.Color,
                            Share = a.TotalTok > 0 ? Math.Round(((double)m.Value.Tokens / a.TotalTok) * 100.0, 1) : 0.0
                        })
                        .OrderByDescending(m => m.Tokens)
                        .Take(4)
                        .ToList();

                    snap.Buckets[kv.Key] = new UsageBucket
                    {
                        InputTokens = a.InTok,
                        CacheTokens = a.CacheTok,
                        OutputTokens = a.OutTok,
                        TotalTokens = a.TotalTok,
                        ActiveTokens = a.ActiveTok,
                        CacheHitPct = cachePct,
                        Turns = a.Turns,
                        UserPrompts = a.UserPrompts,
                        ToolCalls = a.ToolCalls,
                        FileEdits = a.FileEdits,
                        FileReads = a.FileReads,
                        Conversations = a.Convos.Count,
                        Models = models,
                        Series = chartMap[kv.Key]
                    };
                }

                // Merge DB sessions with transcript tokens & live flag
                foreach (var s in db.Recent.Take(9))
                {
                    Tuple<long, string> ct;
                    if (convTotals.TryGetValue(s.Id, out ct))
                    {
                        s.TotalTokens = ct.Item1;
                        s.Model = ct.Item2;
                    }
                    if (recentlyActive.Contains(s.Id)) s.Running = true;
                    snap.Sessions.Add(s);
                }

                snap.ScanMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                _lastSnapshot = snap;
                _lastAggUtc = nowUtc;
                return snap;
            }
        }
    }
}
