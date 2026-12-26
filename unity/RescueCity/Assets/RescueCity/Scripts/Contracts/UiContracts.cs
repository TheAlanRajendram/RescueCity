using System.Collections.Generic;
using System.Threading.Tasks;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.Contracts
{
    public enum GameMode { Loading, Title, Play, Pause, Dialog, Map }

    public struct ObjectiveInfo
    {
        public string title;
        public string text;
        public string extra;
        /// <summary>Seconds left, or null for no timer.</summary>
        public float? timer;
        /// <summary>0..1 progress meter, or null for none.</summary>
        public float? meter;
        public Color meterColor;
    }

    public struct DispatchCard
    {
        public string title;
        public string body;
        public Role role;
        public float timeLeft;
        public float total;
    }

    public struct VehicleHudInfo
    {
        public bool inVehicle;
        public float speedKmh;
        public bool sirenOn;
        public string[] tools;
        /// <summary>Police radar readout, or null.</summary>
        public string radar;
    }

    /// <summary>Heads-up display. Implemented by the UI stream; a logging stub exists.</summary>
    public interface IHud
    {
        void SetVisible(bool visible);
        void SetObjective(ObjectiveInfo? info);
        void SetPrompt(string text, string actionName = "Interact");
        void SetVehicle(VehicleHudInfo info);
        void SetDispatch(DispatchCard? card);
        void SetRole(Role role, string rankTitle, float rankProgress, int policeLevel, int fireLevel, int medicLevel);
        void SetClock(float hours, bool raining);
        void Toast(string text, ToastKind kind = ToastKind.Info, float seconds = 3.5f);
        void Banner(string big, string sub, bool fail = false, float seconds = 3.2f);
    }

    /// <summary>Conversation box. Returns the index of the chosen answer.</summary>
    public interface IDialog
    {
        bool IsOpen { get; }
        Task<int> Show(string speaker, string text, IReadOnlyList<string> choices);
    }

    public enum MarkerStyle { Objective, Area, Station }

    public sealed class MarkerSpec
    {
        public Vector3 position;
        public Color color = new Color(1f, 0.77f, 0.19f);
        public string icon = "!";
        public float radius = 2.5f;
        public MarkerStyle style = MarkerStyle.Objective;
        /// <summary>Whether the GPS should route to this marker.</summary>
        public bool gps = true;
        /// <summary>Optional moving target (e.g. a fleeing car).</summary>
        public Transform follow;
    }

    public interface IMarker
    {
        MarkerSpec Spec { get; }
        Vector3 Position { get; }
    }

    /// <summary>World + minimap objective markers and GPS. Implemented by the Missions stream.</summary>
    public interface IMarkerService
    {
        IMarker Add(MarkerSpec spec);
        void Remove(IMarker marker);
        IReadOnlyList<IMarker> All { get; }
        IMarker GpsTarget { get; }
    }
}
