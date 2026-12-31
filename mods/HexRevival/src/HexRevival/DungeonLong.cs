using System;
using System.Collections.Generic;
using System.Reflection;
using Game.Shared;
using Game.Shared.Mechanics;
using Game.Shared.Mechanics.Abilities;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Battle effects that last "until end of dungeon" (the Kraken: Gavine's and Nairne's charge powers, the cards voided
    /// by the Grappling Tentacles), carried from one battle of the run to the next.
    ///
    /// The game does it with its campaign server (Src.Game): at the end of a won battle the session publishes
    /// "endofdungeonabilities", the player's cards still under such effects, each with the abilities on it
    /// (HandleGameplayChallenges); the server handed that list to the next battle (EncounterData.EndOfDungeonAbilities),
    /// which applies the abilities again to those cards (CreateEndOfDungeonAbilities). Here the list is kept with the run
    /// (Dungeons, saved). A lost battle publishes nothing: the list stays as it was.
    ///
    /// The session applies the list at the end of InitEncounter. The local session loads the player's deck through a
    /// request, so its cards do not exist yet at that point: the list is given, and applied, once the game has started.
    /// </summary>
    public static class DungeonLong
    {
        private const BindingFlags NonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo s_Create = typeof(AuthoritativeSessionBase).GetMethod("CreateEndOfDungeonAbilities", NonPublic);
        private static WeakReference s_Applied;

        // Applying the list makes the ability templates ignore the chain and lose their condition, for every later battle:
        // their own values, put back once the effects are applied.
        private class Saved { public AbilityTemplate Template; public bool IgnoresChain; public IAbilityCondition Condition; }
        private static readonly List<Saved> s_Saved = new List<Saved>();

        /// <summary>AuthoritativeSessionBase.CheckStartGame (Harmony postfix).</summary>
        public static void OnCheckStartGame(AuthoritativeSessionBase session)
        {
            StandaloneSession ss = session as StandaloneSession;
            if (ss == null || ss.m_EncounterData == null || ss.m_DecksToLoad != 0) return;
            if (s_Applied != null && s_Applied.Target == session) return;
            s_Applied = new WeakReference(session);
            Restore();
            List<List<ResourceId>> list = Decode(Dungeons.LongEffects());
            if (list.Count == 0) return;
            foreach (List<ResourceId> entry in list)
                for (int i = 1; i < entry.Count; i++)
                {
                    AbilityTemplate t = Singleton<TemplateManager>.Instance.GetAbilityTemplate(entry[i]);
                    if (t != null && !s_Saved.Exists(x => x.Template == t)) s_Saved.Add(new Saved { Template = t, IgnoresChain = t.IgnoresChain, Condition = t.AbilityCondition });
                }
            int count = list.Count;
            ss.m_EncounterData.EndOfDungeonAbilities = list;
            s_Create.Invoke(session, null);
            // Left non-empty: the session then publishes the list at the end of the battle even when nothing is left on it.
            ss.m_EncounterData.EndOfDungeonAbilities = new List<List<ResourceId>> { new List<ResourceId>() };
            Debug.Log("[HexRevival] [Dungeons] until end of dungeon: " + count + " card(s) under effects of earlier battles");
        }

        /// <summary>Called on every server update: the templates get their own values back once the mulligan is over.</summary>
        public static void OnSessionTick(StandaloneSession ss)
        {
            if (s_Saved.Count > 0 && ss != null && (int)ss.CurrentTurnPhase > (int)ETurnPhases.Mulligan) Restore();
        }

        private static void Restore()
        {
            foreach (Saved s in s_Saved) { s.Template.IgnoresChain = s.IgnoresChain; s.Template.AbilityCondition = s.Condition; }
            s_Saved.Clear();
        }

        /// <summary>The "endofdungeonabilities" event as a run variable: "card+ability+ability;card+ability" ("" if none).</summary>
        internal static string Encode(object value)
        {
            List<object> args = value as List<object>;
            List<List<Guid>> list = args != null && args.Count > 1 ? args[1] as List<List<Guid>> : null;
            if (list == null) return null;
            List<string> cards = new List<string>();
            foreach (List<Guid> entry in list)
                if (entry.Count > 1) cards.Add(string.Join("+", entry.ConvertAll(g => g.ToString()).ToArray()));
            return string.Join(";", cards.ToArray());
        }

        private static List<List<ResourceId>> Decode(string s)
        {
            List<List<ResourceId>> res = new List<List<ResourceId>>();
            foreach (string card in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                List<ResourceId> entry = new List<ResourceId>();
                foreach (string id in card.Split('+')) entry.Add(new ResourceId(new Guid(id)));
                res.Add(entry);
            }
            return res;
        }
    }
}
