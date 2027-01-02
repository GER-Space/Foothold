"""
Pictures of Foothold's KSPedia pages without starting KSP: compiles the mod's page code (src/KSPedia) and the canvas
it draws on (Kerbal Konstructs' src/UIKit/PediaCanvas.cs) with Preview.cs, runs it on the configs in GameData and
photographs the pages with a browser. Fonts differ a little from KSP's.

    python tools/kspedia/preview.py --managed <KSP_x64_Data/Managed> --csc <csc.dll of a .NET SDK>
        --resources <CommunityResourcePack/CommonResources.cfg> --out <folder> [--life-support Built-in]
        [--kk <Kerbal Konstructs checkout, default: Kerbal-Konstructs next to this repo>]

Needs a .NET SDK, and Playwright with Chrome.
"""
import argparse
import glob
import json
import os
import subprocess

from playwright.sync_api import sync_playwright

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SOURCES = ["KSPedia/PediaFacts.cs", "KSPedia/PediaPages.cs", "Config/BuildingDefinition.cs", "Config/FootholdSettings.cs", "LifeSupport/LifeSupport.cs", "Simulation/Days.cs", "Grid/Footprint.cs", "Grid/HexCoord.cs", "Grid/AirlockPlace.cs", "Log.cs"]

parser = argparse.ArgumentParser()
parser.add_argument("--managed", required=True)
parser.add_argument("--csc", required=True)
parser.add_argument("--resources", required=True)
parser.add_argument("--out", required=True)
parser.add_argument("--life-support", default="Built-in")
parser.add_argument("--kk", default=os.path.join(REPO, "..", "Kerbal-Konstructs"))
args = parser.parse_args()
canvas = os.path.join(args.kk, "src", "UIKit", "PediaCanvas.cs")
if not os.path.exists(canvas):
    parser.error("no %s: give the Kerbal Konstructs checkout with --kk" % canvas)
os.makedirs(args.out, exist_ok=True)
for old in glob.glob(os.path.join(args.out, "*.html")):
    os.remove(old)

program = os.path.join(args.out, "Preview.dll")
subprocess.run(["dotnet", args.csc, "-nologo", "-nostdlib", "-noconfig", "-langversion:latest", "-nowarn:CS1701,CS1702,CS0649", "-target:exe", "-out:" + program]
               + ["-r:" + dll for dll in glob.glob(os.path.join(args.managed, "*.dll"))]
               + [os.path.join(REPO, "src", s) for s in SOURCES] + [canvas, os.path.join(REPO, "tools", "kspedia", "Preview.cs")], check=True)
with open(os.path.join(args.out, "Preview.runtimeconfig.json"), "w") as f:
    json.dump({"runtimeOptions": {"tfm": "net8.0", "framework": {"name": "Microsoft.NETCore.App", "version": "8.0.0"}}}, f)
for dll in ("Assembly-CSharp.dll", "Assembly-CSharp-firstpass.dll", "UnityEngine.CoreModule.dll", "UnityEngine.dll"):
    target = os.path.join(args.out, dll)
    if not os.path.exists(target):
        os.symlink(os.path.abspath(os.path.join(args.managed, dll)), target)
names = subprocess.run(["dotnet", program, REPO, args.out, args.life_support, args.resources], check=True, capture_output=True, text=True).stdout.split()

with sync_playwright() as p:
    browser = p.chromium.launch(channel="chrome")
    page = browser.new_page(viewport={"width": 1024, "height": 768})
    for name in names:
        page.goto("file://" + os.path.abspath(os.path.join(args.out, name + ".html")))
        page.screenshot(path=os.path.join(args.out, name + ".png"))
        # text that is higher or wider than its box
        for text in page.evaluate("""() => [...document.querySelectorAll('.t')].filter(t => { const s = t.firstChild.getBoundingClientRect(), b = t.getBoundingClientRect();
                return s.height > b.height + 3 || s.width > b.width + 1 || b.bottom > 769; }).map(t => t.innerText.slice(0, 60))"""):
            print("does not fit on %s: %s" % (name, text))
        print(name)
    browser.close()
