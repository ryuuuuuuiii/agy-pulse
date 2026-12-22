using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace AGYPulse
{
    public class WriteSeriesPoint
    {
        public string Label;
        public string DateText;
        public long AgyBytes;
        public long SsdBytes;
        public long AgyOps;
    }

    public class WriteBucket
    {
        public long AgyBytes;
        public long SsdBytes;
        public long AgyOps;
        public List<WriteSeriesPoint> Series = new List<WriteSeriesPoint>();
    }

    public class WritesSnapshot
    {
        public long LiveSessionAgyBytes;
        public long LiveSessionAgyOps;
        public int LiveAgyProcCount;
        public Dictionary<string, WriteBucket> Buckets = new Dictionary<string, WriteBucket>();
    }

    public class WritesTracker
    {
        private static readonly string HistoryPath = Path.Combine(ConfigStore.DataDir, "writes_history.json");
        private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly string[] DayNamesId = { "Min", "Sen", "Sel", "Rab", "Kam", "Jum", "Sab" };
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        private class SlotRec
        {
            public long AgyBytes;
            public long AgyOps;
            public long SsdBytes;
        }

        private class ProcWater
        {
            public long WriteBytes;
            public long WriteOps;
            public long LastSeenUnix;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
            public long ToFileTime() { return ((long)High << 32) | Low; }
        }

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessIoCounters(IntPtr hProcess, out IO_COUNTERS lpIoCounters);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(IntPtr hProcess, out FILETIME creation, out FILETIME exit, out FILETIME kernel, out FILETIME user);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private readonly object _lock = new object();
        private readonly Dictionary<long, SlotRec> _slots = new Dictionary<long, SlotRec>();
        private readonly Dictionary<string, ProcWater> _knownProcs = new Dictionary<string, ProcWater>();
        private long _allTimeBaseAgyBytes;
        private long _allTimeBaseAgyOps;
        private long _allTimeBaseSsdBytes;
        private double _lastSsdHostWritesGb = -1.0;
        private DateTime _lastSaveUtc = DateTime.MinValue;
        private bool _dirty;

        public WritesTracker()
        {
            LoadHistory();
        }

        private void LoadHistory()
        {
            try
            {
                if (!File.Exists(HistoryPath)) return;
                var raw = File.ReadAllText(HistoryPath, Encoding.UTF8);
                var root = Json.Deserialize<Dictionary<string, object>>(raw);
                if (root == null) return;

                _allTimeBaseAgyBytes = ReadLong(root, "base_agy_bytes");
                _allTimeBaseAgyOps = ReadLong(root, "base_agy_ops");
                _allTimeBaseSsdBytes = ReadLong(root, "base_ssd_bytes");
                _lastSsdHostWritesGb = ReadDouble(root, "last_ssd_gb", -1.0);

                object sObj;
                if (root.TryGetValue("slots", out sObj) && sObj is Dictionary<string, object>)
                {
                    foreach (var kv in (Dictionary<string, object>)sObj)
                    {
                        long slotId;
                        if (!long.TryParse(kv.Key, out slotId)) continue;
                        var sd = kv.Value as Dictionary<string, object>;
                        if (sd == null) continue;
                        _slots[slotId] = new SlotRec
                        {
                            AgyBytes = ReadLong(sd, "a"),
                            AgyOps = ReadLong(sd, "o"),
                            SsdBytes = ReadLong(sd, "s")
                        };
                    }
                }

                object pObj;
                if (root.TryGetValue("procs", out pObj) && pObj is Dictionary<string, object>)
                {
                    foreach (var kv in (Dictionary<string, object>)pObj)
                    {
                        var pd = kv.Value as Dictionary<string, object>;
                        if (pd == null) continue;
                        _knownProcs[kv.Key] = new ProcWater
                        {
                            WriteBytes = ReadLong(pd, "b"),
                            WriteOps = ReadLong(pd, "o"),
                            LastSeenUnix = ReadLong(pd, "t")
                        };
                    }
                }
            }
            catch { }
        }

        private void SaveHistory(bool force)
        {
            if (!_dirty) return;
            DateTime now = DateTime.UtcNow;
            if (!force && (now - _lastSaveUtc).TotalSeconds < 20.0) return;
            try
            {
                Directory.CreateDirectory(ConfigStore.DataDir);
                var slotsOut = new Dictionary<string, object>();
                foreach (var kv in _slots)
                {
                    slotsOut[kv.Key.ToString(CultureInfo.InvariantCulture)] = new Dictionary<string, object>
                    {
                        { "a", kv.Value.AgyBytes },
                        { "o", kv.Value.AgyOps },
                        { "s", kv.Value.SsdBytes }
                    };
                }
                var procsOut = new Dictionary<string, object>();
                foreach (var kv in _knownProcs)
                {
                    procsOut[kv.Key] = new Dictionary<string, object>
                    {
                        { "b", kv.Value.WriteBytes },
                        { "o", kv.Value.WriteOps },
                        { "t", kv.Value.LastSeenUnix }
                    };
                }
                var root = new Dictionary<string, object>
                {
                    { "base_agy_bytes", _allTimeBaseAgyBytes },
                    { "base_agy_ops", _allTimeBaseAgyOps },
                    { "base_ssd_bytes", _allTimeBaseSsdBytes },
                    { "last_ssd_gb", Math.Round(_lastSsdHostWritesGb, 3) },
                    { "slots", slotsOut },
                    { "procs", procsOut }
                };
                string tmp = HistoryPath + ".tmp";
                File.WriteAllText(tmp, Json.Serialize(root), Encoding.UTF8);
                if (File.Exists(HistoryPath)) File.Delete(HistoryPath);
                File.Move(tmp, HistoryPath);
                _dirty = false;
                _lastSaveUtc = now;
            }
            catch { }
        }

        private SlotRec GetOrCreateSlot(long slotId)
        {
            SlotRec rec;
            if (!_slots.TryGetValue(slotId, out rec))
            {
                rec = new SlotRec();
                _slots[slotId] = rec;
            }
            return rec;
        }

        private void CreditAgySpan(long startUnix, long endUnix, long bytes, long ops)
        {
            if (bytes <= 0 && ops <= 0) return;
            long endSlot = endUnix / 1800L;
            long startSlot = startUnix > 0 ? (startUnix / 1800L) : endSlot;
            if (startSlot > endSlot) startSlot = endSlot;
            // Cap proportional backfill for already-running processes to max 48 slots (24 hours)
            if (endSlot - startSlot > 47) startSlot = endSlot - 47;

            long count = (endSlot - startSlot) + 1;
            long perB = bytes / count;
            long remB = bytes % count;
            long perO = ops / count;
            long remO = ops % count;

            for (long s = startSlot; s <= endSlot; s++)
            {
                var r = GetOrCreateSlot(s);
                r.AgyBytes += perB + (s == endSlot ? remB : 0);
                r.AgyOps += perO + (s == endSlot ? remO : 0);
            }
            _dirty = true;
        }

        private static bool IsAgyProcessName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("antigravity", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("language_server", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public WritesSnapshot Sample(SsdSmartStat ssd)
        {
            lock (_lock)
            {
                DateTime nowUtc = DateTime.UtcNow;
                long nowUnix = (long)(nowUtc - UnixEpoch).TotalSeconds;
                long curSlotId = nowUnix / 1800L;

                long liveBytes = 0;
                long liveOps = 0;
                int liveProcs = 0;

                // 1. Sample OS-level WriteTransferCount of all running Antigravity & Language Server processes
                try
                {
                    var allProcs = Process.GetProcesses();
                    foreach (var p in allProcs)
                    {
                        try
                        {
                            if (!IsAgyProcessName(p.ProcessName)) continue;
                            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                            if (h == IntPtr.Zero) continue;
                            try
                            {
                                IO_COUNTERS io;
                                if (!GetProcessIoCounters(h, out io)) continue;

                                FILETIME ftCreate, ftExit, ftKernel, ftUser;
                                long startTicks = 0;
                                long startUnix = nowUnix;
                                if (GetProcessTimes(h, out ftCreate, out ftExit, out ftKernel, out ftUser))
                                {
                                    startTicks = ftCreate.ToFileTime();
                                    try
                                    {
                                        var dtUtc = DateTime.FromFileTimeUtc(startTicks);
                                        startUnix = (long)(dtUtc - UnixEpoch).TotalSeconds;
                                    }
                                    catch { startUnix = nowUnix; }
                                }

                                long wBytes = (long)Math.Min((ulong)long.MaxValue, io.WriteTransferCount);
                                long wOps = (long)Math.Min((ulong)long.MaxValue, io.WriteOperationCount);
                                liveBytes += wBytes;
                                liveOps += wOps;
                                liveProcs++;

                                string key = p.Id.ToString(CultureInfo.InvariantCulture) + "_" + startTicks.ToString(CultureInfo.InvariantCulture);
                                ProcWater prev;
                                if (_knownProcs.TryGetValue(key, out prev))
                                {
                                    long dBytes = wBytes - prev.WriteBytes;
                                    long dOps = wOps - prev.WriteOps;
                                    if (dBytes > 0 || dOps > 0)
                                    {
                                        var r = GetOrCreateSlot(curSlotId);
                                        if (dBytes > 0) r.AgyBytes += dBytes;
                                        if (dOps > 0) r.AgyOps += dOps;
                                        _dirty = true;
                                    }
                                    prev.WriteBytes = wBytes;
                                    prev.WriteOps = wOps;
                                    prev.LastSeenUnix = nowUnix;
                                }
                                else
                                {
                                    // Brand-new process seen for first time: backfill proportionally across its actual lifetime
                                    CreditAgySpan(startUnix, nowUnix, wBytes, wOps);
                                    _knownProcs[key] = new ProcWater
                                    {
                                        WriteBytes = wBytes,
                                        WriteOps = wOps,
                                        LastSeenUnix = nowUnix
                                    };
                                    _dirty = true;
                                }
                            }
                            finally
                            {
                                CloseHandle(h);
                            }
                        }
                        catch { }
                        finally
                        {
                            try { p.Dispose(); } catch { }
                        }
                    }
                }
                catch { }

                // 2. Track real NVMe hardware Host Writes delta
                if (ssd != null && ssd.Available && ssd.HostWritesGb > 0)
                {
                    if (_lastSsdHostWritesGb >= 0 && ssd.HostWritesGb > _lastSsdHostWritesGb)
                    {
                        double deltaGb = ssd.HostWritesGb - _lastSsdHostWritesGb;
                        if (deltaGb > 0 && deltaGb < 2048.0) // sanity bound
                        {
                            long dBytes = (long)(deltaGb * 1073741824.0);
                            GetOrCreateSlot(curSlotId).SsdBytes += dBytes;
                            _dirty = true;
                        }
                    }
                    if (_lastSsdHostWritesGb < 0 || ssd.HostWritesGb > _lastSsdHostWritesGb)
                    {
                        _lastSsdHostWritesGb = ssd.HostWritesGb;
                        _dirty = true;
                    }
                }

                // 3. Compact slots older than 15 days into all-time base & prune dead procs (>3 days)
                long cutoffSlot = (nowUnix - (15L * 86400L)) / 1800L;
                var oldSlots = _slots.Keys.Where(k => k < cutoffSlot).ToList();
                foreach (var sid in oldSlots)
                {
                    var r = _slots[sid];
                    _allTimeBaseAgyBytes += r.AgyBytes;
                    _allTimeBaseAgyOps += r.AgyOps;
                    _allTimeBaseSsdBytes += r.SsdBytes;
                    _slots.Remove(sid);
                    _dirty = true;
                }
                var deadProcs = _knownProcs.Where(kv => (nowUnix - kv.Value.LastSeenUnix) > 259200L).Select(kv => kv.Key).ToList();
                foreach (var pk in deadProcs) { _knownProcs.Remove(pk); _dirty = true; }

                SaveHistory(oldSlots.Count > 0);

                // 4. Build aggregated buckets for 5h, today, 7d, all
                DateTime nowLocal = DateTime.Now;
                DateTime todayLocalStart = nowLocal.Date;
                long todayStartUnix = (long)(todayLocalStart.ToUniversalTime() - UnixEpoch).TotalSeconds;
                long win5hStart = nowUnix - 18000L;
                long win7dStart = (long)(todayLocalStart.AddDays(-6).ToUniversalTime() - UnixEpoch).TotalSeconds;

                var b5h = new WriteBucket();
                var bToday = new WriteBucket();
                var b7d = new WriteBucket();
                var bAll = new WriteBucket
                {
                    AgyBytes = _allTimeBaseAgyBytes,
                    AgyOps = _allTimeBaseAgyOps,
                    SsdBytes = _allTimeBaseSsdBytes
                };

                // Series templates
                for (int i = 0; i < 10; i++)
                {
                    var dt = UnixEpoch.AddSeconds(win5hStart + (i + 1) * 1800L).ToLocalTime();
                    b5h.Series.Add(new WriteSeriesPoint { Label = dt.ToString("HH:mm") });
                }
                for (int h = 0; h < 24; h++)
                    bToday.Series.Add(new WriteSeriesPoint { Label = h.ToString("00") });

                var s7Map = new Dictionary<string, WriteSeriesPoint>();
                for (int off = 6; off >= 0; off--)
                {
                    var d = todayLocalStart.AddDays(-off);
                    string dk = d.ToString("yyyy-MM-dd");
                    var pt = new WriteSeriesPoint { Label = DayNamesId[(int)d.DayOfWeek], DateText = d.ToString("dd MMM") };
                    b7d.Series.Add(pt);
                    s7Map[dk] = pt;
                }

                var s14Map = new Dictionary<string, WriteSeriesPoint>();
                for (int off = 13; off >= 0; off--)
                {
                    var d = todayLocalStart.AddDays(-off);
                    string dk = d.ToString("yyyy-MM-dd");
                    var pt = new WriteSeriesPoint { Label = d.ToString("dd/MM"), DateText = d.ToString("dd MMM") };
                    bAll.Series.Add(pt);
                    s14Map[dk] = pt;
                }

                foreach (var kv in _slots)
                {
                    long slotUnix = kv.Key * 1800L + 900L; // midpoint of 30-min slot
                    var r = kv.Value;

                    bAll.AgyBytes += r.AgyBytes;
                    bAll.AgyOps += r.AgyOps;
                    bAll.SsdBytes += r.SsdBytes;

                    var localDt = UnixEpoch.AddSeconds(slotUnix).ToLocalTime();
                    string dk = localDt.ToString("yyyy-MM-dd");

                    WriteSeriesPoint p14;
                    if (s14Map.TryGetValue(dk, out p14))
                    {
                        p14.AgyBytes += r.AgyBytes;
                        p14.SsdBytes += r.SsdBytes;
                        p14.AgyOps += r.AgyOps;
                    }

                    if (slotUnix >= win7dStart)
                    {
                        b7d.AgyBytes += r.AgyBytes;
                        b7d.AgyOps += r.AgyOps;
                        b7d.SsdBytes += r.SsdBytes;
                        WriteSeriesPoint p7;
                        if (s7Map.TryGetValue(dk, out p7))
                        {
                            p7.AgyBytes += r.AgyBytes;
                            p7.SsdBytes += r.SsdBytes;
                            p7.AgyOps += r.AgyOps;
                        }
                    }

                    if (slotUnix >= todayStartUnix)
                    {
                        bToday.AgyBytes += r.AgyBytes;
                        bToday.AgyOps += r.AgyOps;
                        bToday.SsdBytes += r.SsdBytes;
                        int h = localDt.Hour;
                        if (h >= 0 && h < 24)
                        {
                            bToday.Series[h].AgyBytes += r.AgyBytes;
                            bToday.Series[h].SsdBytes += r.SsdBytes;
                            bToday.Series[h].AgyOps += r.AgyOps;
                        }
                    }

                    if (slotUnix >= win5hStart)
                    {
                        b5h.AgyBytes += r.AgyBytes;
                        b5h.AgyOps += r.AgyOps;
                        b5h.SsdBytes += r.SsdBytes;
                        int idx = (int)((slotUnix - win5hStart) / 1800L);
                        if (idx < 0) idx = 0; if (idx > 9) idx = 9;
                        b5h.Series[idx].AgyBytes += r.AgyBytes;
                        b5h.Series[idx].SsdBytes += r.SsdBytes;
                        b5h.Series[idx].AgyOps += r.AgyOps;
                    }
                }

                return new WritesSnapshot
                {
                    LiveSessionAgyBytes = liveBytes,
                    LiveSessionAgyOps = liveOps,
                    LiveAgyProcCount = liveProcs,
                    Buckets = new Dictionary<string, WriteBucket>
                    {
                        { "5h", b5h },
                        { "today", bToday },
                        { "7d", b7d },
                        { "all", bAll }
                    }
                };
            }
        }

        public void Flush()
        {
            lock (_lock) { SaveHistory(true); }
        }

        private static long ReadLong(Dictionary<string, object> d, string k)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { }
            }
            return 0;
        }

        private static double ReadDouble(Dictionary<string, object> d, string k, double def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }
    }
}
