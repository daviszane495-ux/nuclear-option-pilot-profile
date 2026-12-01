using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PilotProfile
{
    /// <summary>Seasons are calendar quarters; finishing all 3 monthly events in one counts towards Full Season.</summary>
    internal static class Seasons
    {
        public static string Of(string yyyyMM)
        {
            if (yyyyMM == null || yyyyMM.Length < 7 || !int.TryParse(yyyyMM.Substring(0, 4), out int y) || !int.TryParse(yyyyMM.Substring(5, 2), out int m) || m < 1 || m > 12)
                return "";
            return $"{y}-Q{(m - 1) / 3 + 1}";
        }

        static IEnumerable<string> Months(Stats s) => s.eventBadges.Select(b => b.Split('|')[0]).Distinct();

        public static int Full(Stats s) => Months(s).GroupBy(Of).Count(g => g.Key != "" && g.Count() >= 3);

        public static int ThisSeasonDone(Stats s, out string label)
        {
            var now = DateTime.Now;
            string key = Of(now.ToString("yyyy-MM"));
            int q = (now.Month - 1) / 3;
            label = $"{new[] { "Jan to Mar", "Apr to Jun", "Jul to Sep", "Oct to Dec" }[q]} {now.Year}";
            return Months(s).Count(m => Of(m) == key);
        }
    }

    /// <summary>Daily backups, restore points and profile export / import (CUSTOMISE > Settings).</summary>
    internal static class ProfileFiles
    {
        static string Root => Path.Combine(BepInEx.Paths.ConfigPath, "PilotProfile");
        public static string BackupDir => Path.Combine(Root, "backups");
        public static string ExportDir => Path.Combine(Root, "exports");
        static string RestorePointDir => Path.Combine(Root, "restore-points");

        public sealed class Entry
        {
            public string file, label, detail;
            public bool ok;
        }

        /// <summary>Daily backups (newest first) and exported profiles, with a one-line summary of each.</summary>
        public static List<Entry> List(string dir, int max)
        {
            var list = new List<Entry>();
            if (!Directory.Exists(dir)) return list;
            foreach (var f in Directory.GetFiles(dir, "*.json").OrderByDescending(f => File.GetLastWriteTime(f)).Take(max))
                list.Add(Describe(f));
            return list;
        }

        static Entry Describe(string f)
        {
            var e = new Entry { file = f, label = Path.GetFileNameWithoutExtension(f) };
            try
            {
                var t = File.ReadAllText(f).Trim('\0', ' ', '\r', '\n', '\t', '﻿');
                if (!t.StartsWith("{")) { e.detail = "damaged, can't be loaded"; return e; }
                var j = JObject.Parse(t);
                int kills = ((int?)j["killsAircraft"] ?? 0) + ((int?)j["killsVehicle"] ?? 0) + ((int?)j["killsBuilding"] ?? 0) + ((int?)j["killsShip"] ?? 0);
                e.detail = $"{(int?)j["sorties"] ?? 0} sorties   ·   {kills} kills   ·   {((float?)j["flightSeconds"] ?? 0f) / 3600f:0.0} h   ·   Saved {File.GetLastWriteTime(f):d MMM HH:mm}";
                e.ok = true;
            }
            catch { e.detail = "damaged, can't be loaded"; }
            return e;
        }

        /// <summary>Your current profile as one file in PilotProfile/exports. Returns the path.</summary>
        public static string Export()
        {
            Plugin.Instance.SaveNow();
            Directory.CreateDirectory(ExportDir);
            var file = Path.Combine(ExportDir, $"profile-{DateTime.Now:yyyy-MM-dd-HHmm}.json");
            File.Copy(Plugin.Instance.StatsPath, file, true);
            return file;
        }

        /// <summary>
        /// Load a backup or exported profile in place of the current one. The current profile is kept
        /// first in PilotProfile/restore-points, so a restore can always be undone.
        /// </summary>
        public static bool Restore(string file, out string message)
        {
            var e = Describe(file);
            if (!e.ok) { message = "That file is damaged and can't be loaded."; return false; }
            var p = Plugin.Instance;
            p.SaveNow();
            Directory.CreateDirectory(RestorePointDir);
            var keep = Path.Combine(RestorePointDir, $"before-restore-{DateTime.Now:yyyy-MM-dd-HHmmss}.json");
            File.Copy(p.StatsPath, keep, true);
            foreach (var old in Directory.GetFiles(RestorePointDir, "*.json").OrderByDescending(f => f).Skip(5)) File.Delete(old);
            File.Copy(file, p.StatsPath, true);
            p.ReloadStats();
            message = $"Loaded {Path.GetFileName(file)}. Your previous profile was kept in restore-points.";
            return true;
        }

        public static string RestorePoints => RestorePointDir;
    }

    /// <summary>Where stat cards go (your Downloads folder) and copying a PNG to the Windows clipboard.</summary>
    internal static class CardOutput
    {
        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid id,
            uint flags, IntPtr token, out IntPtr path);

        public static string Downloads()
        {
            try
            {
                if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0)
                {
                    var s = System.Runtime.InteropServices.Marshal.PtrToStringUni(p);
                    System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p);
                    if (!string.IsNullOrEmpty(s) && Directory.Exists(s)) return s;
                }
            }
            catch { /* not Windows, or the shell call failed */ }
            var home = Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            var d = Path.Combine(home, "Downloads");
            return Directory.Exists(d) ? d : Path.Combine(BepInEx.Paths.ConfigPath, "PilotProfile", "cards");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr owner);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool CloseClipboard();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EmptyClipboard();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr mem);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr mem);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr mem);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr mem);
        const uint CF_DIB = 8, GMEM_MOVEABLE = 2;

        /// <summary>Copies a PNG to the clipboard with the Windows clipboard API (as a bitmap and as PNG).</summary>
        public static bool CopyImage(string file)
        {
            try
            {
                byte[] png = File.ReadAllBytes(file);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(png)) { UnityEngine.Object.Destroy(tex); return false; }
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels32(); // bottom row first, which is what a bottom-up DIB wants
                UnityEngine.Object.Destroy(tex);

                var dib = new byte[40 + w * h * 4];
                void I32(int at, int v) { dib[at] = (byte)v; dib[at + 1] = (byte)(v >> 8); dib[at + 2] = (byte)(v >> 16); dib[at + 3] = (byte)(v >> 24); }
                I32(0, 40); I32(4, w); I32(8, h);
                dib[12] = 1; dib[14] = 32; // planes, bits per pixel; compression BI_RGB = 0
                I32(20, w * h * 4);
                for (int i = 0, o = 40; i < px.Length; i++, o += 4)
                {
                    dib[o] = px[i].b; dib[o + 1] = px[i].g; dib[o + 2] = px[i].r; dib[o + 3] = 255;
                }

                if (!OpenClipboard(IntPtr.Zero)) return false;
                try
                {
                    EmptyClipboard();
                    bool ok = Put(CF_DIB, dib);
                    uint pngFormat = RegisterClipboardFormat("PNG");
                    if (pngFormat != 0) Put(pngFormat, png); // keeps full quality in apps that read PNG (Discord, browsers)
                    return ok;
                }
                finally { CloseClipboard(); }
            }
            catch (Exception e) { Plugin.Log($"Couldn't copy the image to the clipboard: {e.Message}"); return false; }
        }

        static bool Put(uint format, byte[] data)
        {
            IntPtr mem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)data.Length);
            if (mem == IntPtr.Zero) return false;
            IntPtr p = GlobalLock(mem);
            if (p == IntPtr.Zero) { GlobalFree(mem); return false; }
            System.Runtime.InteropServices.Marshal.Copy(data, 0, p, data.Length);
            GlobalUnlock(mem);
            if (SetClipboardData(format, mem) == IntPtr.Zero) { GlobalFree(mem); return false; }
            return true; // the clipboard owns the memory now
        }
    }

    /// <summary>"Last week" totals from the per-day stats, shown once on your first flight of a new week.</summary>
    internal static class WeeklyRecap
    {
        public sealed class Week
        {
            public string key;
            public int kills, deaths, sorties, flownDays;
            public float hours, km;
            public SortieRecord best;
        }

        static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

        public static Week LastWeek(Stats s) => WeekOf(s, 1);
        public static Week ThisWeek(Stats s) => WeekOf(s, 0);

        /// <summary>Totals for a week: 0 = this week so far, 1 = last week.</summary>
        public static Week WeekOf(Stats s, int weeksAgo)
        {
            var start = Monday(DateTime.Now).AddDays(-7 * weeksAgo);
            var end = start.AddDays(7);
            var w = new Week { key = Challenges.WeekKey(start) };
            foreach (var d in s.days)
            {
                if (!DateTime.TryParseExact(d.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                if (day < start || day >= end) continue;
                w.kills += d.kills; w.deaths += d.deaths; w.sorties += d.sorties;
                w.hours += d.seconds / 3600f; w.km += d.meters / 1000f;
                if (d.sorties > 0 || d.seconds > 60f) w.flownDays++;
            }
            foreach (var r in s.recentSorties)
            {
                if (r.freeFlight || !DateTime.TryParse(r.endedUtc, null, DateTimeStyles.RoundtripKind, out var t)) continue;
                var local = t.ToLocalTime();
                if (local < start || local >= end) continue;
                if (w.best == null || r.kills > w.best.kills || (r.kills == w.best.kills && r.seconds > w.best.seconds)) w.best = r;
            }
            return w;
        }

        public static string Line(Week w, int daysSoFar = 7) =>
            $"{w.sorties} sorties   ·   {w.kills} kills   ·   {w.deaths} deaths   ·   {w.hours:0.0} h   ·   {w.km:N0} km   ·   flew on {w.flownDays} of {daysSoFar} days";

        /// <summary>Days of this week so far, today included (Monday = 1).</summary>
        public static int DaysSoFar => ((int)DateTime.Now.DayOfWeek + 6) % 7 + 1;

        /// <summary>Called when a sortie starts. Shows the recap once per week, if you flew last week.</summary>
        public static void MaybeShow(Stats s)
        {
            string thisWeek = Challenges.WeekKey(DateTime.Now);
            if (s.lastRecapWeek == thisWeek) return;
            s.lastRecapWeek = thisWeek;
            var w = LastWeek(s);
            if (w.sorties == 0 && w.hours < 0.05f) return;
            string best = w.best != null && w.best.kills > 0 ? $"\nBest sortie: {w.best.kills} kills in the {w.best.aircraft}" : "";
            Plugin.Instance.ShowMessage($"Last week: {w.sorties} sorties · {w.kills} kills · {w.hours:0.0} h{best}");
        }
    }

    /// <summary>Small rank insignia: sleeve stripes that grow with rank, and a star at the top rank.</summary>
    internal static class RankBadge
    {
        public static void Draw(Transform parent, int index, int count, float w = 40f, float h = 24f)
        {
            string style = Plugin.Instance.RankStyle.Value;
            Color bg, stripe;
            switch (style)
            {
                case "RN": bg = new Color(0.08f, 0.12f, 0.24f, 1f); stripe = new Color(0.86f, 0.70f, 0.30f); break;
                case "Custom": bg = new Color(0.16f, 0.16f, 0.17f, 1f); stripe = UIKit.Amber; break;
                default: bg = new Color(0.20f, 0.26f, 0.36f, 1f); stripe = new Color(0.62f, 0.74f, 0.88f); break;
            }
            var box = UIKit.Box(parent, "RankBadge", bg);
            UIKit.Size(box.gameObject, w, h);
            box.raycastTarget = false;
            bool top = index >= count - 1;
            // 1 to 4 stripes, spread evenly over the ladder; thick stripe on top for senior ranks.
            int stripes = count <= 1 ? 1 : 1 + (int)Math.Round(index * 3f / (count - 1));
            if (top)
            {
                var star = UIKit.Label(box.transform, "★", (int)(h * 0.8f), stripe, TextAnchor.MiddleCenter);
                UIKit.Stretch(star.rectTransform);
                return;
            }
            float gap = 2f, thick = 3f;
            float total = stripes * thick + (stripes - 1) * gap;
            float y0 = (h - total) / 2f;
            for (int i = 0; i < stripes; i++)
            {
                var bar = UIKit.Box(box.transform, "Stripe", stripe);
                bar.raycastTarget = false;
                var rt = bar.rectTransform;
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                float y = y0 + i * (thick + gap);
                rt.offsetMin = new Vector2(5f, y);
                rt.offsetMax = new Vector2(-5f, y + (i == stripes - 1 && index >= count * 0.6f ? thick + 1f : thick));
            }
        }

        /// <summary>Progress to the next rank, 0..1 (1 at the top rank).</summary>
        public static float Progress(Stats s, out string text)
        {
            var ranks = Unlocks.Ranks;
            int r = Unlocks.RankIndex(s), pts = Unlocks.RankPoints(s);
            if (r + 1 >= ranks.Length) { text = "Top rank"; return 1f; }
            int from = ranks[r].points, to = ranks[r + 1].points;
            text = $"{pts - from} / {to - from} to {ranks[r + 1].name}";
            return Mathf.Clamp01((pts - from) / (float)Math.Max(1, to - from));
        }
    }
}
