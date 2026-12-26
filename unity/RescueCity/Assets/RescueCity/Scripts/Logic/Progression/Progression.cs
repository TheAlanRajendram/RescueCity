using System;
using System.Collections.Generic;
using System.Linq;
using RescueCity.Core;

namespace RescueCity.Progression
{
    public class Unlock
    {
        public string id, name, description;
        public Role? role;
        public int level;
        public int? rank;
    }

    [Serializable]
    public class ProgressData
    {
        public int version = 1;
        public int xpPolice, xpFire, xpMedic;
        /// <summary>Mission id -> completion count (serialized as parallel lists for JsonUtility).</summary>
        public List<string> completedIds = new List<string>();
        public List<int> completedCounts = new List<int>();
        public int story;
        public List<string> unlocks = new List<string>();
        public float playTime;
        public Role lastRole = Role.Police;
        public float timeOfDay = 9.5f;

        public int GetXp(Role r) => r == Role.Police ? xpPolice : r == Role.Fire ? xpFire : xpMedic;

        public void SetXp(Role r, int v)
        {
            if (r == Role.Police) xpPolice = v;
            else if (r == Role.Fire) xpFire = v;
            else xpMedic = v;
        }

        public int TotalXp => xpPolice + xpFire + xpMedic;

        public void MarkCompleted(string id)
        {
            int i = completedIds.IndexOf(id);
            if (i < 0)
            {
                completedIds.Add(id);
                completedCounts.Add(1);
            }
            else completedCounts[i]++;
        }

        public int CompletedCount(string id)
        {
            int i = completedIds.IndexOf(id);
            return i < 0 ? 0 : completedCounts[i];
        }

        public bool HasUnlock(string id) => unlocks.Contains(id);

        /// <summary>Repairs data from older or hand-edited saves.</summary>
        public void Sanitize()
        {
            completedIds ??= new List<string>();
            completedCounts ??= new List<int>();
            unlocks ??= new List<string>();
            while (completedCounts.Count < completedIds.Count) completedCounts.Add(1);
            if (completedCounts.Count > completedIds.Count) completedCounts.RemoveRange(completedIds.Count, completedCounts.Count - completedIds.Count);
            xpPolice = Math.Max(0, xpPolice);
            xpFire = Math.Max(0, xpFire);
            xpMedic = Math.Max(0, xpMedic);
            story = Math.Max(0, story);
            if (timeOfDay < 0 || timeOfDay >= 24 || float.IsNaN(timeOfDay)) timeOfDay = 9.5f;
            version = 1;
        }
    }

    public class XpResult
    {
        public (int rank, string title)? rankUp;
        public (Role role, int level)? levelUp;
        public List<Unlock> unlocked = new List<Unlock>();
    }

    /// <summary>XP, service levels, Hero Ranks and unlocks (port of progression.ts).</summary>
    public static class ProgressionRules
    {
        public static readonly (int xp, string title)[] Ranks =
        {
            (0, "Cadet"), (300, "Rookie"), (900, "Officer"), (1800, "Senior Officer"), (3200, "City Hero"), (5200, "Rescue Legend"),
        };

        public static readonly Unlock[] Unlocks =
        {
            new Unlock { id = "police_spikes", name = "Extra Spike Strips", description = "Carry 4 spike strips instead of 2.", role = Role.Police, level = 2 },
            new Unlock { id = "police_interceptor", name = "Interceptor Engine", description = "Your police car is faster.", role = Role.Police, level = 3 },
            new Unlock { id = "fire_tank", name = "Big Water Tank", description = "Your hose sprays stronger and further.", role = Role.Fire, level = 2 },
            new Unlock { id = "fire_engine", name = "Turbo Fire Engine", description = "Your fire truck is faster.", role = Role.Fire, level = 3 },
            new Unlock { id = "medic_suspension", name = "Comfy Suspension", description = "Bumps upset your patients half as much.", role = Role.Medic, level = 2 },
            new Unlock { id = "medic_engine", name = "Rapid Response Engine", description = "Your ambulance is faster.", role = Role.Medic, level = 3 },
            new Unlock { id = "livery_gold", name = "Golden Hero Livery", description = "Gold stripes on all your vehicles.", rank = 4 },
        };

        public static int RankIndex(int xp)
        {
            int r = 0;
            for (int i = 0; i < Ranks.Length; i++)
                if (xp >= Ranks[i].xp) r = i;
            return r;
        }

        /// <summary>Level n needs 150 * n * (n - 1) XP (0, 300, 900, 1800, ...).</summary>
        public static int RoleLevel(int xp)
        {
            int n = 1;
            while (150 * (n + 1) * n <= xp) n++;
            return n;
        }

        public static int XpForLevel(int n) => 150 * n * (n - 1);

        public static XpResult AddXp(ProgressData p, Role role, int amount)
        {
            int prevRank = RankIndex(p.TotalXp);
            int prevLevel = RoleLevel(p.GetXp(role));
            p.SetXp(role, p.GetXp(role) + Math.Max(0, amount));
            int rank = RankIndex(p.TotalXp);
            int level = RoleLevel(p.GetXp(role));
            var result = new XpResult();
            if (rank > prevRank) result.rankUp = (rank, Ranks[rank].title);
            if (level > prevLevel) result.levelUp = (role, level);
            foreach (var u in Unlocks)
            {
                if (p.unlocks.Contains(u.id)) continue;
                bool ok = (u.role.HasValue && RoleLevel(p.GetXp(u.role.Value)) >= u.level) || (u.rank.HasValue && rank >= u.rank.Value);
                if (!ok) continue;
                p.unlocks.Add(u.id);
                result.unlocked.Add(u);
            }
            return result;
        }

        public static Unlock FindUnlock(string id) => Unlocks.FirstOrDefault(u => u.id == id);
    }
}
