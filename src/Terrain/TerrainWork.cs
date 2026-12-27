using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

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
    /// Levelled ground: a square or a strip, flat at one altitude. Made of one Kerbal Konstructs map decal with cull
    /// black and one of Foothold's height maps (Foothold_Rect_<L>x<W>, black with a white rectangle): only the white
    /// rectangle is levelled. KSP levels the terrain at its vertices, tens of meters apart, so the rectangle reaches
    /// over the work's edges to the next vertices (DecalMargin): the whole work is flat, and the terrain slopes back to
    /// what it was outside of it. Small decals don't show on the terrain, so the decal is at least
    /// FootholdSettings.minDecalRadius big. Saved with its decal's name, so it can be removed.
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
        /// <summary>
        /// The ground slab (a KK static, its UUID) that older versions put on a finished work, or null. Restore removes it
        /// </summary>
        public string slabUuid;

        /// <summary>The height map and decal radius used (when it was levelled)</summary>
        public string mapName;
        public double decalRadius;

        /// <summary>The rectangles of the maps in GameData/Foothold/MapDecals (tools/make_decal_maps.py): length, width in percent</summary>
        private static readonly int[] mapLengths = { 10, 20, 30, 50, 75 };
        private static readonly int[] mapWidths = { 2, 3, 4, 5, 6, 8, 10, 12, 15, 20, 25, 30, 40, 50, 75 };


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
        /// Levels the ground: places the decal (a save-game decal of the KK group). Called when the engineers finish the work.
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
            return true;
        }

        /// <summary>Places the map decal (KK keeps it in the save game)</summary>
        private bool PlaceDecal(CelestialBody body)
        {
            if (!ChooseDecal(body, out mapName, out decalRadius, out bool turned))
            {
                Log.UserWarning("Terrain work " + id + ": no height map fits " + length + " × " + width + " m");
                return false;
            }
            string name = KerbalKonstructs.API.PlaceMapDecal(bodyName, latitude, longitude, decalRadius, mapName, null, altitude, 0d,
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
        /// A finished work whose decal is gone (not in the save game) or isn't the one it would get now (made by an older
        /// version, or with other terrain settings) gets it again; the ground slab of an older version is removed.
        /// Returns false when somebody stands there: inTheWay, later then.
        /// </summary>
        public bool Restore(out List<Vessel> inTheWay)
        {
            inTheWay = new List<Vessel>();
            CelestialBody body = FlightGlobals.GetBodyByName(bodyName);
            if (state != TerrainWorkState.Done || body == null)
            {
                return true;
            }
            bool again = decalNames.Count == 0 || decalNames.Any(name => KerbalKonstructs.API.GetMapDecal(name) == null) ||
                ChooseDecal(body, out string map, out double radius, out bool _) && (map != mapName || Math.Abs(radius - decalRadius) > 0.5d);
            bool slab = !string.IsNullOrEmpty(slabUuid);
            if (!again && !slab)
            {
                return true;
            }
            inTheWay = VesselsInArea(body);
            if (inTheWay.Count > 0)
            {
                return false;
            }
            // (also with a slab: the ground lay a bit lower under it)
            foreach (string name in decalNames.Where(name => KerbalKonstructs.API.GetMapDecal(name) != null))
            {
                KerbalKonstructs.API.RemoveMapDecal(name);
            }
            decalNames.Clear();
            if (PlaceDecal(body))
            {
                Log.Normal("Terrain work " + id + ": map decal placed again");
            }
            RemoveSlab();
            return true;
        }

        private void RemoveSlab()
        {
            if (!string.IsNullOrEmpty(slabUuid) && KerbalKonstructs.API.getStaticInstanceByUUID(slabUuid) != null)
            {
                KerbalKonstructs.API.RemoveStatic(slabUuid);
            }
            slabUuid = null;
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
            RemoveSlab();
            state = TerrainWorkState.Planned;
        }


        /// <summary>
        /// The map decal for the work and its margin on each side. The maps' rectangles are longer than wide: for a work
        /// that's wider than long the decal is turned by 90°.
        /// </summary>
        private bool ChooseDecal(CelestialBody body, out string map, out double radius, out bool turned)
        {
            DecalMargin(body, out double alongMargin, out double acrossMargin);
            double l = length + 2d * alongMargin, w = width + 2d * acrossMargin;
            turned = w > l;
            return ChooseMap(Math.Max(l, w), Math.Min(l, w), MinDecalRadius(body), out map, out radius);
        }

        /// <summary>
        /// The map and decal radius for a rectangle: it covers the whole rectangle and levels as little as possible beyond it
        /// (maps within 5 % of each other count the same: then the smallest decal, which clears the scatter in its whole
        /// square). The decal's radius is at least minRadius; it covers a square of twice its radius.
        /// </summary>
        private static bool ChooseMap(double length, double width, double minRadius, out string map, out double radius)
        {
            map = null;
            radius = 0d;
            double bestExcess = double.MaxValue, bestSide = double.MaxValue;
            foreach (int l in mapLengths)
            {
                foreach (int w in mapWidths.Where(w => w <= l))
                {
                    double side = Math.Max(2d * minRadius, Math.Max(length * 100d / l, width * 100d / w));
                    double excess = Math.Round(side * l / 100d * (side * w / 100d) / (length * width) * 20d);
                    if (excess < bestExcess || excess == bestExcess && side < bestSide)
                    {
                        bestExcess = excess;
                        bestSide = side;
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
        /// The distance between the terrain's vertices at a spot at the finest level (m), along the longer side of its cells
        /// </summary>
        public static double VertexSpacing(CelestialBody body, double latitude, double longitude)
        {
            PQS pqs = body?.pqsController;
            if (pqs == null)
            {
                return 0d;
            }
            VertexSteps(latitude, longitude, pqs.radius, pqs.maxLevel, out Vector2d first, out Vector2d second);
            return Math.Max(first.magnitude, second.magnitude);
        }

        /// <summary>
        /// The two steps from a vertex of the terrain to the next ones at a spot at the finest level, in meters to the north
        /// (x) and east (y). The terrain is a cube with its faces pushed out to the sphere (a gnomonic projection): a face's
        /// coordinates u, v run from -1 to 1 in 2^maxLevel quads of 14 cells; one cell is 2 / (14 × 2^maxLevel) of them.
        /// </summary>
        internal static void VertexSteps(double latitude, double longitude, double radius, int maxLevel, out Vector2d first, out Vector2d second)
        {
            double lat = latitude * Math.PI / 180d, lon = longitude * Math.PI / 180d;
            Vector3d d = new Vector3d(Math.Cos(lat) * Math.Cos(lon), Math.Sin(lat), Math.Cos(lat) * Math.Sin(lon));
            Vector3d north = new Vector3d(-Math.Sin(lat) * Math.Cos(lon), Math.Cos(lat), -Math.Sin(lat) * Math.Sin(lon));
            Vector3d east = new Vector3d(-Math.Sin(lon), 0d, Math.Cos(lon));
            double ax = Math.Abs(d.x), ay = Math.Abs(d.y), az = Math.Abs(d.z);
            Vector3d u, v;
            double major = Math.Max(ax, Math.Max(ay, az));
            if (major == ax)
            {
                u = new Vector3d(0d, 1d, 0d); v = new Vector3d(0d, 0d, 1d);
            }
            else if (major == ay)
            {
                u = new Vector3d(1d, 0d, 0d); v = new Vector3d(0d, 0d, 1d);
            }
            else
            {
                u = new Vector3d(1d, 0d, 0d); v = new Vector3d(0d, 1d, 0d);
            }
            // the spot is at d / major on the cube; a step there, seen from the middle, is shorter by that distance
            double step = radius * major * 2d / ((PQS.cacheSideVertCount - 1) * Math.Pow(2d, maxLevel));
            first = new Vector2d(Vector3d.Dot(u, north), Vector3d.Dot(u, east)) * step;
            second = new Vector2d(Vector3d.Dot(v, north), Vector3d.Dot(v, east)) * step;
        }

        /// <summary>
        /// How far a triangle of the terrain can reach at a spot, along a heading and across it (m): the terrain is flat
        /// between its vertices, so a triangle is level when all its corners are.
        /// </summary>
        internal static void TriangleReach(double latitude, double longitude, double heading, double radius, int maxLevel, out double along, out double across)
        {
            VertexSteps(latitude, longitude, radius, maxLevel, out Vector2d first, out Vector2d second);
            double h = heading * Math.PI / 180d;
            Vector2d ahead = new Vector2d(Math.Cos(h), Math.Sin(h)), right = new Vector2d(-Math.Sin(h), Math.Cos(h));
            along = Math.Abs(Vector2d.Dot(first, ahead)) + Math.Abs(Vector2d.Dot(second, ahead));
            across = Math.Abs(Vector2d.Dot(first, right)) + Math.Abs(Vector2d.Dot(second, right));
        }

        /// <summary>
        /// How much further than the work the decal levels the terrain at its ends (along) and its sides (across): as far as
        /// a triangle of the terrain that begins in the work can reach, so all of the work is level. The setting
        /// decalMargin, if set, wins.
        /// </summary>
        public void DecalMargin(CelestialBody body, out double along, out double across)
        {
            along = across = FootholdSettings.decalMargin;
            PQS pqs = body?.pqsController;
            if (FootholdSettings.decalMargin <= 0d && pqs != null)
            {
                TriangleReach(latitude, longitude, heading, pqs.radius, pqs.maxLevel, out along, out across);
                along *= 1.03d;
                across *= 1.03d;
            }
        }

        /// <summary>
        /// The ground the finished work changes: the decal's rectangle (the work plus DecalMargin on each side, as
        /// the chosen height map has it) and one terrain triangle beyond it, where the ground slopes from a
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
            double along = 0d, across = 0d;
            if (body.pqsController is PQS pqs)
            {
                TriangleReach(latitude, longitude, heading, pqs.radius, pqs.maxLevel, out along, out across);
            }
            halfLength = side * double.Parse(percent[turned ? 1 : 0]) / 200d + along;
            halfWidth = side * double.Parse(percent[turned ? 0 : 1]) / 200d + across;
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
            work.decalNames.AddRange(node.GetValues("decal"));
            work.slabUuid = node.GetValue("slab");
            return work;
        }
    }
}
