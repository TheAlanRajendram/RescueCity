using System;
using RescueCity.Contracts;
using UnityEngine;

namespace RescueCity.UI
{
    /// <summary>
    /// Plugs the UI Toolkit front end into the game: HUD (IHud), dialog (IDialog), settings (ISettingsService),
    /// minimap / big map and all menus. Sets GameContext.TitleScreenAvailable so the bootstrap shows the title screen.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class UiInstaller : IGameInstaller
    {
        /// <summary>
        /// Dev scenes skip the title screen (they auto-start a game) unless every installer filter of the scene is a UI
        /// filter (the UI stream's own Dev scene) or this flag is set.
        /// </summary>
        public static bool ForceTitleInDevScenes;

        /// <summary>PlayerPrefs key for settings; tests may point this somewhere else.</summary>
        public static string SettingsKey = PlayerPrefsSettingsService.DefaultKey;

        [UnityEngine.Scripting.Preserve]
        public UiInstaller() { }

        public int Order => 500;

        public void Install(GameContext context)
        {
            var input = new UiInput();
            var settings = new PlayerPrefsSettingsService(SettingsKey, input.Asset);
            GameServices.Register<ISettingsService>(settings);

            var root = UiRoot.Create(context.Root, settings, input);
            GameServices.Register<IHud>(root.Hud);
            GameServices.Register<IDialog>(root.Dialog);

            context.TitleScreenAvailable = WantsTitle(context);
        }

        public static bool WantsTitle(GameContext context)
        {
            if (!context.DevScene || ForceTitleInDevScenes) return true;
            var only = context.OnlyInstallers ?? Array.Empty<string>();
            if (only.Length == 0) return true;
            foreach (var o in only)
                if (o == null || o.IndexOf("Ui", StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            return true;
        }
    }
}
