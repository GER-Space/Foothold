using System;
using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    public enum TerrainWorkKind
    {
        /// <summary>A level square (width × width)</summary>
        Area,
        /// <summary>A level strip (length × width), e.g. a dirt runway</summary>
        Strip
    }

    public enum TerrainWorkState
    {
        /// <summary>Marked out, waiting for engineers with pickaxe and shovel (or construction machines)</summary>
        Planned,
        /// <summary>The ground is levelled</summary>
        Done
    }


    /// <summary>
    /// Levelled ground: a square or a strip, flat at one altitude. Made of one large Kerbal Konstructs map decal with
    /// cull black and one of Foothold's height maps (Foothold_Rect_<L>x<W>, black with a white rectangle): only the
    /// white rectangle is levelled. Small decals don't show on the terrain, so the decal is at least
    /// FootholdSettings.minDecalRadius big and the shape is a smaller rectangle inside it. Of the maps that exist,
    /// the one that gets the width closest is used (the length fits exactly). Saved with its decal's name, so it can
    /// be removed.
    /// </summary>
    public class TerrainWork
    {
        public string id;
        public TerrainWorkKind kind = TerrainWorkKind.Area;
        public TerrainWorkState state = TerrainWorkState.Planned;
        public string bodyName;
        public string groupName;
        public double latitude;
        public double longitude;
        /// <summary>Degrees from north, clockwise (strips run along it)</summary>
        public float heading;
        public double length;
        public double width;
        /// <summary>The height the ground is levelled to, above sea level</summary>
        public double altitude;
        public List<string> decalNames = new List<string>();
        /// <summary>Engineer hours done so far (Planned)</summary>
        public double workDone = 0d;

        /// <summary>Engineer hours to level it: its area / terrainSquareMetersPerHour</summary>
        public double HoursNeeded => length * width / Math.Max(1d, FootholdSettings.terrainSquareMetersPerHour);

        /// <summary>A short description: kind and size</summary>
        public string Title => (kind == TerrainWorkKind.Strip ? "Strip " : "Level area ") + length.ToString("0") + " × " + width.ToString("0") + " m";
        /// <summary>The ground slab static (KK UUID) of a finished work, or null</summary>
        public string slabUuid;

        /// <summary>The height map and decal radius used (when it was levelled)</summary>
        public string mapName;
        public double decalRadius;
        /// <summary>The margin the decal was placed with (a decal from another margin is placed again)</summary>
        public double decalMargin;

        /// <summary>The rectangles of the maps in GameData/Foothold/MapDecals (tools/make_decal_maps.py): length, width in percent</summary>
        private static readonly int[] mapLengths = { 10, 20, 30, 50, 75, 100 };
        private static readonly int[] mapWidths = { 2, 3, 4, 5, 6, 8, 10, 12, 15, 20, 25, 30, 40, 50, 75, 100 };


        /// <summary>
        /// A level square of width × width around a spot, at the terrain height there unless altitude is given
        /// </summary>
        public static TerrainWork Area(CelestialBody body, string groupName, double latitude, double longitude, double width, float heading = 0f, double? altitude = null)
        {
            return Create(TerrainWorkKind.Area, body, groupName, latitude, longitude, heading, width, width, altitude);
        }

        /// <summary>
        /// A level strip of length × width centered on a spot, running along heading, at the terrain height at its
        /// center unless altitude is given
        /// </summary>
        public static TerrainWork Strip(CelestialBody body, string groupName, double latitude, double longitude, float heading, double length, double width, double? altitude = null)
        {
            return Create(TerrainWorkKind.Strip, body, groupName, latitude, longitude, heading, Math.Max(length, width), width, altitude);
        }

        /// <summary>A terrain work of any size: length along heading, width across</summary>
        public static TerrainWork Make(TerrainWorkKind kind, CelestialBody body, string groupName, double latitude, double longitude,
            float heading, double length, double width, double? altitude = null)
        {
            return Create(kind, body, groupName, latitude, longitude, heading, length, width, altitude);
        }

        /// <summary>A copy to edit (same id)</summary>
        public TerrainWork Copy()
        {
            TerrainWork copy = (TerrainWork)MemberwiseClone();
            copy.decalNames = new List<string>(decalNames);
            return copy;
        }

        private static TerrainWork Create(TerrainWorkKind kind, CelestialBody body, string groupName, double latitude, double longitude,
            float heading, double length, double width, double? altitude)
        {
            return new TerrainWork
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 8),
                kind = kind,
                bodyName = body.name,
                groupName = groupName,
                latitude = latitude,
                longitude = longitude,
                heading = heading,
                length = Math.Max(1d, length),
                width = Math.Max(1d, width),
                altitude = altitude ?? TerrainHeight(body, latitude, longitude)
            };
        }


        /// <summary>
        /// Levels the ground: places the decal (a save-game decal of the KK group) a little below and around the work,
        /// for the rough shape of the terrain, and the ground slab on top, for the exact level ground (GroundSlabs
        /// gives it the work's size). Called when the engineers finish the work.
        /// </summary>
        public bool Apply()
        {
            if (state == TerrainWorkState.Done)
            {
                return true;
            }
            CelestialBody body = FlightGlobals.GetBodyByName(bodyName);
            if (body == null)
            {
                Log.UserWarning("Terrain work " + id + ": no body named " + bodyName);
                return false;
            }

            if (VesselsInArea(body).Count > 0)
            {
                return false;
            }
            if (!PlaceDecal(body))
            {
                return false;
            }
            state = TerrainWorkState.Done;
            PlaceSlab();
            return true;
        }

        /// <summary>Places the map decal (KK keeps it in the save game)</summary>
        private bool PlaceDecal(CelestialBody body)
        {
            double margin = DecalMargin(body);
            decalMargin = margin;
            if (!ChooseDecal(body, out mapName, out decalRadius, out bool turned))
            {
                Log.UserWarning("Terrain work " + id + ": no height map fits " + length + " × " + width + " m");
                return false;
            }
            string name = KerbalKonstructs.API.PlaceMapDecal(bodyName, latitude, longitude, decalRadius, mapName, null, altitude - FootholdSettings.slabDecalSink, 0d,
                turned ? (heading + 90f) % 360f : heading, groupName, true, "Foothold_" + id, true);
            if (name == null)
            {
                Log.UserWarning("Terrain work " + id + ": no map decal could be placed");
                return false;
            }
            decalNames.Add(name);
            return true;
        }

        /// <summary>
        /// A finished work whose decal or slab is gone (not in the save game: an older Foothold or KK, or a save made
        /// before the work was finished) gets them again
        /// </summary>
        public bool Restore()
        {
            if (state != TerrainWorkState.Done)
            {
                return true;
            }
            CelestialBody body = FlightGlobals.GetBodyByName(bodyName);
            if (body == null)
            {
                return true;
            }
            // (another map: older versions levelled a work that's wider than long only as wide as it's long)
            bool decalMissing = decalNames.Count == 0 || decalNames.Any(name => KerbalKonstructs.API.GetMapDecal(name) == null) ||
                Math.Abs(decalMargin - DecalMargin(body)) > 0.5d || ChooseDecal(body, out string map, out double _, out bool _) && map != mapName;
            bool slabMissing = string.IsNullOrEmpty(slabUuid) || KerbalKonstructs.API.getStaticInstanceByUUID(slabUuid) == null;
            if ((decalMissing || slabMissing) && VesselsInArea(body).Count > 0)
            {
                return false;       // later, when nobody stands there
            }
            if (decalMissing)
            {
                foreach (string name in decalNames.Where(name => KerbalKonstructs.API.GetMapDecal(name) != null))
                {
                    KerbalKonstructs.API.RemoveMapDecal(name);
                }
                decalNames.Clear();
                if (PlaceDecal(body))
                {
                    Log.Normal("Terrain work " + id + ": map decal placed again");
                }
            }
            if (slabMissing)
            {
                if (PlaceSlab())
                {
                    Log.Normal("Terrain work " + id + ": ground slab placed again");
                }
            }
            return true;
        }

        public const string slabModel = "Foothold_GroundSlab";

        /// <summary>Places the ground slab of a finished work (if it has none)</summary>
        public bool PlaceSlab()
        {
            if (!string.IsNullOrEmpty(slabUuid) && KerbalKonstructs.API.getStaticInstanceByUUID(slabUuid) != null)
            {
                return true;
            }
            // on the terrain at the center; GroundSlabs builds its meshes at the work's own height
            slabUuid = KerbalKonstructs.API.PlaceStatic(slabModel, bodyName, latitude, longitude, 0f, heading, false, groupName, inSavegame: true);
            return slabUuid != null;
        }


        /// <summary>
        /// Gives the ground back: removes the decals
        /// </summary>
        public void Remove()
        {
            foreach (string name in decalNames)
            {
                KerbalKonstructs.API.RemoveMapDecal(name);
            }
            decalNames.Clear();
            if (!string.IsNullOrEmpty(slabUuid))
            {
                if (KerbalKonstructs.API.getStaticInstanceByUUID(slabUuid) != null)
                {
                    KerbalKonstructs.API.RemoveStatic(slabUuid);
                }
                slabUuid = null;
            }
            state = TerrainWorkState.Planned;
        }


        /// <summary>
        /// The map decal for the work and its margin on each side. The maps' rectangles are longer than wide: for a work
        /// that's wider than long the decal is turned by 90°.
        /// </summary>
        private bool ChooseDecal(CelestialBody body, out string map, out double radius, out bool turned)
        {
            double margin = DecalMargin(body);
            turned = width > length;
            return ChooseMap(Math.Max(length, width) + 2d * margin, Math.Min(length, width) + 2d * margin, MinDecalRadius(body), out map, out radius);
        }

        /// <summary>
        /// The map and decal radius for this work: the map's rectangle length fits the work's length exactly (that sets
        /// the decal size), the decal is at least minDecalRadius, and of those the map that gets the width closest wins.
        /// The decal covers a square of twice its radius.
        /// </summary>
        private static bool ChooseMap(double length, double width, double minRadius, out string map, out double radius)
        {
            map = null;
            radius = 0d;
            double bestError = double.MaxValue;
            double minSide = 2d * minRadius;
            foreach (int l in mapLengths)
            {
                double side = length * 100d / l;
                if (side < minSide)
                {
                    continue;
                }
                foreach (int w in mapWidths)
                {
                    if (w > l)
                    {
                        continue;
                    }
                    double error = Math.Abs(side * w / 100d - width) / width;
                    if (error < bestError)
                    {
                        bestError = error;
                        map = "Foothold_Rect_" + l + "x" + w;
                        radius = side / 2d;
                    }
                }
            }
            return map != null;
        }


        /// <summary>
        /// The smallest map decal radius that always shows on a planet. KSP's map decal only works on the terrain
        /// quads whose center is within 4 × atan(radius / planet radius) of the decal's center (PQSMod_MapDecal:
        /// inclusionAngle, OnQuadPreBuild). The quads of the finest level are largest in the middle of the six cube
        /// faces: 2 / 2^maxLevel radians across, their corners √2 / 2^maxLevel from their center. So a decal anywhere
        /// in such a quad reaches its center when radius ≥ R × tan(√2 / (4 × 2^maxLevel)) ≈ 0.354 R / 2^maxLevel;
        /// with 10 % to spare. The setting minDecalRadius, if set, wins.
        /// </summary>
        public static double MinDecalRadius(CelestialBody body)
        {
            if (FootholdSettings.minDecalRadius > 0d)
            {
                return FootholdSettings.minDecalRadius;
            }
            PQS pqs = body?.pqsController;
            if (pqs == null)
            {
                return 100d;
            }
            return 1.1d * pqs.radius * Math.Tan(Math.Sqrt(2d) / (4d * Math.Pow(2d, pqs.maxLevel)));
        }

        /// <summary>
        /// The distance between the terrain's vertices at a spot at the finest level (m). The terrain is a cube with
        /// its faces pushed out to the sphere (a gnomonic projection): a face's coordinates x, y run from -1 to 1 in
        /// 2^maxLevel quads of 14 cells; one cell is 2 / (14 × 2^maxLevel) of them, and a step dx at x, y is
        /// √(1 + y²) / (1 + x² + y²) × dx radians (along x; likewise along y).
        /// </summary>
        public static double VertexSpacing(CelestialBody body, double latitude, double longitude)
        {
            PQS pqs = body?.pqsController;
            if (pqs == null)
            {
                return 0d;
            }
            Vector3d d = body.GetRelSurfaceNVector(latitude, longitude);
            double ax = Math.Abs(d.x), ay = Math.Abs(d.y), az = Math.Abs(d.z);
            double major = Math.Max(ax, Math.Max(ay, az)), u, v;
            if (major == ax)
            {
                u = d.y / ax; v = d.z / ax;
            }
            else if (major == ay)
            {
                u = d.x / ay; v = d.z / ay;
            }
            else
            {
                u = d.x / az; v = d.y / az;
            }
            double cell = 2d / ((PQS.cacheSideVertCount - 1) * Math.Pow(2d, pqs.maxLevel));
            double q = 1d + u * u + v * v;
            double factor = Math.Max(Math.Sqrt(1d + v * v), Math.Sqrt(1d + u * u)) / q;
            return pqs.radius * cell * factor;
        }

        /// <summary>
        /// How much wider than the slab the decal levels the terrain on each side: the terrain is flat between its
        /// vertices, so only a decal that reaches the next vertex beyond the slab's edge keeps every terrain triangle
        /// under the slab below it; plus the skirt. The setting slabDecalMargin, if set, wins.
        /// </summary>
        public double DecalMargin(CelestialBody body)
        {
            if (FootholdSettings.slabDecalMargin > 0d)
            {
                return FootholdSettings.slabDecalMargin;
            }
            return 1.05d * VertexSpacing(body, latitude, longitude) + GroundSlabs.skirtOut;
        }

        /// <summary>
        /// The ground the finished work changes: the decal's rectangle (the slab plus DecalMargin on each side, as
        /// the chosen height map has it) and one vertex spacing beyond it, where the terrain triangles reach from a
        /// levelled vertex to one that isn't. Half its length (along the heading) and width, in meters.
        /// </summary>
        public bool AffectedArea(CelestialBody body, out double halfLength, out double halfWidth)
        {
            halfLength = halfWidth = 0d;
            if (body == null)
            {
                return false;
            }
            if (!ChooseDecal(body, out string map, out double radius, out bool turned))
            {
                return false;
            }
            string[] percent = map.Substring(map.LastIndexOf('_') + 1).Split('x');
            double side = 2d * radius;
            double spacing = VertexSpacing(body, latitude, longitude);
            halfLength = side * double.Parse(percent[turned ? 1 : 0]) / 200d + spacing;
            halfWidth = side * double.Parse(percent[turned ? 0 : 1]) / 200d + spacing;
            return true;
        }

        /// <summary>Whether a spot (world position) is in the affected area, with buffer meters to spare</summary>
        public bool InAffectedArea(CelestialBody body, Vector3d position, double buffer = 5d)
        {
            if (!AffectedArea(body, out double halfLength, out double halfWidth))
            {
                return false;
            }
            Vector3d middle = body.GetWorldSurfacePosition(latitude, longitude, altitude);
            TerrainPlanner.Frame(body, middle, heading, out Vector3d _, out Vector3d along, out Vector3d across);
            Vector3d delta = position - middle;
            return Math.Abs(Vector3d.Dot(delta, along)) <= halfLength + buffer && Math.Abs(Vector3d.Dot(delta, across)) <= halfWidth + buffer;
        }

        /// <summary>
        /// Landed vessels (and kerbals) in the affected area: they would be thrown when the terrain changes under them
        /// </summary>
        public List<Vessel> VesselsInArea(CelestialBody body)
        {
            return FlightGlobals.VesselsLoaded.Where(v => v.mainBody == body && ColonistTransfer.OnGround(v) &&
                InAffectedArea(body, v.GetWorldPos3D())).ToList();
        }

        internal static double TerrainHeight(CelestialBody body, double latitude, double longitude)
        {
            if (body.pqsController == null)
            {
                return 0d;
            }
            return body.pqsController.GetSurfaceHeight(body.GetRelSurfaceNVector(latitude, longitude)) - body.Radius;
        }


        internal void Save(ConfigNode node)
        {
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            node.AddValue("id", id);
            node.AddValue("kind", kind.ToString());
            node.AddValue("state", state.ToString());
            node.AddValue("body", bodyName);
            node.AddValue("group", groupName);
            node.AddValue("latitude", latitude.ToString("R", inv));
            node.AddValue("longitude", longitude.ToString("R", inv));
            node.AddValue("heading", heading.ToString("R", inv));
            node.AddValue("length", length.ToString("R", inv));
            node.AddValue("width", width.ToString("R", inv));
            node.AddValue("altitude", altitude.ToString("R", inv));
            node.AddValue("workDone", workDone.ToString("R", inv));
            if (!string.IsNullOrEmpty(mapName))
            {
                node.AddValue("map", mapName);
                node.AddValue("decalRadius", decalRadius.ToString("R", inv));
                node.AddValue("decalMargin", decalMargin.ToString("R", inv));
            }
            foreach (string name in decalNames)
            {
                node.AddValue("decal", name);
            }
            if (!string.IsNullOrEmpty(slabUuid))
            {
                node.AddValue("slab", slabUuid);
            }
        }

        internal static TerrainWork Load(ConfigNode node)
        {
            TerrainWork work = new TerrainWork
            {
                id = node.GetValue("id"),
                bodyName = node.GetValue("body"),
                groupName = node.GetValue("group")
            };
            if (string.IsNullOrEmpty(work.id) || string.IsNullOrEmpty(work.bodyName))
            {
                return null;
            }
            node.TryGetEnum("kind", ref work.kind, TerrainWorkKind.Area);
            node.TryGetEnum("state", ref work.state, TerrainWorkState.Planned);
            node.TryGetValue("latitude", ref work.latitude);
            node.TryGetValue("longitude", ref work.longitude);
            node.TryGetValue("heading", ref work.heading);
            node.TryGetValue("length", ref work.length);
            node.TryGetValue("width", ref work.width);
            node.TryGetValue("altitude", ref work.altitude);
            node.TryGetValue("workDone", ref work.workDone);
            work.mapName = node.GetValue("map");
            node.TryGetValue("decalRadius", ref work.decalRadius);
            node.TryGetValue("decalMargin", ref work.decalMargin);
            work.decalNames.AddRange(node.GetValues("decal"));
            work.slabUuid = node.GetValue("slab");
            return work;
        }
    }
}
