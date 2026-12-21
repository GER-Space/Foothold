using System.Text.RegularExpressions;

namespace Foothold
{
    /// <summary>
    /// Foothold's statics and their masks used to be in subfolders of Foothold/Statics (Buildings, Platforms, Roads,
    /// ...), now they're all in Foothold/Statics. Statics placed before keep the old mask path in the save or in KK's
    /// instance files, and KK finds no texture there: this moves them to the new path, once per scene.
    /// </summary>
    public static class MaskPaths
    {
        private const string groundMesh = "ground";
        private static readonly Regex old = new Regex(@"^Foothold/Statics/(?:Buildings|Platforms|Roads|Tunnels|Decoration|LandingPad|Terrain)/([^/]+)$");

        public static void Migrate()
        {
            int moved = 0;
            foreach (KerbalKonstructs.Core.StaticInstance instance in KerbalKonstructs.Core.StaticDatabase.GetAllStatics())
            {
                if (instance?.model?.name == null || !instance.model.name.StartsWith("Foothold_"))
                {
                    continue;
                }
                string mask = KerbalKonstructs.API.GetBlendMask(instance.UUID, groundMesh);
                Match match = mask == null ? null : old.Match(mask);
                if (match != null && match.Success && KerbalKonstructs.API.SetBlendMask(instance.UUID, "Foothold/Statics/" + match.Groups[1].Value, groundMesh))
                {
                    moved++;
                }
            }
            if (moved > 0)
            {
                Log.UserInfo("Moved the blend masks of " + moved + " statics to Foothold/Statics (the old subfolders are gone)");
            }
        }
    }
}
