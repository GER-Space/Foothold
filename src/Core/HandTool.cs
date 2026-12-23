using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// On an inventory part: a tool a kerbal on EVA can hold in its hand (FootholdToolHand). The model's handle runs
    /// along its y axis with the working end up; the side it works with (hammer face, drill bit, a shovel's back)
    /// looks along x.
    /// </summary>
    public class FootholdHandTool : PartModule
    {
        /// <summary>Where the hand grips it, in the model (m)</summary>
        [KSPField]
        public Vector3 gripPosition = Vector3.zero;

        /// <summary>Turns the model in the hand (degrees); by default the handle leaves the fist on the thumb's side</summary>
        [KSPField]
        public Vector3 gripRotation = new Vector3(270f, 0f, 0f);

        /// <summary>From the middle finger's knuckle into the palm (m), in the frame of its bone</summary>
        [KSPField]
        public Vector3 palmOffset = new Vector3(0f, 0.045f, 0f);

        /// <summary>How it is worked with: Swing (hammer, pickaxe), Drill or Dig</summary>
        [KSPField]
        public string motion = "Swing";

        /// <summary>A part of the model that turns around x while it works (a drill's bit)</summary>
        [KSPField]
        public string spinTransform = "";

        public override string GetInfo()
        {
            return "A kerbal carrying it on EVA holds it in the hand while working, or whenever you choose it with the kerbal's Hand button.";
        }
    }
}
