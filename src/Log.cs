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

        [Conditional("DEBUG")]
        internal static void Normal(string message)
        {
            UnityEngine.Debug.Log("Foothold: " + message);
        }
    }
}
