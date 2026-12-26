using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// KK static module of the road and tunnel models (MODULE in their configs): the ground follows the model variant.
    /// A KK variant switches the mesh, but not the blend mask of the ground, which draws the road (roads are one mesh,
    /// their variants differ in nothing but the mask) or the floor of the tunnel. So this gives the static the mask of
    /// its variant's layout (LAYOUT nodes in Buildings.cfg, by variant or title), wherever the static stands: KK's
    /// statics editor has all the shapes, also without a colony.
    /// </summary>
    public class GroundShape : StaticModule
    {
        private const string groundMesh = "ground";

        // the variant a static had when it was despawned, and when: KK switches variants by spawning it again right away
        private static readonly Dictionary<string, KeyValuePair<int, string>> left = new Dictionary<string, KeyValuePair<int, string>>();

        private string shown;
        private bool switched;

        public void Awake()
        {
            if (staticInstance?.UUID == null)
            {
                return;
            }
            shown = KerbalKonstructs.API.GetVariant(staticInstance.UUID);
            if (left.TryGetValue(staticInstance.UUID, out KeyValuePair<int, string> before))
            {
                left.Remove(staticInstance.UUID);
                switched = before.Key == Time.frameCount && before.Value != shown;
            }
            // KK adds modules switched off; Start comes in the next frame, when the ground has read its own settings
            enabled = true;
        }

        public void Start()
        {
            enabled = false;
            BuildingDatabase.Load();        // (only once; statics can spawn before Foothold's scenario does it)
            BuildingDefinition definition = BuildingDatabase.GetByModel(staticInstance?.model?.name);
            if (definition == null)
            {
                return;
            }
            string mask = KerbalKonstructs.API.GetBlendMask(staticInstance.UUID, groundMesh);
            LayoutDefinition layout = Choose(definition, shown, mask, switched);
            if (layout == null)
            {
                return;
            }
            string variant = VariantOf(definition, layout);
            if (variant != shown)
            {
                // the same mesh (Choose), so it needn't be spawned again
                staticInstance.VariantName = variant;
                shown = variant;
            }
            if (mask != layout.blendMask)
            {
                KerbalKonstructs.API.SetBlendMask(staticInstance.UUID, layout.blendMask, groundMesh);
            }
        }

        public void OnDestroy()
        {
            if (shown != null && staticInstance?.UUID != null)
            {
                left[staticInstance.UUID] = new KeyValuePair<int, string>(Time.frameCount, shown);
            }
        }


        /// <summary>
        /// The layout a static should have, from its variant and its mask; null: leave it as it is.
        /// Just switched to another variant: the variant's. Otherwise they normally agree. When they don't: a mask that
        /// is no layout's was chosen by hand and stays; a road's mask decides (it is all that makes its shape, and roads
        /// placed before they had variants have only that), unless it's the model's default; a tunnel's mesh decides.
        /// </summary>
        internal static LayoutDefinition Choose(BuildingDefinition definition, string variant, string mask, bool switched)
        {
            LayoutDefinition byVariant = definition.layouts.FirstOrDefault(l => l.blendMask != null && (l.variant ?? l.title) == variant);
            if (switched)
            {
                return byVariant;
            }
            LayoutDefinition byMask = definition.layouts.FirstOrDefault(l => l.blendMask != null && l.blendMask == mask);
            if (byMask == null)
            {
                return null;
            }
            bool oneMesh = definition.layouts.All(l => l.variant == null);
            return byVariant == null || oneMesh && byMask != definition.layouts[0] ? byMask : byVariant;
        }

        /// <summary>The model variant that shows this layout (several layouts can look the same: the first with its mask)</summary>
        internal static string VariantOf(BuildingDefinition definition, LayoutDefinition layout)
        {
            LayoutDefinition first = layout.variant != null ? layout : definition.layouts.FirstOrDefault(l => l.blendMask == layout.blendMask) ?? layout;
            return first.variant ?? first.title;
        }
    }
}
