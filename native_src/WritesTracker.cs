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
        public long AgyReadBytes;
        public long SsdReadBytes;
        public long AgyReadOps;
    }

    public class WriteBucket
    {
        public long AgyBytes;
        public long SsdBytes;
        public long AgyOps;
        public long AgyReadBytes;
        public long SsdReadBytes;
        public long AgyReadOps;
        public List<WriteSeriesPoint> Series = new List<WriteSeriesPoint>();
    }

    public class WritesSnapshot
    {
        public long LiveSessionAgyBytes;
        public long LiveSessionAgyOps;
        public long LiveSessionAgyReadBytes;
        public long LiveSessionAgyReadOps;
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
            public long AgyReadBytes;
            public long AgyReadOps;
            public long SsdReadBytes;
        }

        private class ProcWater
        {
            public long WriteBytes;
            public long WriteOps;
            public long ReadBytes;
            public long ReadOps;
            public bool ReadSeeded;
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
        private long _allTimeBaseAgyReadBytes;
        private long _allTimeBaseAgyReadOps;
        private long _allTimeBaseSsdReadBytes;
        private double _lastSsdHostWritesGb = -1.0;
        private double _lastSsdHostReadsGb = -1.0;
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
                _allTimeBaseAgyReadBytes = ReadLong(root, "base_agy_read_bytes");
                _allTimeBaseAgyReadOps = ReadLong(root, "base_agy_read_ops");
                _allTimeBaseSsdReadBytes = ReadLong(root, "base_ssd_read_bytes");
                _lastSsdHostWritesGb = ReadDouble(root, "last_ssd_gb", -1.0);
                _lastSsdHostReadsGb = ReadDouble(root, "last_ssd_read_gb", -1.0);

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
                            SsdBytes = ReadLong(sd, "s"),
                            AgyReadBytes = ReadLong(sd, "ar"),
                            AgyReadOps = ReadLong(sd, "ro"),
                            SsdReadBytes = ReadLong(sd, "sr")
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
                        bool hasRead = pd.ContainsKey("rb");
                        _knownProcs[kv.Key] = new ProcWater
                        {
                            WriteBytes = ReadLong(pd, "b"),
                            WriteOps = ReadLong(pd, "o"),
                            ReadBytes = ReadLong(pd, "rb"),
                            ReadOps = ReadLong(pd, "ro"),
                            ReadSeeded = hasRead,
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
                        { "s", kv.Value.SsdBytes },
                        { "ar", kv.Value.AgyReadBytes },
                        { "ro", kv.Value.AgyReadOps },
                        { "sr", kv.Value.SsdReadBytes }
                    };
                }
                var procsOut = new Dictionary<string, object>();
                foreach (var kv in _knownProcs)
                {
                    procsOut[kv.Key] = new Dictionary<string, object>
                    {
                        { "b", kv.Value.WriteBytes },
                        { "o", kv.Value.WriteOps },
                        { "rb", kv.Value.ReadBytes },
                        { "ro", kv.Value.ReadOps },
                        { "t", kv.Value.LastSeenUnix }
                    };
                }
                var root = new Dictionary<string, object>
                {
                    { "base_agy_bytes", _allTimeBaseAgyBytes },
                    { "base_agy_ops", _allTimeBaseAgyOps },
                    { "base_ssd_bytes", _allTimeBaseSsdBytes },
                    { "base_agy_read_bytes", _allTimeBaseAgyReadBytes },
                    { "base_agy_read_ops", _allTimeBaseAgyReadOps },
                    { "base_ssd_read_bytes", _allTimeBaseSsdReadBytes },
                    { "last_ssd_gb", Math.Round(_lastSsdHostWritesGb, 3) },
                    { "last_ssd_read_gb", Math.Round(_lastSsdHostReadsGb, 3) },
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

        private void CreditSpan(long startUnix, long endUnix, long wBytes, long wOps, long rBytes, long rOps)
        {
            if (wBytes <= 0 && wOps <= 0 && rBytes <= 0 && rOps <= 0) return;
            long endSlot = endUnix / 1800L;
            long startSlot = startUnix > 0 ? (startUnix / 1800L) : endSlot;
            if (startSlot > endSlot) startSlot = endSlot;
            if (endSlot - startSlot > 47) startSlot = endSlot - 47;

            long count = (endSlot - startSlot) + 1;
            long perWb = wBytes / count, remWb = wBytes % count;
            long perWo = wOps / count, remWo = wOps % count;
            long perRb = rBytes / count, remRb = rBytes % count;
            long perRo = rOps / count, remRo = rOps % count;

            for (long s = startSlot; s <= endSlot; s++)
            {
                var r = GetOrCreateSlot(s);
                bool last = (s == endSlot);
                r.AgyBytes += perWb + (last ? remWb : 0);
                r.AgyOps += perWo + (last ? remWo : 0);
                r.AgyReadBytes += perRb + (last ? remRb : 0);
                r.AgyReadOps += perRo + (last ? remRo : 0);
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

                long liveWBytes = 0, liveWOps = 0;
                long liveRBytes = 0, liveROps = 0;
                int liveProcs = 0;

                // 1. Sample OS-level WriteTransferCount + ReadTransferCount of all Antigravity & Language Server processes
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
                                long rBytes = (long)Math.Min((ulong)long.MaxValue, io.ReadTransferCount);
                                long rOps = (long)Math.Min((ulong)long.MaxValue, io.ReadOperationCount);
                                liveWBytes += wBytes; liveWOps += wOps;
                                liveRBytes += rBytes; liveROps += rOps;
                                liveProcs++;

                                string key = p.Id.ToString(CultureInfo.InvariantCulture) + "_" + startTicks.ToString(CultureInfo.InvariantCulture);
                                ProcWater prev;
                                if (_knownProcs.TryGetValue(key, out prev))
                                {
                                    long dWb = wBytes - prev.WriteBytes;
                                    long dWo = wOps - prev.WriteOps;
                                    if (dWb > 0 || dWo > 0)
                                    {
                                        var r = GetOrCreateSlot(curSlotId);
                                        if (dWb > 0) r.AgyBytes += dWb;
                                        if (dWo > 0) r.AgyOps += dWo;
                                        _dirty = true;
                                    }
                                    if (!prev.ReadSeeded)
                                    {
                                        // Upgrade smoothly from pre-read history without double-counting writes
                                        CreditSpan(startUnix, nowUnix, 0, 0, rBytes, rOps);
                                        prev.ReadSeeded = true;
                                        _dirty = true;
                                    }
                                    else
                                    {
                                        long dRb = rBytes - prev.ReadBytes;
                                        long dRo = rOps - prev.ReadOps;
                                        if (dRb > 0 || dRo > 0)
                                        {
                                            var r = GetOrCreateSlot(curSlotId);
                                            if (dRb > 0) r.AgyReadBytes += dRb;
                                            if (dRo > 0) r.AgyReadOps += dRo;
                                            _dirty = true;
                                        }
                                    }
                                    prev.WriteBytes = wBytes;
                                    prev.WriteOps = wOps;
                                    prev.ReadBytes = rBytes;
                                    prev.ReadOps = rOps;
                                    prev.LastSeenUnix = nowUnix;
                                }
                                else
                                {
                                    CreditSpan(startUnix, nowUnix, wBytes, wOps, rBytes, rOps);
                                    _knownProcs[key] = new ProcWater
                                    {
                                        WriteBytes = wBytes,
                                        WriteOps = wOps,
                                        ReadBytes = rBytes,
                                        ReadOps = rOps,
                                        ReadSeeded = true,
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

                // 2. Track real NVMe hardware Host Writes & Host Reads deltas
                if (ssd != null && ssd.Available)
                {
                    if (ssd.HostWritesGb > 0)
                    {
                        if (_lastSsdHostWritesGb >= 0 && ssd.HostWritesGb > _lastSsdHostWritesGb)
                        {
                            double deltaGb = ssd.HostWritesGb - _lastSsdHostWritesGb;
                            if (deltaGb > 0 && deltaGb < 2048.0)
                            {
                                GetOrCreateSlot(curSlotId).SsdBytes += (long)(deltaGb * 1073741824.0);
                                _dirty = true;
                            }
                        }
                        if (_lastSsdHostWritesGb < 0 || ssd.HostWritesGb > _lastSsdHostWritesGb)
                        {
                            _lastSsdHostWritesGb = ssd.HostWritesGb;
                            _dirty = true;
                        }
                    }

                    if (ssd.HostReadsGb > 0)
                    {
                        if (_lastSsdHostReadsGb >= 0 && ssd.HostReadsGb > _lastSsdHostReadsGb)
                        {
                            double deltaGb = ssd.HostReadsGb - _lastSsdHostReadsGb;
                            if (deltaGb > 0 && deltaGb < 2048.0)
                            {
                                GetOrCreateSlot(curSlotId).SsdReadBytes += (long)(deltaGb * 1073741824.0);
                                _dirty = true;
                            }
                        }
                        if (_lastSsdHostReadsGb < 0 || ssd.HostReadsGb > _lastSsdHostReadsGb)
                        {
                            _lastSsdHostReadsGb = ssd.HostReadsGb;
                            _dirty = true;
                        }
                    }
                }

                // 3. Compact old slots (>15d) into all-time base & prune dead procs
                long cutoffSlot = (nowUnix - (15L * 86400L)) / 1800L;
                var oldSlots = _slots.Keys.Where(k => k < cutoffSlot).ToList();
                foreach (var sid in oldSlots)
                {
                    var r = _slots[sid];
                    _allTimeBaseAgyBytes += r.AgyBytes;
                    _allTimeBaseAgyOps += r.AgyOps;
                    _allTimeBaseSsdBytes += r.SsdBytes;
                    _allTimeBaseAgyReadBytes += r.AgyReadBytes;
                    _allTimeBaseAgyReadOps += r.AgyReadOps;
                    _allTimeBaseSsdReadBytes += r.SsdReadBytes;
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
                    SsdBytes = _allTimeBaseSsdBytes,
                    AgyReadBytes = _allTimeBaseAgyReadBytes,
                    AgyReadOps = _allTimeBaseAgyReadOps,
                    SsdReadBytes = _allTimeBaseSsdReadBytes
                };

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

                Action<WriteBucket, SlotRec> addSlot = (bk, sr) =>
                {
                    bk.AgyBytes += sr.AgyBytes;
                    bk.AgyOps += sr.AgyOps;
                    bk.SsdBytes += sr.SsdBytes;
                    bk.AgyReadBytes += sr.AgyReadBytes;
                    bk.AgyReadOps += sr.AgyReadOps;
                    bk.SsdReadBytes += sr.SsdReadBytes;
                };

                Action<WriteSeriesPoint, SlotRec> addPt = (pt, sr) =>
                {
                    pt.AgyBytes += sr.AgyBytes;
                    pt.SsdBytes += sr.SsdBytes;
                    pt.AgyOps += sr.AgyOps;
                    pt.AgyReadBytes += sr.AgyReadBytes;
                    pt.SsdReadBytes += sr.SsdReadBytes;
                    pt.AgyReadOps += sr.AgyReadOps;
                };

                foreach (var kv in _slots)
                {
                    long slotUnix = kv.Key * 1800L + 900L;
                    var r = kv.Value;

                    addSlot(bAll, r);

                    var localDt = UnixEpoch.AddSeconds(slotUnix).ToLocalTime();
                    string dk = localDt.ToString("yyyy-MM-dd");

                    WriteSeriesPoint p14;
                    if (s14Map.TryGetValue(dk, out p14)) addPt(p14, r);

                    if (slotUnix >= win7dStart)
                    {
                        addSlot(b7d, r);
                        WriteSeriesPoint p7;
                        if (s7Map.TryGetValue(dk, out p7)) addPt(p7, r);
                    }

                    if (slotUnix >= todayStartUnix)
                    {
                        addSlot(bToday, r);
                        int h = localDt.Hour;
                        if (h >= 0 && h < 24) addPt(bToday.Series[h], r);
                    }

                    if (slotUnix >= win5hStart)
                    {
                        addSlot(b5h, r);
                        int idx = (int)((slotUnix - win5hStart) / 1800L);
                        if (idx < 0) idx = 0; if (idx > 9) idx = 9;
                        addPt(b5h.Series[idx], r);
                    }
                }

                return new WritesSnapshot
                {
                    LiveSessionAgyBytes = liveWBytes,
                    LiveSessionAgyOps = liveWOps,
                    LiveSessionAgyReadBytes = liveRBytes,
                    LiveSessionAgyReadOps = liveROps,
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
