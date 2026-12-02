using System;
using System.Collections.Generic;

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
        /// <summary>Marked out, waiting for engineers with shovels (construction comes in phase 5)</summary>
        Planned,
        /// <summary>The ground is levelled</summary>
        Done
    }


    /// <summary>
    /// Levelled ground: a square or a strip, flat at one altitude, made of Kerbal Konstructs map decals with the flat
    /// height map (KK API.PlaceMapDecal). A strip is a row of overlapping square decals along its heading, so each
    /// seam lies inside the next decal's flat part. Saved with its decals' names, so it can be removed again.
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
                length = length,
                width = width,
                altitude = altitude ?? TerrainHeight(body, latitude, longitude)
            };
        }


        /// <summary>
        /// Levels the ground: places the decals (save-game decals of the KK group). Phase 5: called when the
        /// engineers finish the work.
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

            double radius = width / 2d;
            foreach (KeyValuePair<double, double> center in DecalCenters(body))
            {
                string name = KerbalKonstructs.API.PlaceMapDecal(bodyName, center.Key, center.Value, radius,
                    KerbalKonstructs.API.FlatHeightMap, null, altitude, 0d, heading, groupName, true, "Foothold_" + id);
                if (name != null)
                {
                    decalNames.Add(name);
                }
            }
            if (decalNames.Count == 0)
            {
                Log.UserWarning("Terrain work " + id + ": no map decal could be placed");
                return false;
            }
            state = TerrainWorkState.Done;
            return true;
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
            state = TerrainWorkState.Planned;
        }


        /// <summary>
        /// Centers (latitude, longitude) of the square decals: one for an area; for a strip a row along the heading,
        /// half a width apart, from one end to the other
        /// </summary>
        private IEnumerable<KeyValuePair<double, double>> DecalCenters(CelestialBody body)
        {
            double spacing = width / 2d;
            double run = Math.Max(0d, length - width);
            int count = (run <= 0d) ? 1 : (int)Math.Ceiling(run / spacing) + 1;
            double step = (count > 1) ? run / (count - 1) : 0d;
            double headingRad = heading * Math.PI / 180d;
            double latRad = latitude * Math.PI / 180d;

            for (int i = 0; i < count; i++)
            {
                double along = -run / 2d + i * step;
                double north = along * Math.Cos(headingRad);
                double east = along * Math.Sin(headingRad);
                double lat = latitude + north / body.Radius * 180d / Math.PI;
                double lon = longitude + east / (body.Radius * Math.Max(0.01d, Math.Cos(latRad))) * 180d / Math.PI;
                yield return new KeyValuePair<double, double>(lat, lon);
            }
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
            foreach (string name in decalNames)
            {
                node.AddValue("decal", name);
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
            work.decalNames.AddRange(node.GetValues("decal"));
            return work;
        }
    }
}
