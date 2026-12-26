using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RescueCity.Core;
using RescueCity.Progression;

namespace RescueCity.Contracts
{
    public sealed class SaveSlotInfo
    {
        public int slot;
        public DateTime savedAt;
        public ProgressData data;
    }

    public static class SaveConstants
    {
        public const int SlotCount = 3;
    }

    /// <summary>Local save slots (no cloud). Implemented by the Missions/Progression stream; in-memory stub exists.</summary>
    public interface ISaveService
    {
        Task<SaveSlotInfo> Load(int slot);
        Task Save(int slot, ProgressData data);
        Task Delete(int slot);
        Task<IReadOnlyList<SaveSlotInfo>> List();
    }

    public enum QualityLevel { Low, Medium, High, Ultra }

    [Serializable]
    public sealed class GameSettings
    {
        public QualityLevel quality = QualityLevel.High;
        public float masterVolume = 0.8f;
        public float musicVolume = 0.5f;
        public float sfxVolume = 0.8f;
        public float lookSensitivity = 1f;
        public bool invertY;
        public bool showFps;
        public bool fullscreen = true;
        /// <summary>Input System binding overrides as JSON (InputActionAsset.SaveBindingOverridesAsJson).</summary>
        public string bindingOverrides = "";
    }

    /// <summary>Settings persistence + change notification. Implemented by the UI stream; stub exists.</summary>
    public interface ISettingsService
    {
        GameSettings Current { get; }
        void Apply(GameSettings settings);
        event Action<GameSettings> Changed;
    }

    /// <summary>Global game state owned by the integrator's bootstrap.</summary>
    public interface IGameState
    {
        GameMode Mode { get; set; }
        ProgressData Progress { get; }
        int Slot { get; }
        float TimeOfDay { get; set; }
        /// <summary>0 = dry, 1 = storm.</summary>
        float Rain { get; set; }

        /// <summary>Awards XP, raises events (XP/rank/unlocks) and returns the result.</summary>
        XpResult AwardXp(Role role, int amount, string reason);
        Task StartGame(int slot, bool fresh);
        Task SaveNow();
    }
}
