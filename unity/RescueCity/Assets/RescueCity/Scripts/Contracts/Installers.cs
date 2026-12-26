using System;

namespace RescueCity.Contracts
{
    /// <summary>
    /// Plug-in point for each workstream. The bootstrap finds every non-abstract IGameInstaller in RescueCity.*
    /// assemblies, sorts by Order and calls Install. This way no stream has to edit the shared scene or bootstrap.
    /// Stubs are installed at order -1000; real systems should use the ranges below and simply Register over them.
    /// Implementations need a public parameterless constructor and [UnityEngine.Scripting.Preserve] so IL2CPP keeps them.
    /// </summary>
    public interface IGameInstaller
    {
        /// <summary>Suggested: World 0, Vehicles 100, Player 200, AI 300, Missions 400, UI 500, Look 600, Audio 700.</summary>
        int Order { get; }

        void Install(GameContext context);
    }

    /// <summary>Things installers may need: the scene root to parent objects under, and the shared city seed.</summary>
    public sealed class GameContext
    {
        public UnityEngine.Transform Root;
        public int CitySeed = 2026;
        /// <summary>True when running inside a stream's Dev scene rather than the full game.</summary>
        public bool DevScene;
        /// <summary>Optional filter for Dev scenes: only installers whose type name contains one of these run (plus stubs).</summary>
        public string[] OnlyInstallers = Array.Empty<string>();
        /// <summary>The UI stream sets this when it provides a title screen; otherwise the bootstrap auto-starts a game.</summary>
        public bool TitleScreenAvailable;
    }
}
