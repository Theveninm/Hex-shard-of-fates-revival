using System.Collections.Generic;
using Game.Shared.Mechanics.Abilities;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Dev ("forcerandom ..."): the game's random picks made fixed, to reproduce a report that depends on chance.
    /// - "forcerandom value &lt;n&gt;": the next "choose one at random" (RandomizeVariableEffectTemplate, e.g. Cartomancy's five
    ///   effects) gives n.
    /// - "forcerandom card &lt;name&gt;": the next random card pick (Session.GetPotentialRandomCardTemplates, e.g. "summon a
    ///   random troop with cost 5 or more") gives that card.
    /// - "forcerandom off": both cleared. Each one is used once.
    /// </summary>
    public static class DevRandom
    {
        private static int s_Value;
        private static CardTemplate s_Card;
        private static int s_SavedMin, s_SavedMax;
        private static EffectField s_SavedField;
        private static RandomizeVariableEffectTemplate s_Changed;

        public static string Command(string[] parts)
        {
            string sub = parts.Length > 1 ? parts[1] : "";
            if (sub == "value" && parts.Length > 2 && int.TryParse(parts[2], out s_Value)) return "next random value: " + s_Value;
            if (sub == "card" && parts.Length > 2)
            {
                s_Card = Opponents.CardByName(string.Join(" ", parts, 2, parts.Length - 2));
                return s_Card != null ? "next random card: " + s_Card.m_Name : "card not found";
            }
            if (sub == "off") { s_Value = 0; s_Card = null; return "random as usual"; }
            return "usage: forcerandom value <n> | card <name> | off";
        }

        /// <summary>RandomizeVariableEffectTemplate.Apply (prefix): the forced value as its range.</summary>
        public static void BeforeRandomize(RandomizeVariableEffectTemplate t)
        {
            if (s_Value <= 0 || t == null) return;
            s_Changed = t;
            s_SavedMin = t.MinValue; s_SavedMax = t.MaxValue; s_SavedField = t.MaxValueField;
            t.MinValue = s_Value; t.MaxValue = s_Value; t.MaxValueField = null;
            Debug.Log("[HexRevival] [DevRandom] random value forced to " + s_Value);
            s_Value = 0;
        }

        /// <summary>RandomizeVariableEffectTemplate.Apply (postfix): the template's range back.</summary>
        public static void AfterRandomize(RandomizeVariableEffectTemplate t)
        {
            if (s_Changed == null || t != s_Changed) return;
            t.MinValue = s_SavedMin; t.MaxValue = s_SavedMax; t.MaxValueField = s_SavedField;
            s_Changed = null;
        }

        /// <summary>Session.GetPotentialRandomCardTemplates (postfix): only the forced card.</summary>
        public static void RandomCards(ref List<CardTemplate> result)
        {
            if (s_Card == null) return;
            Debug.Log("[HexRevival] [DevRandom] random card forced to " + s_Card.m_Name);
            result = new List<CardTemplate> { s_Card };
            s_Card = null;
        }
    }
}
