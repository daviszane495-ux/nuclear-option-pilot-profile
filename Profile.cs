using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PilotProfile
{
    /// <summary>The local player's Steam avatar as a sprite. Steam may need a moment to send it.</summary>
    internal static class Avatar
    {
        static Sprite _sprite;
        static bool _failed;

        /// <summary>Returns the avatar, or null while it's loading or if Steam isn't available.</summary>
        public static Sprite Get()
        {
            if (_sprite != null || _failed) return _sprite;
            try
            {
                var id = Steamworks.SteamUser.GetSteamID();
                int handle = Steamworks.SteamFriends.GetLargeFriendAvatar(id);
                if (handle == -1) return null; // still downloading; ask again later
                if (handle == 0) { _failed = true; return null; }
                if (!Steamworks.SteamUtils.GetImageSize(handle, out uint w, out uint h) || w == 0 || h == 0) { _failed = true; return null; }
                var rgba = new byte[w * h * 4];
                if (!Steamworks.SteamUtils.GetImageRGBA(handle, rgba, rgba.Length)) { _failed = true; return null; }
                // Steam's rows run top-down; Unity textures run bottom-up.
                var flipped = new byte[rgba.Length];
                int row = (int)w * 4;
                for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * row, flipped, ((int)h - 1 - y) * row, row);
                var tex = new Texture2D((int)w, (int)h, TextureFormat.RGBA32, false);
                tex.LoadRawTextureData(flipped);
                tex.Apply();
                _sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Log($"Steam avatar unavailable: {e.Message}");
            }
            return _sprite;
        }
    }

    /// <summary>Stats a player can feature on their profile and stat card.</summary>
    internal static class Showcase
    {
        public static readonly List<(string key, string label, Func<Stats, string> value)> All = new List<(string, string, Func<Stats, string>)>
        {
            ("kills", "Kills", s => s.TotalKills.ToString("N0")),
            ("kd", "K/D", s => (s.deaths == 0 ? s.TotalKills : (float)s.TotalKills / s.deaths).ToString("0.00")),
            ("sorties", "Sorties", s => s.sorties.ToString("N0")),
            ("hours", "Flight time", s => $"{s.flightSeconds / 3600f:0.0} h"),
            ("distance", "Distance", s => $"{s.metersFlown / 1000f:N0} km"),
            ("topspeed", "Top speed", s => $"Mach {s.topSpeed / 340.3f:0.00}"),
            ("air", "Air kills", s => s.killsAircraft.ToString("N0")),
            ("ground", "Ground kills", s => s.killsVehicle.ToString("N0")),
            ("ships", "Ship kills", s => s.killsShip.ToString("N0")),
            ("nukes", "Nukes", s => s.nukes.ToString("N0")),
            ("longest", "Longest kill", s => $"{s.longestKillKm:0.0} km"),
            ("accuracy", "Accuracy", s =>
            {
                int f = 0, h = 0;
                foreach (var w in s.weapons) if (w.kind != "gun") { f += w.fired; h += w.hits; }
                return f == 0 ? "-" : $"{100f * h / f:0}%";
            }),
            ("bestsortie", "Best sortie", s => $"{Math.Max(s.bestSortieKills, s.currentSortie?.kills ?? 0)} kills"),
            ("streak", "Best streak", s => $"{s.bestSurvivalStreak} sorties"),
            ("carrier", "Carrier landings", s => s.carrierLandings.ToString("N0")),
            ("wins", "Missions won", s => (s.Peek("BDF").victories + s.Peek("PALA").victories).ToString("N0")),
            ("altitude", "Highest altitude", s => $"{s.maxAltitude / 1000f:0.0} km"),
        };

        public static readonly string[] Default = { "kills", "kd", "hours", "topspeed" };

        public static List<(string label, string value)> For(Stats s)
        {
            var keys = s.showcase.Count > 0 ? s.showcase : Default.ToList();
            return keys.Select(k => All.FirstOrDefault(x => x.key == k)).Where(x => x.key != null)
                .Select(x => (x.label, x.value(s))).ToList();
        }
    }

    /// <summary>Header banner colours.</summary>
    internal static class Banner
    {
        public static readonly (string key, string label, Color color)[] All =
        {
            ("auto", "Auto (your side)", Color.clear),
            ("bdf", "BDF blue", new Color(0.18f, 0.36f, 0.62f)),
            ("pala", "PALA red", new Color(0.62f, 0.15f, 0.16f)),
            ("gold", "Gold", new Color(0.62f, 0.48f, 0.12f)),
            ("green", "Green", new Color(0.24f, 0.42f, 0.22f)),
            ("navy", "Navy", new Color(0.12f, 0.2f, 0.34f)),
            ("black", "Black", new Color(0.08f, 0.08f, 0.09f)),
            ("grey", "Grey", new Color(0.32f, 0.32f, 0.33f)),
        };

        /// <summary>Reward banners, one per medal set (locked until the set is complete).</summary>
        public static System.Collections.Generic.IEnumerable<(string key, string label, Color color)> Sets()
        {
            foreach (var m in MedalSets.All) yield return (m.key, m.name, m.banner);
        }

        /// <summary>Banner colour; "auto" follows the side you've flown most hours for.</summary>
        public static Color For(Stats s)
        {
            var key = s.banner;
            if (key == "auto")
                key = s.Peek("BDF").flightSeconds >= s.Peek("PALA").flightSeconds ? "bdf" : "pala";
            foreach (var b in All) if (b.key == key) return b.color;
            foreach (var b in Sets()) if (b.key == key) return b.color;
            return All[1].color;
        }
    }

    /// <summary>Which ribbons/medals are on display: the player's picks, else the automatic best.</summary>
    internal static class Display
    {
        public const int MaxRibbons = 8, MaxMedals = 14;

        public static List<UnlockDef> Ribbons(Stats s)
        {
            var picked = s.displayedRibbons.Select(Unlocks.Get).Where(d => d != null && s.UnlockedTier(d.Id) > 0).ToList();
            if (picked.Count > 0) return picked;
            return Unlocks.All.Where(d => d.Kind == UnlockKind.Ribbon && s.UnlockedTier(d.Id) > 0)
                .OrderByDescending(d => s.UnlockedTier(d.Id)).Take(MaxRibbons).ToList();
        }

        public static List<UnlockDef> Medals(Stats s)
        {
            var picked = s.displayedMedals.Select(Unlocks.Get).Where(d => d != null && s.UnlockedTier(d.Id) > 0).ToList();
            if (picked.Count > 0) return picked;
            return Unlocks.All.Where(d => d.Kind == UnlockKind.Title && d.Id != "recruit" && s.UnlockedTier(d.Id) > 0)
                .OrderByDescending(Unlocks.MedalMetal)
                .ThenBy(d => s.unlocks.Find(u => u.id == d.Id)?.unlockedUtc ?? "").Take(MaxMedals).ToList();
        }

        /// <summary>Toggle a pick. Returns false if the list is full.</summary>
        public static bool Toggle(List<string> list, string id, int max)
        {
            if (list.Remove(id)) return true;
            if (list.Count >= max) return false;
            list.Add(id);
            return true;
        }
    }
}
