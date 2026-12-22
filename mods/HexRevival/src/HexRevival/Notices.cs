using System.Collections.Generic;
using UnityEngine;

namespace HexRevival
{
    /// <summary>Short messages shown at the top of the screen for a few seconds (rewards, levels).</summary>
    public class Notices : MonoBehaviour
    {
        private const float Duration = 6f;
        private static readonly List<KeyValuePair<float, string>> s_Lines = new List<KeyValuePair<float, string>>();

        public static void Show(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            s_Lines.Add(new KeyValuePair<float, string>(Time.realtimeSinceStartup + Duration, text));
            Debug.Log("[HexRevival] [Notice] " + text);
        }

        private void OnGUI()
        {
            s_Lines.RemoveAll(l => l.Key < Time.realtimeSinceStartup);
            if (s_Lines.Count == 0) return;
            float S = GameSkin.Scale;
            GUI.depth = -950;
            float w = 640 * S, pad = 12 * S;
            float y = 80 * S;
            GUIStyle style = GameSkin.Style("title", 18, GameSkin.Gold, TextAnchor.MiddleCenter, true);
            foreach (KeyValuePair<float, string> l in s_Lines)
            {
                // A long text takes several lines (it was cut on both sides).
                float h = Mathf.Max(34 * S, style.CalcHeight(new GUIContent(l.Value), w - 2 * pad) + 8 * S);
                Rect r = new Rect((Screen.width - w) / 2f, y, w, h);
                GUI.DrawTexture(r, GameSkin.Solid(new Color(0, 0, 0, 0.7f)));
                GameSkin.Label(new Rect(r.x + pad, r.y, w - 2 * pad, h), l.Value, style);
                y += h + 4 * S;
            }
        }
    }
}
