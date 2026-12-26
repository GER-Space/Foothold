using System.Collections.Generic;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// The shape of a scaffold around a construction site, in the static's frame (y up): two rows of poles along the
    /// outline with a deck of steel grating, rails and a toe board on every level, braces next to the corners, ladders,
    /// and a tent roof of tarpaulin on lattice trusses with a vented cap in the middle. The frame is complete from the
    /// start; the safety net outside climbs up with the work (Net). Only vectors and lists, no Unity objects, so
    /// tools/scaffold can draw it outside of KSP.
    /// </summary>
    public class ScaffoldModel
    {
        /// <summary>Vertices and triangles of one material</summary>
        public class Part
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector3> normals = new List<Vector3>();
            public readonly List<Vector2> uvs = new List<Vector2>();
            public readonly List<int> triangles = new List<int>();

            private int Add(Vector3 position, Vector3 normal, Vector2 uv)
            {
                vertices.Add(position);
                normals.Add(normal);
                uvs.Add(uv);
                return vertices.Count - 1;
            }

            /// <summary>A triangle that faces the side its vertices' normals point to (turned: the other side)</summary>
            private void Face(int a, int b, int c, bool turned = false)
            {
                Vector3 facing = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                bool right = Vector3.Dot(facing, normals[a] + normals[b] + normals[c]) >= 0f;
                triangles.Add(a);
                triangles.Add(right != turned ? b : c);
                triangles.Add(right != turned ? c : b);
            }

            /// <summary>A round pole or pipe</summary>
            public void Tube(Vector3 a, Vector3 b, float radius, int sides = 6)
            {
                Vector3 along = (b - a).normalized;
                Vector3 x = Vector3.Cross(along, Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized, y = Vector3.Cross(along, x);
                int first = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float angle = 2f * Mathf.PI * i / sides;
                    Vector3 n = x * Mathf.Cos(angle) + y * Mathf.Sin(angle);
                    Add(a + n * radius, n, Vector2.zero);
                    Add(b + n * radius, n, Vector2.zero);
                }
                for (int i = 0; i < sides; i++)
                {
                    int p = first + 2 * i, q = first + 2 * ((i + 1) % sides);
                    Face(p, q, p + 1);
                    Face(q, q + 1, p + 1);
                }
            }

            /// <summary>Four corners in order around, facing normal; the texture in meters (u along a-b)</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float texture = 1f)
            {
                Vector3 u = (b - a).normalized, v = Vector3.Cross(normal, u);
                float sign = Vector3.Dot(v, d - a) < 0f ? -1f : 1f;
                int first = vertices.Count;
                foreach (Vector3 p in new[] { a, b, c, d })
                {
                    Add(p, normal, new Vector2(Vector3.Dot(p - a, u), sign * Vector3.Dot(p - a, v)) / texture);
                }
                Face(first, first + 1, first + 2);
                Face(first, first + 2, first + 3);
            }

            /// <summary>A bar from a to b (their middle line), width sideways, height upwards</summary>
            public void Bar(Vector3 a, Vector3 b, float width, float height)
            {
                Vector3 along = (b - a).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, along).normalized, up = Vector3.Cross(along, side);
                Vector3 s = side * (width / 2f), h = up * (height / 2f);
                Quad(a - s + h, b - s + h, b + s + h, a + s + h, up);
                Quad(a - s - h, b - s - h, b + s - h, a + s - h, -up);
                Quad(a + s - h, b + s - h, b + s + h, a + s + h, side);
                Quad(a - s - h, b - s - h, b - s + h, a - s + h, -side);
                Quad(a - s - h, a + s - h, a + s + h, a - s + h, -along);
                Quad(b - s - h, b + s - h, b + s + h, b - s + h, along);
            }

            /// <summary>
            /// A smooth sheet through a grid of points (rows of the same length), seen from the side of facing; inside:
            /// seen from the other side, but lit like the outside, the way light comes through cloth
            /// </summary>
            public void Sheet(Vector3[][] rows, Vector2[][] uv, Vector3 facing, bool inside)
            {
                int first = vertices.Count, n = rows[0].Length;
                for (int i = 0; i < rows.Length; i++)
                {
                    for (int j = 0; j < n; j++)
                    {
                        Vector3 down = rows[Mathf.Min(i + 1, rows.Length - 1)][j] - rows[Mathf.Max(i - 1, 0)][j];
                        Vector3 over = rows[i][Mathf.Min(j + 1, n - 1)] - rows[i][Mathf.Max(j - 1, 0)];
                        Vector3 normal = Vector3.Cross(down, over).normalized;
                        Add(rows[i][j], Vector3.Dot(normal, facing) < 0f ? -normal : normal, uv[i][j]);
                    }
                }
                for (int i = 0; i + 1 < rows.Length; i++)
                {
                    for (int j = 0; j + 1 < n; j++)
                    {
                        int a = first + i * n + j;
                        Face(a, a + 1, a + n, inside);
                        Face(a + 1, a + n + 1, a + n, inside);
                    }
                }
            }
        }

        public const float Lift = 2f;               // from one level to the next (m)
        private const float clearance = 1f;         // at least this much air between the building's top and the eaves
        private const float minEaves = 4f;          // even around a flat building one can stand under the roof
        private const float rowDistance = 1.1f;     // between the outer and the inner row of poles
        private const float netDistance = 0.14f;    // the net hangs outside of the outer row
        private const float valance = 0.75f;        // the coloured skirt around the eaves (narrower on a small site)
        private const float cloth = 0.02f;          // between the two sides of a cloth

        /// <summary>Pipes, decks (grating), toe boards, the roof from above, from below, its skirt on both sides, warning lamps</summary>
        public readonly Part steel = new Part(), deck = new Part(), boards = new Part(), roof = new Part(), lining = new Part(),
            skirt = new Part(), skirtInside = new Part(), lamps = new Part();

        /// <summary>Levels up to the eaves, and the height of the eaves and of the roof's top above the static's origin</summary>
        public readonly int levels;
        public readonly float eaves, top;

        private readonly Vector2[] outer;
        private readonly float floor;
        private float slope;                        // the roof's rise per meter: steeper on a small site, so a big tent isn't a tower

        /// <summary>
        /// outline: a convex outline (x, z) of the site, floor: the height the poles stand on,
        /// buildingTop: how high the finished building is
        /// </summary>
        public ScaffoldModel(IList<Vector2> outline, float floor, float buildingTop)
        {
            this.floor = floor;
            outer = new Vector2[outline.Count];
            outline.CopyTo(outer, 0);
            levels = Mathf.CeilToInt(Mathf.Max(minEaves, buildingTop - floor + clearance) / Lift - 0.001f);
            eaves = floor + levels * Lift;

            Vector2 center = Vector2.zero;
            foreach (Vector2 p in outer)
            {
                center += p / outer.Length;
            }
            float reach = float.MaxValue;           // from the center to the closest side
            for (int k = 0; k < outer.Length; k++)
            {
                reach = Mathf.Min(reach, Vector2.Dot(outer[k] - center, Outward(outer, k, center)));
            }
            Frame(center, reach);
            top = Roof(center, reach);
        }

        private static Vector3 At(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        /// <summary>The direction out of side k (from corner k to the next)</summary>
        private static Vector2 Outward(Vector2[] polygon, int k, Vector2 center)
        {
            Vector2 a = polygon[k], b = polygon[(k + 1) % polygon.Length], d = (b - a).normalized;
            Vector2 n = new Vector2(d.y, -d.x);
            return Vector2.Dot(n, a - center) < 0f ? -n : n;
        }

        /// <summary>The polygon with every side moved outwards by distance (negative: inwards)</summary>
        private static Vector2[] Grow(Vector2[] polygon, float distance, Vector2 center)
        {
            int n = polygon.Length;
            Vector2[] grown = new Vector2[n];
            for (int k = 0; k < n; k++)
            {
                // the corner where the moved sides before and after it meet
                Vector2 u = Outward(polygon, (k + n - 1) % n, center), v = Outward(polygon, k, center);
                grown[k] = polygon[k] + (u + v) * (distance / (1f + Vector2.Dot(u, v)));
            }
            return grown;
        }

        private void Frame(Vector2 center, float reach)
        {
            int n = outer.Length;
            Vector2[] inner = Grow(outer, -rowDistance, center);
            float pole = Mathf.Lerp(0.055f, 0.09f, reach / 40f), pipe = pole * 0.75f;
            for (int k = 0; k < n; k++)
            {
                Vector2 a = outer[k], b = outer[(k + 1) % n], c = inner[k], d = inner[(k + 1) % n];
                Vector2 outward = Outward(outer, k, center), along = (b - a).normalized;
                float side = Vector2.Distance(a, b);
                int bays = Mathf.Max(1, Mathf.RoundToInt(side / Mathf.Clamp(side / 9f, 2.2f, 4.5f)));
                for (int i = 0; i < bays; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, (float)i / bays), q = Vector2.Lerp(c, d, (float)i / bays);
                    foreach (Vector2 foot in new[] { p, q })
                    {
                        steel.Tube(At(foot, floor), At(foot, eaves), pole);
                        steel.Bar(At(foot - along * 0.16f, floor + 0.03f), At(foot + along * 0.16f, floor + 0.03f), 0.32f, 0.06f);
                    }
                    for (int level = 1; level <= levels; level++)
                    {
                        steel.Tube(At(p, floor + level * Lift - 0.1f), At(q, floor + level * Lift - 0.1f), pipe, 4);
                    }
                }
                for (int level = 1; level <= levels; level++)
                {
                    float y = floor + level * Lift;
                    steel.Tube(At(a, y - 0.1f), At(b, y - 0.1f), pipe);
                    steel.Tube(At(c, y - 0.1f), At(d, y - 0.1f), pipe);
                    if (level == levels)
                    {
                        break;      // the eaves: the roof stands on it
                    }
                    Vector2 inwards = -outward * (rowDistance / 2f);
                    Vector2 corner = along * (rowDistance * 0.5f * Mathf.Abs(Vector2.Dot((c - a).normalized, along)));
                    deck.Bar(At(a + inwards + corner, y), At(b + inwards - corner, y), rowDistance - 0.16f, 0.06f);
                    boards.Bar(At(a - outward * 0.09f, y + 0.12f), At(b - outward * 0.09f, y + 0.12f), 0.04f, 0.2f);
                    steel.Tube(At(a, y + 0.55f), At(b, y + 0.55f), pipe * 0.8f, 4);
                    steel.Tube(At(a, y + 1.05f), At(b, y + 1.05f), pipe * 0.8f);
                    steel.Tube(At(c, y + 1.05f), At(d, y + 1.05f), pipe * 0.8f, 4);
                }
                // braces in the bays at both corners, zigzag up; the ground between them is free to drive in
                for (int level = 0; level < levels; level++)
                {
                    float y = floor + level * Lift;
                    float t0 = level % 2 == 0 ? 0f : 1f / bays, t1 = 1f / bays - t0;
                    foreach (bool far in new[] { false, true })
                    {
                        Vector2 from = Vector2.Lerp(a, b, far ? 1f - t0 : t0), to = Vector2.Lerp(a, b, far ? 1f - t1 : t1);
                        steel.Tube(At(from, y + 0.05f) + At(outward * pole, 0f), At(to, y + Lift - 0.1f) + At(outward * pole, 0f), pipe * 0.8f, 4);
                    }
                }
                if (k % 3 == 0)
                {
                    Ladders(Vector2.Lerp((a + c) / 2f, (b + d) / 2f, bays < 3 ? 0.5f : 1.5f / bays), along, outward);
                }
                // a warning lamp on every corner
                float size = Mathf.Lerp(0.1f, 0.3f, reach / 34f);
                Vector3 lamp = At(a + (a - center).normalized * (pole + size / 2f), floor + (levels - 1) * Lift + 1.25f), half = At(along * (size / 2f), 0f);
                lamps.Bar(lamp - half, lamp + half, size, size * 1.3f);
            }
        }

        /// <summary>Ladders from level to level at a spot between the rows, leaning to one side and the other</summary>
        private void Ladders(Vector2 spot, Vector2 along, Vector2 outward)
        {
            for (int level = 0; level + 1 < levels; level++)
            {
                float lean = level % 2 == 0 ? 0.35f : -0.35f;
                Vector3 foot = At(spot - along * lean, floor + level * Lift), head = At(spot + along * lean, floor + (level + 1) * Lift + 0.9f);
                Vector3 half = At(outward * 0.2f, 0f);
                boards.Tube(foot - half, head - half, 0.03f, 4);
                boards.Tube(foot + half, head + half, 0.03f, 4);
                for (float t = 0.08f; t < 0.98f; t += 0.11f)
                {
                    Vector3 rung = Vector3.Lerp(foot, head, t);
                    boards.Tube(rung - half, rung + half, 0.02f, 4);
                }
            }
        }

        /// <summary>
        /// The tent: trusses from the eaves up to a ring around the middle, the tarpaulin in bays between them, a bit
        /// blown up; a cap over the ring with a gap for the air. Returns the height of its top
        /// </summary>
        private float Roof(Vector2 center, float reach)
        {
            int n = outer.Length;
            slope = Mathf.Lerp(0.24f, 0.12f, reach / 34f);
            float depth = Mathf.Clamp(reach * 0.03f, 0.35f, 1f), pipe = Mathf.Lerp(0.04f, 0.08f, reach / 40f);
            Vector2[] eave = Grow(outer, 0.3f, center);
            float ringShare = Mathf.Max(0.12f, Mathf.Min(0.25f, 0.9f / reach)), hem = Mathf.Lerp(0.35f, valance, reach / 15f);
            float back = 0.15f / reach;             // the trusses and the pipe at the edge stay behind the skirt
            float eaveY = eaves + depth, ringY = eaveY + (reach + 0.3f) * (1f - ringShare) * slope;
            Vector3 middle = At(center, 0f);
            Vector2 Ring(Vector2 p, float share) => center + (p - center) * share;

            for (int k = 0; k < n; k++)
            {
                Vector2 a = eave[k], b = eave[(k + 1) % n], outward = Outward(eave, k, center);
                float side = Vector2.Distance(a, b);
                int bays = Mathf.Max(1, Mathf.RoundToInt(side / 10f)) * 2;
                bool everyLine = side < 14f;
                Vector3 facing = (At(outward * slope, 1f)).normalized;
                Vector2[] low = new Vector2[bays + 1], high = new Vector2[bays + 1];
                for (int j = 0; j <= bays; j++)
                {
                    low[j] = Vector2.Lerp(a, b, (float)j / bays);
                    high[j] = Ring(low[j], ringShare);
                    if (j < bays && (everyLine || j % 2 == 0))
                    {
                        Truss(At(Ring(low[j], 1f - back), eaves), At(high[j], ringY - depth), depth, pipe);
                    }
                }
                // purlins across the trusses, the ring in the middle, the edge the skirt hangs on
                float run = (reach + 0.3f) * (1f - ringShare);
                int purlins = Mathf.Max(1, Mathf.RoundToInt(run / 4.5f));
                for (int i = 0; i <= purlins; i++)
                {
                    float share = Mathf.Lerp(1f - back, ringShare, (float)i / purlins), y = Mathf.Lerp(eaveY, ringY, (float)i / purlins) - pipe;
                    steel.Tube(At(Ring(a, share), y), At(Ring(b, share), y), pipe * 0.8f, 4);
                }
                steel.Tube(At(Ring(a, ringShare), ringY - depth), At(Ring(b, ringShare), ringY - depth), pipe);

                const int across = 6, up = 8;
                for (int j = 0; j < bays; j++)
                {
                    Vector3[][] rows = new Vector3[up + 1][];
                    Vector2[][] uv = new Vector2[up + 1][];
                    for (int i = 0; i <= up; i++)
                    {
                        float t = (float)i / up;
                        Vector3 left = Vector3.Lerp(At(low[j], eaveY), At(high[j], ringY), t), right = Vector3.Lerp(At(low[j + 1], eaveY), At(high[j + 1], ringY), t);
                        float blown = Vector3.Distance(left, right) * 0.05f * Mathf.Min(1f, Mathf.Min(t, 1f - t) * 5f);
                        rows[i] = new Vector3[across + 1];
                        uv[i] = new Vector2[across + 1];
                        for (int s = 0; s <= across; s++)
                        {
                            float x = (float)s / across;
                            rows[i][s] = Vector3.Lerp(left, right, x) + facing * (0.05f + blown * 4f * x * (1f - x));
                            uv[i][s] = new Vector2(x, t * run / 5f);
                        }
                    }
                    roof.Sheet(rows, uv, facing, false);
                    foreach (Vector3[] row in rows)
                    {
                        for (int s = 0; s < row.Length; s++)
                        {
                            row[s] -= facing * cloth;
                        }
                    }
                    lining.Sheet(rows, uv, facing, true);
                }
                // the skirt around the eaves
                Vector3 o = At(outward, 0f), h = Vector3.up * (eaveY + 0.06f), l = Vector3.up * (eaveY + 0.06f - hem);
                skirt.Quad(At(a, 0f) + h, At(b, 0f) + h, At(b, 0f) + l, At(a, 0f) + l, o, 5f);
                skirtInside.Quad(At(a, 0f) + h - o * cloth, At(b, 0f) + h - o * cloth, At(b, 0f) + l - o * cloth, At(a, 0f) + l - o * cloth, -o, 5f);

                // the cap: a small pyramid over the ring, on posts at its corners
                float capShare = ringShare * 1.35f, gap = Mathf.Clamp(reach * 0.02f, 0.3f, 0.7f);
                float capY = ringY + gap, tip = capY + (reach + 0.3f) * capShare * slope * 1.6f;
                Vector3 capA = At(Ring(a, capShare), capY), capB = At(Ring(b, capShare), capY), peak = middle + Vector3.up * tip;
                Vector3 capNormal = Vector3.Cross(capB - capA, peak - capA).normalized;
                capNormal = capNormal.y < 0f ? -capNormal : capNormal;
                skirt.Quad(capA, capB, (capB + peak * 3f) / 4f, (capA + peak * 3f) / 4f, capNormal, 5f);
                skirt.Quad((capA + peak * 3f) / 4f, (capB + peak * 3f) / 4f, peak, peak, capNormal, 5f);
                Vector3 below = capNormal * cloth;
                skirtInside.Quad(capA - below, capB - below, peak - below, peak - below, -capNormal, 5f);
                steel.Tube(At(Ring(a, ringShare), ringY - depth), At(Ring(a, ringShare), capY + (capShare - ringShare) * reach * slope), pipe);
                steel.Tube(capA, capB, pipe * 0.8f, 4);
                if (k == n - 1)
                {
                    return tip;
                }
            }
            return ringY;
        }

        /// <summary>A flat lattice girder: a pipe from a to b, another one above it, zigzag between them</summary>
        private void Truss(Vector3 a, Vector3 b, float depth, float pipe)
        {
            Vector3 up = Vector3.up * (depth - pipe);
            steel.Tube(a, b, pipe);
            steel.Tube(a + up, b + up, pipe);
            int fields = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / (depth * 1.5f)));
            steel.Tube(a, a + up, pipe * 0.7f, 4);
            for (int i = 0; i < fields; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (float)i / fields), q = Vector3.Lerp(a, b, (i + 0.5f) / fields), r = Vector3.Lerp(a, b, (i + 1f) / fields);
                steel.Tube(p, q + up, pipe * 0.6f, 4);
                steel.Tube(q + up, r, pipe * 0.6f, 4);
            }
        }

        /// <summary>How high the net hangs for that progress (0..1), in steps of half a meter: from the first level up to the eaves</summary>
        public float NetHeight(float progress)
        {
            return Mathf.Floor((eaves - floor - Lift) * Mathf.Clamp01(progress) * 2f + 0.001f) / 2f;
        }

        /// <summary>The safety net outside, that high from the first level up (0: none yet)</summary>
        public Part Net(float height)
        {
            Part net = new Part();
            if (height <= 0f)
            {
                return net;
            }
            Vector2 center = Vector2.zero;
            foreach (Vector2 p in outer)
            {
                center += p / outer.Length;
            }
            Vector2[] line = Grow(outer, netDistance, center);
            for (int k = 0; k < line.Length; k++)
            {
                Vector3 a = At(line[k], floor + Lift), b = At(line[(k + 1) % line.Length], floor + Lift), up = Vector3.up * height;
                Vector3 outward = At(Outward(line, k, center), 0f);
                net.Quad(a, b, b + up, a + up, outward);
                a -= outward * cloth;
                b -= outward * cloth;
                net.Quad(a, b, b + up, a + up, -outward);
            }
            return net;
        }


        // ------------------------------------------------------------------------------------------- textures

        public const int NetSize = 64, TarpSize = 256;

        /// <summary>A meter of the net: close-woven cloth one can look through, with a stronger thread every 25 cm</summary>
        public static Color32[] NetPixels()
        {
            Color32[] pixels = new Color32[NetSize * NetSize];
            for (int y = 0; y < NetSize; y++)
            {
                for (int x = 0; x < NetSize; x++)
                {
                    bool strong = x % 16 == 0 || y % 16 == 0, thread = x % 2 == 0 || y % 2 == 0;
                    pixels[y * NetSize + x] = new Color32(255, 255, 255, (byte)(strong ? 235 : thread ? 150 : 60));
                }
            }
            return pixels;
        }

        /// <summary>A bay of tarpaulin: seams and eyelets at both edges, a weld across, faint folds and stains</summary>
        public static Color32[] TarpPixels()
        {
            Color32[] pixels = new Color32[TarpSize * TarpSize];
            for (int y = 0; y < TarpSize; y++)
            {
                for (int x = 0; x < TarpSize; x++)
                {
                    float u = (float)x / TarpSize, v = (float)y / TarpSize, edge = Mathf.Min(u, 1f - u);
                    float shade = 0.93f + 0.05f * (Smooth(u * 9f, v * 3f, 9, 3) - 0.5f) + 0.05f * (Smooth(u * 24f, v * 24f, 24, 24) - 0.5f);
                    if (edge < 0.035f)
                    {
                        shade *= 0.93f;                                                  // the hem, twice as thick
                    }
                    if (x == 0 || x == TarpSize - 1 || x == 9 || x == TarpSize - 10)
                    {
                        shade *= 0.72f;                                                  // seams
                    }
                    if (y == 0 || y == 5)
                    {
                        shade *= 0.85f;                                                  // the weld
                    }
                    float eyelet = new Vector2((edge - 0.018f) * 5f, ((v * 10f + 0.5f) % 1f - 0.5f) / 10f * 5f).magnitude;
                    if (eyelet < 0.035f)
                    {
                        shade *= 0.45f;
                    }
                    byte c = (byte)(Mathf.Clamp01(shade) * 255f);
                    pixels[y * TarpSize + x] = new Color32(c, c, c, 255);
                }
            }
            return pixels;
        }

        /// <summary>Smooth noise 0..1 that repeats after width × height cells</summary>
        private static float Smooth(float x, float y, int width, int height)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = Mathf.SmoothStep(0f, 1f, x - x0), fy = Mathf.SmoothStep(0f, 1f, y - y0);
            float Value(int i, int j)
            {
                uint h = (uint)((i % width) * 374761393 + (j % height) * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
            return Mathf.Lerp(Mathf.Lerp(Value(x0, y0), Value(x0 + 1, y0), fx), Mathf.Lerp(Value(x0, y0 + 1), Value(x0 + 1, y0 + 1), fx), fy);
        }
    }
}
