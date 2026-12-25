// Draws Foothold's KSPedia pages outside the game: runs the mod's own page code with the configs in GameData and
// writes one HTML page per screen (preview.py compiles and runs this, and takes the pictures).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Foothold;
using Foothold.KSPedia;
using PediaCanvas = KerbalKonstructs.UIKit.PediaCanvas;

internal class HtmlCanvas : PediaCanvas
{
    private readonly StringBuilder html = new StringBuilder();
    private readonly string gameData, renders;

    public HtmlCanvas(string gameData, string renders)
    {
        this.gameData = gameData;
        this.renders = renders;
    }

    public string Html => "<!doctype html><meta charset=utf-8><style>body{margin:0}div{position:absolute;box-sizing:border-box}" +
        "#page{width:1024px;height:768px;overflow:hidden;font-family:'Noto Sans','Open Sans',sans-serif}.t{display:flex;overflow:visible;line-height:1.36}.t>span{white-space:pre-wrap}</style><div id=page>" + html + "</div>";

    private static string At(float x, float y, float w, float h) => string.Format(CultureInfo.InvariantCulture, "left:{0}px;top:{1}px;width:{2}px;height:{3}px;", x, y, w, h);

    public override void Box(float x, float y, float w, float h, string color) => html.Append("<div style='" + At(x, y, w, h) + "background:#" + color + "'></div>");

    public override void Text(float x, float y, float w, float h, string text, float size, string color, Align align = Align.Left, bool bold = false, bool middle = false)
    {
        string t = System.Text.RegularExpressions.Regex.Replace(text, "(?m)^(.*?)<indent=(\\d+)>(.*)</indent>\n?", "<p style='margin:0;padding-left:$2px;position:relative'><i style='position:absolute;left:0;font-style:normal'>$1</i>$3</p>").Replace("<color=#", "<font color=#").Replace("</color>", "</font>");
        html.Append("<div class=t style='" + At(x, y, w, h) + "color:#" + color + ";font-size:" + size.ToString(CultureInfo.InvariantCulture) + "px;" + (bold ? "font-weight:700;" : "") +
            "align-items:" + (middle ? "center" : "flex-start") + ";justify-content:" + (align == Align.Right ? "flex-end" : align == Align.Center ? "center" : "flex-start") +
            ";text-align:" + align.ToString().ToLowerInvariant() + "'><span>" + t + "</span></div>");
    }

    private void Image(float x, float y, float w, float h, string file) =>
        html.Append("<div style='" + At(x, y, w, h) + (File.Exists(file) ? "background:url(\"file://" + file + "\") center/cover" : "background:#1c2125") + "'></div>");

    public override void Picture(float x, float y, float w, float h, string texture) => Image(x, y, w, h, Path.Combine(gameData, texture + ".png"));

    // in the game a preview by Kerbal Konstructs; here the closest render there is
    public override void Model(float x, float y, float w, float h, string model)
    {
        string key = model.Replace("Foothold_", "").ToLowerInvariant();
        string file = new[] { key, "building_" + key.Substring(0, key.LastIndexOf('_') < 0 ? key.Length : key.LastIndexOf('_')), key.Substring(0, Math.Max(0, key.LastIndexOf('_'))), "runway_light", "landing_pad_perspective" }
            .Where(n => !(n == "runway_light" && !key.Contains("light")) && !(n == "landing_pad_perspective" && !key.Contains("landing")))
            .Select(n => Path.Combine(renders, n + ".png")).FirstOrDefault(File.Exists) ?? "";
        Image(x, y, w, h, file);
    }

    public override void Arrow(float x0, float y0, float x1, float y1, string color)
    {
        double a = Math.Atan2(y1 - y0, x1 - x0) * 180d / Math.PI;
        float length = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        html.Append("<div style='" + At(x0, y0 - 1.25f, length, 2.5f) + "transform-origin:0 50%;transform:rotate(" + a.ToString("0.##", CultureInfo.InvariantCulture) + "deg);background:#" + color +
            "'><div style='right:0;top:-5px;width:0;height:0;border-left:10px solid #" + color + ";border-top:6px solid transparent;border-bottom:6px solid transparent'></div></div>");
    }
}

internal static class Preview
{
    /// <summary>A reader for KSP configs: nodes, values and comments are all it needs</summary>
    private static ConfigNode Read(string file)
    {
        Stack<ConfigNode> open = new Stack<ConfigNode>();
        open.Push(new ConfigNode("root"));
        string name = null;
        foreach (string raw in File.ReadAllLines(file))
        {
            string line = raw.Split(new[] { "//" }, StringSplitOptions.None)[0].Trim();
            if (line == "") continue;
            if (line == "{") { open.Push(open.Peek().AddNode(name)); continue; }
            if (line == "}") { open.Pop(); continue; }
            int eq = line.IndexOf('=');
            if (eq < 0) { name = line; continue; }
            open.Peek().AddValue(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
        }
        return open.Peek();
    }

    private static object Private(Type type, string field) => type.GetField(field, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

    /// <summary>arguments: the repo, the output folder, the life support profile (a word of its name), CRP's CommonResources.cfg</summary>
    private static void Main(string[] args)
    {
        string repo = args[0], output = args[1], profile = args[2];
        string foothold = Path.Combine(repo, "GameData", "Foothold");
        double day = KSPUtil.dateTimeFormatter.Day;      // as LifeSupport.Resolve counts

        foreach (ConfigNode node in Read(Path.Combine(foothold, "LifeSupport.cfg")).GetNodes("FOOTHOLD_LIFE_SUPPORT").Where(n => n.GetValue("name").Contains(profile)))
        {
            typeof(LifeSupport).GetProperty("ProfileName").SetValue(null, node.GetValue("name"));
            var aliases = (Dictionary<string, LifeSupport.Need>)Private(typeof(LifeSupport), "aliases");
            foreach (ConfigNode n in node.GetNodes("NEED"))
            {
                var need = new LifeSupport.Need { resource = n.GetValue("resource") };
                need.perSecond = n.HasValue("perSecond") ? double.Parse(n.GetValue("perSecond"), CultureInfo.InvariantCulture) : double.Parse(n.GetValue("perDay"), CultureInfo.InvariantCulture) / day;
                LifeSupport.Needs.Add(need);
                aliases[n.GetValue("alias")] = need;
            }
        }
        typeof(LifeSupport).GetField("loaded", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, true);
        ConfigNode settings = Read(Path.Combine(foothold, "Settings.cfg")).GetNode("FOOTHOLD_SETTINGS");
        foreach (FieldInfo field in typeof(FootholdSettings).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => settings.HasValue(f.Name) && !f.IsLiteral))
        {
            string value = settings.GetValue(field.Name);
            field.SetValue(null, field.FieldType == typeof(string[]) ? value.Split(',').Select(v => v.Trim()).ToArray() : Convert.ChangeType(value, field.FieldType, CultureInfo.InvariantCulture));
        }
        var byName = (Dictionary<string, BuildingDefinition>)Private(typeof(BuildingDatabase), "byName");
        foreach (ConfigNode node in Read(Path.Combine(foothold, "Buildings", "Buildings.cfg")).GetNodes("FOOTHOLD_BUILDING"))
        {
            BuildingDefinition d = BuildingDefinition.Load(node);
            byName.Add(d.name, d);
        }

        // the facts the game gives
        ConfigNode resources = Read(args[3]);
        PediaFacts.Density = r => resources.GetNodes("RESOURCE_DEFINITION").Where(n => n.GetValue("name") == r).Select(n => double.Parse(n.GetValue("density"), CultureInfo.InvariantCulture)).FirstOrDefault();
        PediaFacts.TechTitle = d => new Dictionary<string, string> { { "generalConstruction", "General Construction" }, { "advConstruction", "Advanced Construction" },
            { "specializedConstruction", "Specialized Construction" } }.TryGetValue(d.techRequired, out string title) ? title : d.techRequired;
        List<ConfigNode> parts = Directory.GetFiles(Path.Combine(foothold, "Parts"), "Foothold_*.cfg", SearchOption.AllDirectories).Select(f => Read(f).GetNode("PART")).ToList();
        PediaFacts.PartTitle = name => parts.Where(p => p.GetValue("name") == name).Select(p => p.GetValue("title")).FirstOrDefault() ?? name;
        PediaFacts.Crate = r => parts.Where(p => p.GetValue("name").EndsWith("Crate")).SelectMany(p => p.GetNodes("RESOURCE")).Where(n => n.GetValue("name") == r)
            .Select(n => double.Parse(n.GetValue("maxAmount"), CultureInfo.InvariantCulture)).DefaultIfEmpty(0d).Max();
        PediaFacts.RigRate = () => 4d;
        PediaFacts.ColonistNeeds = () => LifeSupport.Needs.Select(n => new ResourceAmount(n.resource, n.perSecond * day * FootholdSettings.rationFactor));

        foreach (PediaPage page in PediaPage.All())
        {
            HtmlCanvas canvas = new HtmlCanvas(Path.Combine(repo, "GameData"), Path.Combine(repo, "tools", "models", "renders"));
            page.draw(canvas);
            File.WriteAllText(Path.Combine(output, page.name + ".html"), canvas.Html);
            Console.WriteLine(page.name);
        }
    }
}
