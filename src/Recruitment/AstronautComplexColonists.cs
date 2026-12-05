using System.Collections.Generic;
using HarmonyLib;
using KSP.Localization;
using KSP.UI;
using KSP.UI.Screens;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Foothold
{
    /// <summary>
    /// A "Colonists" tab in the Astronaut Complex, next to "Applicants". It lists Foothold's colonist applicants with
    /// KSP's own applicant items; the V button hires one for the colonist price (ColonistRecruitment).
    ///
    /// Built from the Astronaut Complex's own objects when it opens:
    ///   VL (left column)
    ///     Info/text          "Next Hire: ..." (nextHireCostField): shows the colonist price while the tab is open
    ///     Tabs               one plain header ("Applicants"): replaced by two tabs cloned from the right column's
    ///                        "Tab Available" toggle (its UIList and events removed), in a new ToggleGroup
    ///     ListAndScrollbar/Panel/VesselScrollRect
    ///       scrollList_applicants   the stock list; scrollList_colonists is added beside it, the ScrollRect
    ///                               shows one of the two
    /// If the layout isn't found (another KSP version, a mod changed it), a small window beside the Astronaut
    /// Complex does the same.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class AstronautComplexColonists : MonoBehaviour
    {
        private AstronautComplex complex;
        private bool fallbackWindow = false;

        // the tab
        private ScrollRect scrollRect;
        private RectTransform applicantsContent;
        private RectTransform colonistsContent;
        private TextMeshProUGUI infoText;
        private Toggle applicantsTab;
        private Toggle colonistsTab;
        private CrewListItem itemPrefab;
        private string colonistInfo;

        // the fallback window
        private List<ProtoCrewMember> applicants;
        private Rect window = new Rect(20, 120, 360, 100);
        private Vector2 scroll;
        private readonly int windowId = "Foothold.Colonists".GetHashCode();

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
            applicants = null;
            StartCoroutine(Setup());
        }

        private void OnDespawn()
        {
            complex = null;
            fallbackWindow = false;
        }

        private System.Collections.IEnumerator Setup()
        {
            // the Astronaut Complex builds its lists in Start
            yield return null;
            yield return null;
            complex = FindObjectOfType<AstronautComplex>();
            if (complex == null || FootholdScenario.Instance == null)
            {
                yield break;
            }
            if (!BuildTab())
            {
                Log.UserWarning("The Astronaut Complex's layout is not as expected: colonists are hired in a window beside it");
                fallbackWindow = true;
            }
        }


        #region tab

        private bool BuildTab()
        {
            Traverse traverse = Traverse.Create(complex);
            UIList applicantList = traverse.Field("scrollListApplicants").GetValue<UIList>();
            TextMeshProUGUI availableTabText = traverse.Field("availableCrewsTabText").GetValue<TextMeshProUGUI>();
            infoText = traverse.Field("nextHireCostField").GetValue<TextMeshProUGUI>();
            itemPrefab = traverse.Field("widgetApplicants").GetValue<CrewListItem>();
            if (applicantList == null || availableTabText == null || infoText == null || itemPrefab == null)
            {
                return false;
            }
            applicantsContent = applicantList.transform as RectTransform;
            scrollRect = applicantsContent?.GetComponentInParent<ScrollRect>();
            Toggle stockTab = availableTabText.GetComponentInParent<Toggle>();
            Transform leftTabs = FindTabs(applicantsContent);
            if (scrollRect == null || stockTab == null || leftTabs == null)
            {
                return false;
            }

            // two tabs like the right column's, instead of the plain "Applicants" header
            foreach (Transform header in leftTabs)
            {
                header.gameObject.SetActive(false);
            }
            ToggleGroup group = leftTabs.gameObject.AddComponent<ToggleGroup>();
            group.allowSwitchOff = false;
            applicantsTab = CloneTab(stockTab, leftTabs, group, Localizer.Format("#autoLOC_900290"));
            colonistsTab = CloneTab(stockTab, leftTabs, group, "Colonists");
            applicantsTab.isOn = true;
            colonistsTab.isOn = false;
            applicantsTab.onValueChanged.AddListener(on => { if (on) ShowApplicants(); });
            colonistsTab.onValueChanged.AddListener(on => { if (on) ShowColonists(); });

            // the colonists' list beside the applicants' list, laid out the same way
            GameObject list = new GameObject("scrollList_colonists", typeof(RectTransform));
            colonistsContent = (RectTransform)list.transform;
            colonistsContent.SetParent(applicantsContent.parent, false);
            colonistsContent.anchorMin = applicantsContent.anchorMin;
            colonistsContent.anchorMax = applicantsContent.anchorMax;
            colonistsContent.pivot = applicantsContent.pivot;
            colonistsContent.anchoredPosition = applicantsContent.anchoredPosition;
            colonistsContent.sizeDelta = applicantsContent.sizeDelta;
            VerticalLayoutGroup stockLayout = applicantsContent.GetComponent<VerticalLayoutGroup>();
            VerticalLayoutGroup layout = list.AddComponent<VerticalLayoutGroup>();
            if (stockLayout != null)
            {
                layout.padding = stockLayout.padding;
                layout.spacing = stockLayout.spacing;
                layout.childAlignment = stockLayout.childAlignment;
                layout.childControlWidth = stockLayout.childControlWidth;
                layout.childControlHeight = stockLayout.childControlHeight;
                layout.childForceExpandWidth = stockLayout.childForceExpandWidth;
                layout.childForceExpandHeight = stockLayout.childForceExpandHeight;
            }
            ContentSizeFitter stockFitter = applicantsContent.GetComponent<ContentSizeFitter>();
            ContentSizeFitter fitter = list.AddComponent<ContentSizeFitter>();
            if (stockFitter != null)
            {
                fitter.horizontalFit = stockFitter.horizontalFit;
                fitter.verticalFit = stockFitter.verticalFit;
            }
            list.SetActive(false);
            return true;
        }

        /// <summary>The "Tabs" object of the column that holds the list</summary>
        private static Transform FindTabs(Transform list)
        {
            for (Transform t = list; t != null; t = t.parent)
            {
                Transform tabs = t.Find("Tabs");
                if (tabs != null)
                {
                    return tabs;
                }
            }
            return null;
        }

        private static Toggle CloneTab(Toggle stockTab, Transform parent, ToggleGroup group, string title)
        {
            GameObject tab = Instantiate(stockTab.gameObject, parent, false);
            tab.name = "Tab " + title;
            tab.SetActive(true);
            // the stock tab switches the right column's lists: none of that on the clone
            UIList list = tab.GetComponent<UIList>();
            if (list != null)
            {
                DestroyImmediate(list);
            }
            Toggle toggle = tab.GetComponent<Toggle>();
            toggle.onValueChanged = new Toggle.ToggleEvent();
            toggle.group = group;
            TextMeshProUGUI text = tab.GetComponentInChildren<TextMeshProUGUI>();
            if (text != null)
            {
                text.text = title;
            }
            return toggle;
        }

        /// <summary>
        /// The Astronaut Complex writes its astronaut price into the Next Hire field again after hiring or funds
        /// changes: while the Colonists tab is open, it shows the colonist price
        /// </summary>
        private void LateUpdate()
        {
            if (complex != null && infoText != null && colonistsContent != null && colonistsContent.gameObject.activeSelf && infoText.text != colonistInfo)
            {
                infoText.text = colonistInfo;
            }
        }

        private void ShowApplicants()
        {
            colonistsContent.gameObject.SetActive(false);
            applicantsContent.gameObject.SetActive(true);
            scrollRect.content = applicantsContent;
            scrollRect.verticalNormalizedPosition = 1f;
            // back to "Next Hire: ..."
            Traverse.Create(complex).Method("UpdateCrewCosts").GetValue();
        }

        private void ShowColonists()
        {
            applicantsContent.gameObject.SetActive(false);
            colonistsContent.gameObject.SetActive(true);
            scrollRect.content = colonistsContent;
            scrollRect.verticalNormalizedPosition = 1f;
            FillColonists();
        }

        private void FillColonists()
        {
            foreach (Transform child in colonistsContent)
            {
                Destroy(child.gameObject);
            }
            string reason = ColonistRecruitment.CannotHire();
            float price = ColonistRecruitment.Price;
            string costLine = price > 0f ? CurrencyModifierQuery.RunQuery(TransactionReasons.CrewRecruited, -price, 0f, 0f).GetCostLine() : "free";
            // "Next Hire: ..." with the colonist price (the stock text again on the Applicants tab)
            colonistInfo = ColonistRecruitment.CanHireHere ? Localizer.Format("#autoLOC_445682", costLine) : "<color=#ff9040>" + reason + "</color>";
            infoText.text = colonistInfo;

            foreach (ProtoCrewMember applicant in ColonistRecruitment.Applicants())
            {
                CrewListItem item = Instantiate(itemPrefab, colonistsContent, false);
                item.SetCrewRef(applicant);
                item.SetName(applicant.name);
                item.SetButton(CrewListItem.ButtonTypes.V);
                ProtoCrewMember kerbal = applicant;
                item.AddButtonInputDelegate((type, clicked) => Hire(kerbal));
                item.SetXP(applicant);
                item.SetStats(applicant);
                item.SetLabel(FootholdSettings.colonistTrait + (price > 0f ? " – " + price.ToString("N0") + " funds" : " – free"));
                item.SetKerbal(applicant, CrewListItem.KerbalTypes.RECRUIT);
                item.SetTooltip(applicant);
                if (reason != null)
                {
                    item.SetButtonEnabled(false, "Can't hire", reason);
                }
            }
        }

        private void Hire(ProtoCrewMember applicant)
        {
            if (!ColonistRecruitment.Hire(applicant))
            {
                return;
            }
            RefreshComplex();
            if (colonistsContent != null && colonistsContent.gameObject.activeSelf)
            {
                FillColonists();
            }
        }

        #endregion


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


        #region fallback window

        private void OnGUI()
        {
            if (!fallbackWindow || complex == null || FootholdScenario.Instance == null)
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

        #endregion
    }
}
