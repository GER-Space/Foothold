using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using KSP.UI;
using KSP.UI.Screens;
using TMPro;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Colonist applicants while the Astronaut Complex is open. For now a small window beside it; the tab inside the
    /// Astronaut Complex follows once its layout is known (DumpHierarchy writes it to KSP.log once per game start).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class AstronautComplexColonists : MonoBehaviour
    {
        private bool open = false;
        private AstronautComplex complex;
        private List<ProtoCrewMember> applicants;
        private Rect window = new Rect(20, 120, 360, 100);
        private Vector2 scroll;
        private readonly int windowId = "Foothold.Colonists".GetHashCode();
        private static bool dumped = false;

        private void Start()
        {
            GameEvents.onGUIAstronautComplexSpawn.Add(OnSpawn);
            GameEvents.onGUIAstronautComplexDespawn.Add(OnDespawn);
            if (HighLogic.CurrentGame != null)
            {
                ColonistRecruitment.FixStockApplicants();
            }
        }

        private void OnDestroy()
        {
            GameEvents.onGUIAstronautComplexSpawn.Remove(OnSpawn);
            GameEvents.onGUIAstronautComplexDespawn.Remove(OnDespawn);
        }

        private void OnSpawn()
        {
            open = true;
            applicants = null;
            StartCoroutine(FindComplex());
        }

        private void OnDespawn()
        {
            open = false;
            complex = null;
        }

        private System.Collections.IEnumerator FindComplex()
        {
            // the Astronaut Complex builds its lists in Start
            yield return null;
            yield return null;
            complex = FindObjectOfType<AstronautComplex>();
            if (complex != null && !dumped)
            {
                dumped = true;
                DumpHierarchy(complex.transform);
            }
        }

        private void OnGUI()
        {
            if (!open || FootholdScenario.Instance == null)
            {
                return;
            }
            GUI.skin = HighLogic.Skin;
            window = GUILayout.Window(windowId, window, DrawWindow, "Colonists", GUILayout.Width(360));
        }

        private void DrawWindow(int id)
        {
            if (applicants == null)
            {
                applicants = ColonistRecruitment.Applicants();
            }
            float price = ColonistRecruitment.Price;
            GUILayout.Label(price > 0f ? "Price: " + price.ToString("N0") + " funds (no crew limit)" : "Free (no crew limit)");
            string reason = ColonistRecruitment.CannotHire();
            if (reason != null)
            {
                GUILayout.Label("<color=#ff9040>" + reason + "</color>");
            }
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(300));
            foreach (ProtoCrewMember applicant in applicants.ToArray())
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(applicant.name + "  (courage " + (applicant.courage * 100f).ToString("0") + ", stupidity " + (applicant.stupidity * 100f).ToString("0") + ")", GUILayout.Width(250));
                GUI.enabled = reason == null;
                if (GUILayout.Button("Hire", GUILayout.Width(60)) && ColonistRecruitment.Hire(applicant))
                {
                    applicants = null;
                    RefreshComplex();
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        /// <summary>The Astronaut Complex's crew lists and counts, after hiring</summary>
        private void RefreshComplex()
        {
            if (complex == null)
            {
                return;
            }
            Traverse traverse = Traverse.Create(complex);
            traverse.Method("CreateAvailableList").GetValue();
            traverse.Method("UpdateCrewCounts").GetValue();
        }


        /// <summary>The Astronaut Complex's objects, components and texts, to KSP.log (for building its Colonists tab)</summary>
        private static void DumpHierarchy(Transform root)
        {
            StringBuilder text = new StringBuilder("Foothold: Astronaut Complex layout\n");
            Dump(root, 0, text);
            Debug.Log(text.ToString());
        }

        private static void Dump(Transform t, int depth, StringBuilder text)
        {
            if (depth > 14)
            {
                return;
            }
            text.Append(' ', depth * 2).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (inactive)").Append(" [");
            foreach (Component component in t.GetComponents<Component>())
            {
                if (component != null && !(component is Transform))
                {
                    text.Append(component.GetType().Name).Append(' ');
                }
            }
            text.Append(']');
            RectTransform rect = t as RectTransform;
            if (rect != null)
            {
                text.Append(" rect ").Append(rect.rect.width.ToString("0")).Append('x').Append(rect.rect.height.ToString("0"))
                    .Append(" at ").Append(rect.anchoredPosition.x.ToString("0")).Append(',').Append(rect.anchoredPosition.y.ToString("0"));
            }
            TextMeshProUGUI tmp = t.GetComponent<TextMeshProUGUI>();
            if (tmp != null)
            {
                text.Append(" text \"").Append(tmp.text.Replace("\n", " ")).Append('"');
            }
            text.Append('\n');
            // the crew lists repeat one item per kerbal: show only the first two
            int shown = 0;
            foreach (Transform child in t)
            {
                if (t.GetComponent<UIList>() == null && t.parent?.GetComponent<UIList>() == null || shown++ < 2)
                {
                    Dump(child, depth + 1, text);
                }
            }
        }
    }
}
