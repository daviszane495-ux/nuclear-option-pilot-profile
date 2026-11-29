using System;
using System.Collections.Generic;
using System.Globalization;

namespace PilotProfile
{
    /// <summary>One weekly challenge template: a career counter and easy/normal/hard targets.</summary>
    public sealed class ChallengeDef
    {
        public string Id, Text, Unit = "";   // Text has {0} for the target
        public float[] Targets;               // easy, normal, hard
        public Func<Stats, float> Metric;
    }

    /// <summary>
    /// Three challenges per ISO week (local time), picked deterministically from the week key.
    /// Progress = career counter now - counter when the week started.
    /// </summary>
    public static class Challenges
    {
        static float Kind(Stats s, string k) { int n = 0; foreach (var w in s.weapons) if (w.kind == k) n += w.kills; return n; }

        public static readonly List<ChallengeDef> All = new List<ChallengeDef>
        {
            new ChallengeDef { Id = "air", Text = "Shoot down {0} aircraft", Targets = new[] { 5f, 15f, 35f }, Metric = s => s.killsAircraft },
            new ChallengeDef { Id = "ground", Text = "Destroy {0} ground vehicles", Targets = new[] { 10f, 30f, 75f }, Metric = s => s.killsVehicle },
            new ChallengeDef { Id = "ships", Text = "Sink {0} ships", Targets = new[] { 2f, 5f, 12f }, Metric = s => s.killsShip },
            new ChallengeDef { Id = "missile", Text = "Get {0} missile kills", Targets = new[] { 10f, 25f, 60f }, Metric = s => Kind(s, "missile") },
            new ChallengeDef { Id = "gun", Text = "Get {0} gun kills", Targets = new[] { 3f, 8f, 20f }, Metric = s => Kind(s, "gun") },
            new ChallengeDef { Id = "bomb", Text = "Get {0} bomb kills", Targets = new[] { 5f, 15f, 40f }, Metric = s => Kind(s, "bomb") },
            new ChallengeDef { Id = "km", Text = "Fly {0} km", Unit = "km", Targets = new[] { 500f, 1500f, 4000f }, Metric = s => s.metersFlown / 1000f },
            new ChallengeDef { Id = "hours", Text = "Spend {0} hours in the air", Unit = "h", Targets = new[] { 1f, 3f, 8f }, Metric = s => s.flightSeconds / 3600f },
            new ChallengeDef { Id = "survive", Text = "Survive {0} sorties", Targets = new[] { 5f, 12f, 25f }, Metric = s => s.sortiesSurvived },
            new ChallengeDef { Id = "carrier", Text = "Make {0} carrier landings", Targets = new[] { 2f, 5f, 12f }, Metric = s => s.carrierLandings },
            new ChallengeDef { Id = "night", Text = "Get {0} kills at night", Targets = new[] { 3f, 10f, 25f }, Metric = s => s.killsNight },
            new ChallengeDef { Id = "low", Text = "Fly {0} minutes below 30 m", Unit = "min", Targets = new[] { 3f, 10f, 25f }, Metric = s => s.lowSeconds / 60f },
            new ChallengeDef { Id = "tanks", Text = "Destroy {0} tanks", Targets = new[] { 5f, 15f, 40f }, Metric = s => s.killsTank },
            new ChallengeDef { Id = "aa", Text = "Destroy {0} air defence units", Targets = new[] { 4f, 12f, 30f }, Metric = s => s.killsAirDefence },
            new ChallengeDef { Id = "helis", Text = "Shoot down {0} helicopters", Targets = new[] { 2f, 6f, 15f }, Metric = s => s.killsHelicopter },
            new ChallengeDef { Id = "bombers", Text = "Shoot down {0} bombers", Targets = new[] { 1f, 4f, 10f }, Metric = s => s.killsBomber },
            new ChallengeDef { Id = "nukekills", Text = "Destroy {0} units with nukes", Targets = new[] { 5f, 20f, 50f }, Metric = s => s.nukeKills },
            new ChallengeDef { Id = "longkill", Text = "Get {0} kills from 20 km or more", Targets = new[] { 2f, 6f, 15f }, Metric = s => s.longKills },
            new ChallengeDef { Id = "multi", Text = "Get {0} double kills (2 kills within 8 s)", Targets = new[] { 2f, 5f, 12f }, Metric = s => s.multiKills },
            new ChallengeDef { Id = "bigsortie", Text = "Fly {0} sorties with 3+ kills", Targets = new[] { 1f, 3f, 7f }, Metric = s => s.bigSorties },
            new ChallengeDef { Id = "clean", Text = "Return from {0} sorties without a scratch", Targets = new[] { 3f, 8f, 15f }, Metric = s => s.cleanReturns },
            new ChallengeDef { Id = "supersonic", Text = "Fly {0} minutes above Mach 1.2", Unit = "min", Targets = new[] { 2f, 6f, 15f }, Metric = s => s.supersonicSeconds / 60f },
            new ChallengeDef { Id = "wins", Text = "Win {0} missions", Targets = new[] { 2f, 5f, 10f }, Metric = s => s.Peek("BDF").victories + s.Peek("PALA").victories },
        };

        public static readonly string[] Difficulty = { "Easy", "Normal", "Hard" };

        public static ChallengeDef Get(string id) => All.Find(d => d.Id == id);

        public static string WeekKey(DateTime local)
        {
            var cal = CultureInfo.InvariantCulture.Calendar;
            // ISO-8601 week: the Thursday of this week decides the year.
            var thursday = local.Date.AddDays(3 - ((int)local.DayOfWeek + 6) % 7);
            int week = cal.GetWeekOfYear(thursday, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
            return $"{thursday.Year}-W{week:00}";
        }

        /// <summary>Time until next Monday 00:00 local.</summary>
        public static TimeSpan TimeLeft()
        {
            var now = DateTime.Now;
            int days = (8 - (int)now.DayOfWeek) % 7;
            if (days == 0) days = 7;
            return now.Date.AddDays(days) - now;
        }

        static uint Fnv(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h;
        }

        /// <summary>Time until local midnight.</summary>
        public static TimeSpan DayLeft() => DateTime.Now.Date.AddDays(1) - DateTime.Now;

        static void UpdateDaily(Stats s, List<string> news)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (s.dailyDate != today || s.daily == null)
            {
                s.dailyDate = today;
                uint h = Fnv("day " + today);
                // Never one of this week's types, nor yesterday's.
                var pool = All.FindAll(x => !s.challenges.Exists(w => w.id == x.Id) && x.Id != s.daily?.id);
                if (pool.Count == 0) pool = All;
                var d = pool[(int)(h % (uint)pool.Count)];
                s.daily = new ChallengeState { id = d.Id, target = d.Targets[0], baseline = d.Metric(s) };
            }
            var c = s.daily;
            if (c.done || Progress(s, c) < c.target) return;
            c.done = true;
            s.dailyDone++;
            string yesterday = DateTime.Now.Date.AddDays(-1).ToString("yyyy-MM-dd");
            s.dailyStreak = s.lastDailyDone == yesterday ? s.dailyStreak + 1 : 1;
            if (s.dailyStreak > s.bestDailyStreak) s.bestDailyStreak = s.dailyStreak;
            s.lastDailyDone = today;
            news.Add($"Daily challenge complete\n{Describe(c)}  ·  streak {s.dailyStreak} day{(s.dailyStreak == 1 ? "" : "s")}");
            s.AddHistory($"Daily challenge: {Describe(c)}");
        }

        public static float Progress(Stats s, ChallengeState c)
        {
            var d = Get(c.id);
            return d == null ? 0f : Math.Max(0f, d.Metric(s) - c.baseline);
        }

        public static string Describe(ChallengeState c)
        {
            var d = Get(c.id);
            return d == null ? c.id : string.Format(d.Text, c.target.ToString("0.#"));
        }

        /// <summary>Start a new week/day if needed, mark completions. Returns toast texts.</summary>
        public static List<string> Update(Stats s)
        {
            var news = new List<string>();
            string week = WeekKey(DateTime.Now);
            if (s.challengeWeek != week || s.challenges.Count == 0)
            {
                s.challengeWeek = week;
                s.challenges.Clear();
                var pool = new List<ChallengeDef>(All);
                uint h = Fnv(week);
                for (int slot = 0; slot < 3 && pool.Count > 0; slot++)
                {
                    int i = (int)(h % (uint)pool.Count);
                    h = h * 1103515245 + 12345;
                    var d = pool[i];
                    pool.RemoveAt(i);
                    s.challenges.Add(new ChallengeState { id = d.Id, target = d.Targets[slot], baseline = d.Metric(s) });
                }
            }
            foreach (var c in s.challenges)
            {
                if (c.done || Progress(s, c) < c.target) continue;
                c.done = true;
                s.challengesDone++;
                news.Add($"Weekly challenge complete\n{Describe(c)}");
                s.AddHistory($"Weekly challenge: {Describe(c)}");
                if (s.challenges.TrueForAll(x => x.done))
                {
                    s.cleanWeeks++;
                    news.Add("All weekly challenges done\nClean sweep!");
                }
            }
            UpdateDaily(s, news);
            return news;
        }
    }
}
