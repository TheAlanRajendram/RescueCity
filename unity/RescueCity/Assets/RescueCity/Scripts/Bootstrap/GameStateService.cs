using System.Threading.Tasks;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.Progression;
using UnityEngine;

namespace RescueCity.Bootstrap
{
    /// <summary>Global game state: mode, progress, XP awards, clock and saving.</summary>
    public sealed class GameStateService : IGameState
    {
        GameMode _mode = GameMode.Loading;
        float _autosave = 120f;

        /// <summary>Game hours per real second: one game day = 24 real minutes.</summary>
        public float TimeScale = 1f / 60f;

        public ProgressData Progress { get; private set; } = new ProgressData();
        public int Slot { get; private set; }
        public float TimeOfDay { get; set; } = 9.5f;
        public float Rain { get; set; }

        public GameMode Mode
        {
            get => _mode;
            set
            {
                if (_mode == value) return;
                _mode = value;
                GameEvents.RaiseModeChanged(value);
            }
        }

        public XpResult AwardXp(Role role, int amount, string reason)
        {
            var res = ProgressionRules.AddXp(Progress, role, amount);
            if (amount > 0) GameEvents.RaiseXp(role, amount, reason);
            if (res.rankUp.HasValue) GameEvents.RaiseRankUp(res.rankUp.Value.rank, res.rankUp.Value.title);
            foreach (var u in res.unlocked) GameEvents.RaiseUnlocked(u.id, u.name);
            return res;
        }

        public async Task StartGame(int slot, bool fresh)
        {
            Slot = slot;
            var saves = GameServices.Get<ISaveService>();
            SaveSlotInfo info = fresh ? null : await saves.Load(slot);
            Progress = info?.data ?? new ProgressData();
            Progress.Sanitize();
            TimeOfDay = Progress.timeOfDay;
            if (fresh) await saves.Save(slot, Progress);
            Mode = GameMode.Play;
        }

        public async Task SaveNow()
        {
            Progress.timeOfDay = TimeOfDay;
            if (GameServices.TryGet<IPlayer>(out var p)) Progress.lastRole = p.Role;
            await GameServices.Get<ISaveService>().Save(Slot, Progress);
        }

        internal void Tick(float dt)
        {
            if (_mode != GameMode.Play) return;
            TimeOfDay = (TimeOfDay + dt * TimeScale) % 24f;
            Progress.playTime += dt;
            _autosave -= dt;
            if (_autosave <= 0)
            {
                _autosave = 120f;
                _ = SaveNow();
            }
        }
    }
}
