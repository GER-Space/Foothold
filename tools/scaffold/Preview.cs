using System;
using System.Globalization;
using System.IO;
using Foothold;
using UnityEngine;

/// <summary>Writes a scaffold (src/Core/ScaffoldModel.cs) as OBJ files and its textures as raw RGBA, for preview.py</summary>
public static class Preview
{
    // out folder, the base's cells per side (or a and the distance of the sides from the middle in meters: a1.9), floor, the building's top, progress
    public static void Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string folder = args[0];
        string side = args[1];
        float floor = float.Parse(args[2]), top = float.Parse(args[3]), progress = float.Parse(args[4]);
        // like ConstructionVisuals.Outline
        float radius = (side[0] == 'a' ? float.Parse(side.Substring(1)) : int.Parse(side) * 10f * Mathf.Sqrt(3f) / 2f - 1f) / Mathf.Cos(30f * Mathf.Deg2Rad);
        Vector2[] outline = new Vector2[6];
        for (int i = 0; i < 6; i++)
        {
            outline[i] = new Vector2(Mathf.Cos(60f * i * Mathf.Deg2Rad), Mathf.Sin(60f * i * Mathf.Deg2Rad)) * radius;
        }
        ScaffoldModel m = new ScaffoldModel(outline, floor, top);
        int triangles = 0, vertices = 0;
        foreach ((string name, ScaffoldModel.Part part) in new[] { ("steel", m.steel), ("deck", m.deck), ("boards", m.boards), ("roof", m.roof), ("lining", m.lining),
                     ("skirt", m.skirt), ("skirtInside", m.skirtInside), ("lamps", m.lamps), ("net", m.Net(m.NetHeight(progress))) })
        {
            using (StreamWriter w = new StreamWriter(Path.Combine(folder, name + ".obj")))
            {
                // Unity's left-handed y-up frame to Blender's right-handed z-up one: (x, z, y), which turns the faces around
                foreach (Vector3 v in part.vertices) w.WriteLine("v " + v.x + " " + v.z + " " + v.y);
                foreach (Vector2 v in part.uvs) w.WriteLine("vt " + v.x + " " + v.y);
                foreach (Vector3 v in part.normals) w.WriteLine("vn " + v.x + " " + v.z + " " + v.y);
                for (int i = 0; i < part.triangles.Count; i += 3)
                {
                    int a = part.triangles[i] + 1, b = part.triangles[i + 1] + 1, c = part.triangles[i + 2] + 1;
                    w.WriteLine("f " + a + "/" + a + "/" + a + " " + c + "/" + c + "/" + c + " " + b + "/" + b + "/" + b);
                }
            }
            triangles += part.triangles.Count / 3;
            vertices += part.vertices.Count;
        }
        Pixels(Path.Combine(folder, "net.rgba"), ScaffoldModel.NetPixels());
        Pixels(Path.Combine(folder, "tarp.rgba"), ScaffoldModel.TarpPixels());
        Console.WriteLine("side " + side + ": building " + top + " m, eaves " + m.eaves + " m, roof top " + m.top.ToString("0.0") + " m, " + m.levels + " levels, " + vertices + " vertices, " + triangles + " triangles");
    }

    private static void Pixels(string file, Color32[] pixels)
    {
        byte[] bytes = new byte[pixels.Length * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            bytes[4 * i] = pixels[i].r;
            bytes[4 * i + 1] = pixels[i].g;
            bytes[4 * i + 2] = pixels[i].b;
            bytes[4 * i + 3] = pixels[i].a;
        }
        File.WriteAllBytes(file, bytes);
    }
}
