using System;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>A line of text on the screen for a moment. Switched off the rest of the time.</summary>
    public class Notice : MonoBehaviour
    {
#if !SPT41
        public Notice(IntPtr pointer)
            : base(pointer)
        {
        }
#endif
        internal static Notice Instance;
        private static string _text;
        private static float _visibleUntil;

        internal static void Say(string text)
        {
            if (Instance == null)
            {
                return;
            }

            _text = text;
            _visibleUntil = Time.unscaledTime + 3f;
            Instance.enabled = true;
        }

        private void OnGUI()
        {
            if (Time.unscaledTime < _visibleUntil)
            {
                GUI.Label(new Rect(20, Screen.height * .35f, 700, 40), "<size=22><b>" + _text + "</b></size>");
            }
            else
            {
                enabled = false;
            }
        }
    }
}
