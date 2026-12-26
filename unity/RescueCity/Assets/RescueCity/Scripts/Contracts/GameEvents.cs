using System;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Contracts
{
    public enum ToastKind { Info, Good, Warn }
    public enum UiSound { Click, Open, Close, Success, Fail, Radio, Ticket, Xp, RankUp }

    /// <summary>Game-wide events shared by gameplay, UI and audio. Payload-carrying static C# events.</summary>
    public static class GameEvents
    {
        public static event Action<string, ToastKind> Toast;
        public static event Action<Role, int, string> XpAwarded;
        public static event Action<int, string> RankUp;
        public static event Action<string, string> Unlocked;
        /// <summary>World position, strength (m/s), whether the player's vehicle was involved.</summary>
        public static event Action<Vector3, float, bool> Impact;
        public static event Action<string, Role> MissionStarted;
        /// <summary>Title, success, reason (empty on success).</summary>
        public static event Action<string, bool, string> MissionEnded;
        public static event Action<string> Radio;
        public static event Action<UiSound> Sound;
        public static event Action<Role> RoleChanged;
        public static event Action<IVehicle> PlayerEnteredVehicle;
        public static event Action<IVehicle> PlayerExitedVehicle;
        public static event Action<GameMode> ModeChanged;

        public static void RaiseToast(string text, ToastKind kind = ToastKind.Info) => Toast?.Invoke(text, kind);
        public static void RaiseXp(Role role, int amount, string reason) => XpAwarded?.Invoke(role, amount, reason);
        public static void RaiseRankUp(int rank, string title) => RankUp?.Invoke(rank, title);
        public static void RaiseUnlocked(string id, string name) => Unlocked?.Invoke(id, name);
        public static void RaiseImpact(Vector3 point, float strength, bool byPlayer) => Impact?.Invoke(point, strength, byPlayer);
        public static void RaiseMissionStarted(string title, Role role) => MissionStarted?.Invoke(title, role);
        public static void RaiseMissionEnded(string title, bool success, string reason) => MissionEnded?.Invoke(title, success, reason ?? "");
        public static void RaiseRadio(string text) => Radio?.Invoke(text);
        public static void RaiseSound(UiSound s) => Sound?.Invoke(s);
        public static void RaiseRoleChanged(Role r) => RoleChanged?.Invoke(r);
        public static void RaisePlayerEnteredVehicle(IVehicle v) => PlayerEnteredVehicle?.Invoke(v);
        public static void RaisePlayerExitedVehicle(IVehicle v) => PlayerExitedVehicle?.Invoke(v);
        public static void RaiseModeChanged(GameMode m) => ModeChanged?.Invoke(m);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Toast = null;
            XpAwarded = null;
            RankUp = null;
            Unlocked = null;
            Impact = null;
            MissionStarted = null;
            MissionEnded = null;
            Radio = null;
            Sound = null;
            RoleChanged = null;
            PlayerEnteredVehicle = null;
            PlayerExitedVehicle = null;
            ModeChanged = null;
        }
    }
}
