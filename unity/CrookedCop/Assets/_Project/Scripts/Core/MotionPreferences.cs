using UnityEngine;

namespace CrookedCop.Core
{
    public static class MotionPreferences
    {
        public static bool Reduced { get; private set; }

        public static void Refresh()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var animator = new AndroidJavaClass("android.animation.ValueAnimator");
                Reduced = !animator.CallStatic<bool>("areAnimatorsEnabled");
            }
            catch (AndroidJavaException)
            {
                Reduced = false;
            }
#endif
        }
    }
}
