using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// On the EVA kerbals (Kerbals.cfg): shows a tool from the kerbal's own inventory (parts with FootholdHandTool) in
    /// its right hand. By itself while the kerbal works on a construction site or on terrain, taking turns with the
    /// tools of the job, or the one chosen with the Hand button. It is only a picture: the tool stays in the
    /// inventory, and it is put away for anything that needs the hand (ladders, flags, seats, KSP's own construction
    /// mode).
    ///
    /// The arm is posed after KSP's animations, by directions in the kerbal's frame, so it needs no animation clips and
    /// works while the kerbal walks. Bones (the same in all of KSP's suits): bn_r_elbow_a01, its parent the upper arm,
    /// and bn_r_mid_a01, the middle finger, with x along the finger, y out of the palm and z away from the thumb.
    /// </summary>
    public class FootholdToolHand : PartModule
    {
        private const string automatic = "auto";
        private const string empty = "none";
        private const float checkInterval = 0.5f;
        private const float workLasts = 2.5f;          // the work loop reports once a second
        private const float toolTurn = 7f;             // seconds with one tool of the job, then the next

        /// <summary>"auto", "none" or the name of a tool part</summary>
        [KSPField(isPersistant = true)]
        public string chosen = automatic;

        /// <summary>Directions of the right arm in the kerbal's frame (x right, y up, z forward)</summary>
        private struct Pose
        {
            public Vector3 upperArm, forearm, thumb;

            public Pose(Vector3 upperArm, Vector3 forearm, Vector3 thumb)
            {
                this.upperArm = upperArm;
                this.forearm = forearm;
                this.thumb = thumb;
            }

            public static Pose Lerp(Pose a, Pose b, float t)
            {
                return new Pose(Vector3.Slerp(a.upperArm.normalized, b.upperArm.normalized, t),
                    Vector3.Slerp(a.forearm.normalized, b.forearm.normalized, t), Vector3.Slerp(a.thumb.normalized, b.thumb.normalized, t));
            }
        }

        // the tool stands up in front of the shoulder, leaning forward a little
        private static readonly Pose carry = new Pose(new Vector3(0.25f, -0.95f, 0.05f), new Vector3(0.22f, -0.30f, 0.93f), new Vector3(0f, 1f, 0.3f));
        // over the shoulder, then down in front
        private static readonly Pose raised = new Pose(new Vector3(0.70f, -0.05f, 0.70f), new Vector3(0.30f, 0.80f, 0.50f), new Vector3(0.20f, 0.45f, -0.85f));
        private static readonly Pose struck = new Pose(new Vector3(0.15f, -0.80f, 0.55f), new Vector3(-0.05f, -0.95f, 0.28f), new Vector3(0f, 0.28f, 0.95f));
        // the drill held forward and down
        private static readonly Pose drilling = new Pose(new Vector3(0.20f, -0.80f, 0.45f), new Vector3(-0.05f, -0.35f, 0.95f), new Vector3(0f, 1f, 0.3f));
        // the blade into the ground in front, then lifted
        private static readonly Pose stabbed = new Pose(new Vector3(0.20f, -0.95f, 0.10f), new Vector3(0f, -0.85f, -0.50f), new Vector3(0f, -0.5f, 0.85f));
        private static readonly Pose lifted = new Pose(new Vector3(0.20f, -0.90f, 0.30f), new Vector3(-0.10f, -0.75f, 0.65f), new Vector3(0f, 0.65f, 0.75f));

        private KerbalEVA kerbal;
        private Transform upperArm, elbow, wrist, hand;
        private bool boneless;

        private GameObject shown;
        private string shownName;
        private FootholdHandTool shownTool;
        private Transform spinner;

        private readonly List<string> carried = new List<string>();
        private string[] workTools;
        private float workUntil = -1f;
        private float workStarted;
        private float nextCheck;
        private float weight;

        /// <summary>Called every second while the kerbal works on a job: it holds that job's tools for a while</summary>
        public static void Works(Vessel eva, string[] tools)
        {
            FootholdToolHand hand = eva != null && eva.rootPart != null ? eva.rootPart.FindModuleImplementing<FootholdToolHand>() : null;
            if (hand == null)
            {
                return;
            }
            if (!hand.Working)
            {
                hand.workStarted = Time.time;
            }
            hand.workTools = tools;
            hand.workUntil = Time.time + workLasts;
        }

        private bool Working => Time.time < workUntil && workTools != null && workTools.Length > 0;

        [KSPEvent(guiActive = true, guiActiveUnfocused = false, guiName = "Hand")]
        public void NextTool()
        {
            FindCarried();
            List<string> choices = new List<string> { automatic };
            choices.AddRange(carried);
            choices.Add(empty);
            chosen = choices[(choices.IndexOf(chosen) + 1) % choices.Count];
            UpdateButton();
            nextCheck = 0f;
        }

        public override void OnStart(StartState state)
        {
            kerbal = part.FindModuleImplementing<KerbalEVA>();
            if (kerbal == null || !HighLogic.LoadedSceneIsFlight)
            {
                enabled = false;
                Events["NextTool"].active = false;
            }
        }

        private void OnDestroy()
        {
            PutAway();
        }

        private void Update()
        {
            if (kerbal == null || !HighLogic.LoadedSceneIsFlight || Time.time < nextCheck)
            {
                return;
            }
            nextCheck = Time.time + checkInterval;
            FindCarried();
            UpdateButton();
            string wanted = HandFree() ? Wanted() : null;
            if (wanted != shownName)
            {
                PutAway();
                if (wanted != null)
                {
                    TakeOut(wanted);
                }
            }
        }

        private string Wanted()
        {
            if (Working && chosen != empty)
            {
                int turn = (int)((Time.time - workStarted) / toolTurn);
                return PartNameOf(workTools[turn % workTools.Length]);
            }
            return chosen != automatic && chosen != empty && carried.Contains(chosen) ? chosen : null;
        }

        /// <summary>KSP turns '_' into '.' in part names (PartLoader)</summary>
        private static string PartNameOf(string name) => name.Replace('_', '.');

        private void FindCarried()
        {
            carried.Clear();
            ModuleInventoryPart inventory = part.FindModuleImplementing<ModuleInventoryPart>();
            if (inventory?.storedParts == null)
            {
                return;
            }
            foreach (StoredPart stored in inventory.storedParts.Values)
            {
                if (stored != null && !stored.IsEmpty && !carried.Contains(stored.partName) && ToolOf(stored.partName) != null)
                {
                    carried.Add(stored.partName);
                }
            }
        }

        private static FootholdHandTool ToolOf(string partName)
        {
            Part prefab = PartLoader.getPartInfoByName(partName)?.partPrefab;
            return prefab != null ? prefab.FindModuleImplementing<FootholdHandTool>() : null;
        }

        private void UpdateButton()
        {
            BaseEvent button = Events["NextTool"];
            button.active = carried.Count > 0;
            button.guiName = "Hand: " + (chosen == empty ? "empty" :
                chosen != automatic && carried.Contains(chosen) ? PartLoader.getPartInfoByName(chosen).title : "tools when working");
        }

        /// <summary>Standing, walking, running, hopping or floating, and nothing else going on with the hands</summary>
        private bool HandFree()
        {
            KFSMState state = kerbal.fsm?.CurrentState;
            if (state == null || kerbal.isRagdoll || kerbal.OnALadder || kerbal.InConstructionMode)
            {
                return false;
            }
            return state == kerbal.st_idle_gr || state == kerbal.st_idle_b_gr || state == kerbal.st_idle_fl || state == kerbal.st_heading_acquire ||
                state == kerbal.st_walk_acd || state == kerbal.st_walk_fps || state == kerbal.st_run_acd || state == kerbal.st_run_fps ||
                state == kerbal.st_bound_gr_acd || state == kerbal.st_bound_gr_fps || state == kerbal.st_bound_fl ||
                state == kerbal.st_jump || state == kerbal.st_land;
        }

        // ------------------------------------------------------------ the tool

        private void TakeOut(string partName)
        {
            // remembered also when it can't be shown: it isn't tried again and again
            shownName = partName;
            FootholdHandTool tool = ToolOf(partName);
            Transform model = tool != null ? tool.transform.Find("model") : null;
            if (model == null || !FindBones())
            {
                return;
            }
            shownTool = tool;
            shown = Instantiate(model.gameObject);
            shown.name = "Foothold tool " + partName;
            foreach (Collider collider in shown.GetComponentsInChildren<Collider>(true))
            {
                // at once: it would push the kerbal around
                DestroyImmediate(collider);
            }
            foreach (Transform t in shown.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = hand.gameObject.layer;
            }
            spinner = tool.spinTransform.Length > 0 ? FindBelow(shown.transform, tool.spinTransform) : null;

            Transform s = shown.transform;
            s.SetParent(hand, false);
            Vector3 scale = hand.lossyScale;
            Vector3 unscale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            Quaternion rotation = Quaternion.Euler(tool.gripRotation);
            s.localScale = Vector3.Scale(model.localScale, unscale);
            s.localRotation = rotation;
            s.localPosition = Vector3.Scale(tool.palmOffset - rotation * tool.gripPosition, unscale);
            shown.SetActive(true);
        }

        private void PutAway()
        {
            if (shown != null)
            {
                Destroy(shown);
            }
            shown = null;
            shownName = null;
            shownTool = null;
            spinner = null;
        }

        private bool FindBones()
        {
            if (hand != null && upperArm != null)
            {
                return true;
            }
            if (boneless)
            {
                return false;
            }
            hand = FindBelow(transform, "bn_r_mid_a01");
            elbow = FindBelow(transform, "bn_r_elbow_a01");
            // helper bones may sit at the elbow itself: the upper arm starts at the first bone that is somewhere else
            upperArm = elbow != null ? elbow.parent : null;
            while (upperArm != null && upperArm != transform && (upperArm.position - elbow.position).magnitude < 0.02f)
            {
                upperArm = upperArm.parent;
            }
            wrist = hand != null ? hand.parent : null;
            if (hand == null || upperArm == null || upperArm == transform || !hand.IsChildOf(elbow))
            {
                boneless = true;
                hand = null;
                Log.Normal("Tools in hand: no arm bones found in " + part.partInfo?.name);
                return false;
            }
            return true;
        }

        private static Transform FindBelow(Transform root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        }

        // ------------------------------------------------------------ the arm

        private void LateUpdate()
        {
            if (shown == null || hand == null)
            {
                weight = 0f;
                return;
            }
            if (!HandFree())
            {
                // falling over, grabbing a ladder: at once, not at the next check
                PutAway();
                weight = 0f;
                nextCheck = 0f;
                return;
            }
            weight = Mathf.MoveTowards(weight, 1f, Time.deltaTime * 3f);
            Pose pose = Working ? WorkPose(Time.time - workStarted) : carry;
            Apply(pose, Mathf.SmoothStep(0f, 1f, weight));
            if (spinner != null && Working)
            {
                spinner.Rotate(shown.transform.right, 1400f * Time.deltaTime, Space.World);
            }
        }

        private Pose WorkPose(float time)
        {
            switch (shownTool.motion)
            {
                case "Drill":
                    // pushes, eases off, and trembles
                    Pose push = Pose.Lerp(carry, drilling, 0.75f + 0.25f * Mathf.Sin(time * 1.6f));
                    push.forearm += new Vector3(Mathf.Sin(time * 61f), Mathf.Sin(time * 53f), 0f) * 0.012f;
                    return push;
                case "Dig":
                    return Stroke(stabbed, lifted, Mathf.Repeat(time / 2.4f, 1f), 0.45f, 0.70f);
                default:
                    return Stroke(struck, raised, Mathf.Repeat(time / 1.3f, 1f), 0.60f, 0.72f);
            }
        }

        /// <summary>From low up to high until up, back down fast until down, then a rest</summary>
        private static Pose Stroke(Pose low, Pose high, float phase, float up, float down)
        {
            float t;
            if (phase < up)
            {
                t = Mathf.SmoothStep(0f, 1f, phase / up);
            }
            else if (phase < down)
            {
                float fall = (phase - up) / (down - up);
                t = 1f - fall * fall;
            }
            else
            {
                t = 0f;
            }
            return Pose.Lerp(low, high, t);
        }

        private void Apply(Pose pose, float share)
        {
            Transform body = part.transform;
            Vector3 upper = body.TransformDirection(pose.upperArm).normalized;
            Vector3 fore = body.TransformDirection(pose.forearm).normalized;
            Vector3 thumb = Vector3.ProjectOnPlane(body.TransformDirection(pose.thumb), fore).normalized;

            Turn(upperArm, elbow.position - upperArm.position, upper, share);
            Turn(elbow, hand.position - elbow.position, fore, share);
            // the hand straight on the forearm
            Turn(wrist, hand.right, fore, share);
            // then the whole forearm around its axis, until the thumb is where it should be
            Vector3 thumbNow = Vector3.ProjectOnPlane(-hand.forward, fore);
            if (thumbNow.sqrMagnitude > 1e-6f)
            {
                elbow.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(thumbNow, thumb, fore) * share, fore) * elbow.rotation;
            }
        }

        private static void Turn(Transform bone, Vector3 from, Vector3 to, float share)
        {
            bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), share) * bone.rotation;
        }
    }
}
