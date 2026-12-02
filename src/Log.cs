using System.Diagnostics;

namespace Foothold
{
    internal static class Log
    {
        internal static void UserInfo(string message)
        {
            UnityEngine.Debug.Log("Foothold: " + message);
        }

        internal static void UserWarning(string message)
        {
            UnityEngine.Debug.LogWarning("Foothold: " + message);
        }

        /// <summary>A message on screen (and in the log)</summary>
        internal static void Screen(string message)
        {
            UnityEngine.Debug.Log("Foothold: " + message);
            ScreenMessages.PostScreenMessage(message, 6f, ScreenMessageStyle.UPPER_CENTER);
        }

        [Conditional("DEBUG")]
        internal static void Normal(string message)
        {
            UnityEngine.Debug.Log("Foothold: " + message);
        }
    }
}
