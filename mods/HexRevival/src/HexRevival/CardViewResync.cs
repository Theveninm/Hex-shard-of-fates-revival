using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Game.Shared;
using Game.Shared.Mechanics;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// A troop's card left in the middle of the board, out of its zone, is sent back to its place (UIBattle.MoveCardViewHome).
    ///
    /// Report (ZymmerOP, 2026-11-26): a Vaarician summoned by Cartomancy stayed shown in the middle of the board, enlarged,
    /// for the rest of the match. Reproduced with the dev "forcerandom" (Cartomancy forced to "summon a random troop with
    /// cost 5 or more", the troop to Vaarician, an opposing card in play or in hand): the server has it in the warzone, and
    /// the client too (its cache), but its view stays where the summon put it. It happens only when Vaarician's Deploy
    /// ("put a random opposing card on top of its controller's deck") moves a card while the summon is shown; another
    /// troop summoned the same way, a troop with another Deploy, or a Vaarician cast from the hand go to their place.
    /// Its view stays half-moved: no zone, its warzone as target zone, not moving. The client never moves it again (and
    /// MoveCardViewHome skips the move while the target zone is already home), so here: twice a second in a battle, a card view whose card the client knows in the warzone, outside its home zone
    /// (UIBattle.GetCardViewHome) and at the same place for three checks in a row is moved home.
    /// </summary>
    public static class CardViewResync
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly FieldInfo s_Views = typeof(UIBattle).GetField("m_CardViews", Any);
        private static readonly MethodInfo s_Home = typeof(UIBattle).GetMethod("GetCardViewHome", Any, null, new[] { typeof(GoCardView) }, null);
        private static readonly MethodInfo s_MoveHome = typeof(UIBattle).GetMethod("MoveCardViewHome", Any, null, new[] { typeof(GoCardView) }, null);
        private static readonly PropertyInfo s_Target = typeof(GoCardView).GetProperty("TargetCardZone", Any);

        private static float s_Next;
        /// <summary>Views out of their home zone at the last checks: where they were, and how many checks in a row.</summary>
        private static readonly Dictionary<SessionCardId, KeyValuePair<Vector3, int>> s_Suspect = new Dictionary<SessionCardId, KeyValuePair<Vector3, int>>();

        /// <summary>Dev: "viewinfo &lt;card name&gt;" = where the client shows that card's view, and where its home is.</summary>
        public static string Info(string name)
        {
            UIBattle ub = UIBattle.Instance;
            if (ub == null) return "no battle";
            IDictionary views = s_Views.GetValue(ub) as IDictionary;
            string res = "";
            FieldInfo anims = typeof(UIBattle).GetField("m_CardAnimationManagers", Any);
            IDictionary am = anims != null ? anims.GetValue(ub) as IDictionary : null;
            foreach (DictionaryEntry e in views)
            {
                GoCardView v = e.Value as GoCardView;
                if (v == null || v.Card == null || v.Card.Name == null || v.Card.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GoCardZone home = s_Home.Invoke(ub, new object[] { v }) as GoCardZone;
                object mgr = am != null && am.Contains(v) ? am[v] : null;
                res += e.Key + " " + v.Card.Name + " cli=" + v.Card.Collection + " zone=" + (v.CardZone != null ? v.CardZone.name : "null") + " target=" + (v.TargetCardZone != null ? v.TargetCardZone.name : "null")
                    + " home=" + (home != null ? home.name : "null") + " pos=" + v.transform.position + " scale=" + v.transform.localScale + " parent=" + (v.transform.parent != null ? v.transform.parent.name : "-")
                    + " anim=" + (mgr != null ? mgr.ToString() : "none") + "\n";
            }
            return res.Length > 0 ? res : "no view " + name;
        }

        /// <summary>Every frame (CheatMenu.Update).</summary>
        public static void Tick()
        {
            if (Time.realtimeSinceStartup < s_Next) return;
            s_Next = Time.realtimeSinceStartup + 0.5f;
            UIBattle ub = UIBattle.Instance;
            if (ub == null || s_Views == null || s_Home == null || s_MoveHome == null || s_Target == null) { s_Suspect.Clear(); return; }
            try
            {
                IDictionary views = s_Views.GetValue(ub) as IDictionary;
                if (views == null) return;
                Dictionary<SessionCardId, KeyValuePair<Vector3, int>> now = new Dictionary<SessionCardId, KeyValuePair<Vector3, int>>();
                List<GoCardView> move = new List<GoCardView>();
                foreach (DictionaryEntry e in views)
                {
                    GoCardView v = e.Value as GoCardView;
                    if (v == null || v.Card == null || v.Card.Collection != ECardCollections.Warzone) continue;
                    GoCardZone home = s_Home.Invoke(ub, new object[] { v }) as GoCardZone;
                    if (home == null || v.CardZone == home) continue;
                    // Out of its zone (a move to it started and never ended: Vaarician's case is no zone, its warzone as target)
                    // and not moving: three checks in a row at the same place.
                    SessionCardId id = (SessionCardId)e.Key;
                    Vector3 pos = v.transform.position;
                    KeyValuePair<Vector3, int> before;
                    int n = s_Suspect.TryGetValue(id, out before) && (before.Key - pos).sqrMagnitude < 0.0001f ? before.Value + 1 : 1;
                    now[id] = new KeyValuePair<Vector3, int>(pos, n);
                    if (n >= 3) move.Add(v);
                }
                s_Suspect.Clear();
                foreach (KeyValuePair<SessionCardId, KeyValuePair<Vector3, int>> kv in now) s_Suspect[kv.Key] = kv.Value;
                foreach (GoCardView v in move)
                {
                    Debug.Log("[HexRevival] [CardViewResync] " + v.Card.Name + " moved back to its place (was in " + (v.CardZone != null ? v.CardZone.name : "no zone") + ")");
                    // MoveCardViewHome does nothing but refresh the card when the view's target zone is already its home
                    // (the half-finished move's state): the target is cleared first so that it really moves.
                    s_Target.SetValue(v, null, null);
                    s_MoveHome.Invoke(ub, new object[] { v });
                    s_Suspect.Remove(v.Card.SessionId);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[HexRevival] [CardViewResync] " + ex.Message); s_Next = Time.realtimeSinceStartup + 10f; }
        }
    }
}
