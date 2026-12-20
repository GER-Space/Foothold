using KSP.UI.Screens;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Foothold's windows in flight and their toolbar button: the button opens the colony window; build catalog and
    /// terrain work open from it. With legacyWindow (Settings.cfg) the old IMGUI test window takes the button instead.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class FootholdUI : MonoBehaviour
    {
        public static readonly ColonyWindowUI Colony = new ColonyWindowUI();
        public static readonly BuildCatalogUI Catalog = new BuildCatalogUI();
        public static readonly TerrainWindowUI Terrain = new TerrainWindowUI();

        private ApplicationLauncherButton button;

        private void Start()
        {
            if (FootholdSettings.legacyWindow)
            {
                return;
            }
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            if (ApplicationLauncher.Ready)
            {
                AddButton();
            }
        }

        private void AddButton()
        {
            if (button != null)
            {
                return;
            }
            Texture2D icon = GameDatabase.Instance.GetTexture("Foothold/Icons/Foothold", false) ?? Texture2D.whiteTexture;
            button = ApplicationLauncher.Instance.AddModApplication(Colony.Open, CloseAll, null, null, null, null, ApplicationLauncher.AppScenes.FLIGHT, icon);
        }

        private static void CloseAll()
        {
            Colony.Close();
            Catalog.Close();
            Terrain.Close();
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            if (button != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(button);
            }
            CloseAll();
        }
    }
}
