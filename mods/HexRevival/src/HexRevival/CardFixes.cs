using System;
using System.Collections.Generic;
using System.Reflection;
using Game.Shared;
using Game.Shared.Mechanics;
using Game.Shared.Mechanics.Abilities.TargetTemplates;
using Game.Shared.Mechanics.Cards.Filters;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Card data that disagrees with the game's own description of it, set to the description once the game's data is
    /// loaded (CheatMenu.Update calls Tick until it is). Values without a source are PLACEHOLDER (docs/PLACEHOLDERS.md).
    ///
    /// The Ruin of Ripplewood with Pandemonium Perforators (ZymmerOP, 2026-12-02): the item says "Put each opposing card
    /// with cost X or less into their controller's hand", but the card's two Perforators versions (Perforators alone,
    /// and with Breached Socks) only take cards with cost exactly X (HasResourceCost Equals) and say so. PLACEHOLDER:
    /// the item's text is followed (cost X or less, in effect and in the card's text); whether the original server
    /// played it that way is not known.
    ///
    /// Mystic Squirrel (GooseChase, 2026-12-31): "Unlimited" in its text and in the deck format's rules, but not in the
    /// card's own m_Unlimited flag, which the deck editor reads (4 copies at most), nor in the PvE champions' rarity
    /// restrictions (UnlimitedMax).
    ///
    /// Not changed: Spirit of Retribution with Spectral Ambush Boots needs a Diamond threshold that the boots' text
    /// does not state ("[DIAMOND]:" in the card data). Players remember a balance patch adding it, as for Ethereal
    /// Coated Boots, whose text does state it (mornox, Talekith, 2026-12-09): the card data is the patched game.
    /// </summary>
    public static class CardFixes
    {
        private static bool s_Done;
        private static float s_NextTry;
        private static int s_LastCount = -1;

        private static readonly ResourceId RuinOpposingAbility = Id("a2056f12-6c1b-6d28-0f88-cd02a3d5b15e");   // "Put each opposing card with cost [(X)] into ..."
        private static readonly ResourceId RuinOpposingTarget = Id("11419d70-cd30-ffd2-ac6f-c08364819ddc");    // "each opposing card with cost [(X)]"
        private const string Exact = "opposing card with cost [(X)]", OrLess = "opposing card with cost [(X)] or less";

        private static ResourceId Id(string g) { return new ResourceId(new Guid(g)); }

        public static void Tick()
        {
            if (s_Done || Time.realtimeSinceStartup < s_NextTry) return;
            s_NextTry = Time.realtimeSinceStartup + 2f;
            try { s_Done = Apply(); }
            catch (InvalidOperationException) { }   // the game was still adding templates (it loads them on another thread): next tick
            catch (Exception e) { s_Done = true; Debug.LogError("[HexRevival] [CardFixes] " + e); }
        }

        /// <summary>True once done (or not needed); false while the game's data is not loaded yet.</summary>
        private static bool Apply()
        {
            TemplateManager tm = Singleton<TemplateManager>.Instance;
            if (tm == null) return false;
            AbilityTemplate ability = tm.GetAbilityTemplate(RuinOpposingAbility);
            AbilityTargetTemplate target = tm.GetAbilityTargetTemplate(RuinOpposingTarget);
            if (ability == null || target == null) return false;
            // The game loads its cards on another thread: wait until their count holds still between two ticks.
            int count = tm.Cards.Count;
            if (count != s_LastCount) { s_LastCount = count; return false; }

            Ruin(tm, ability, target);
            int unlimited = 0;
            foreach (CardTemplate c in tm.Cards.Values)
                if (c != null && !c.m_Unlimited && IsUnlimited(c)) { c.m_Unlimited = true; unlimited++; }
            Debug.Log("[HexRevival] [CardFixes] Unlimited: " + unlimited + " card(s) marked");
            return true;
        }

        /// <summary>The cards the game's own deck rule lets in without a limit (DeckValidator.IsException).</summary>
        private static bool IsUnlimited(CardTemplate c)
        {
            return c.m_Unlimited || (c.tac != null && c.tac.GetBool(IntAttrs.Unlimited)) || string.Equals(c.m_Name, "Mystic Squirrel", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// ChampionDeckRestriction.GetMaxCardOfTemplate (Harmony postfix): an Unlimited card the race and level allow at all
        /// has no maximum.
        /// </summary>
        public static void UnlimitedMax(CardTemplate card, ref int max)
        {
            if (max > 0 && card != null && IsUnlimited(card)) max = int.MaxValue;
        }

        /// <summary>The cards holding that ability, as "guid8 name".</summary>
        private static List<string> Holders(TemplateManager tm, ResourceId ability)
        {
            List<string> users = new List<string>();
            foreach (CardTemplate c in tm.Cards.Values)
                if (c != null && c.m_CardAbilities != null)
                    foreach (CardAbilityContainer a in c.m_CardAbilities)
                        if (a.m_CardAbilityId == ability) users.Add(c.m_Id.m_Guid.ToString().Substring(0, 8) + " " + c.m_Name);
            return users;
        }

        private static void Ruin(TemplateManager tm, AbilityTemplate ability, AbilityTargetTemplate target)
        {
            // Only the Ruin's versions may use this ability and target: anything else would change with them.
            List<string> users = Holders(tm, RuinOpposingAbility);
            foreach (string u in users)
                if (!u.EndsWith("The Ruin of Ripplewood")) { Debug.LogWarning("[HexRevival] [CardFixes] Ruin of Ripplewood: its ability is also on " + u + ", left as it is"); return; }
            foreach (AbilityTemplate at in tm.Abilities.Values)
                if (at != null && at != ability && at.m_AbilityTargetTemplateIds != null && at.m_AbilityTargetTemplateIds.Contains(RuinOpposingTarget))
                { Debug.LogWarning("[HexRevival] [CardFixes] Ruin of Ripplewood: its target is also used by " + at.m_Name + ", left as it is"); return; }

            HasResourceCost cost = null;
            AndCardFilter and = target.m_CardFilter as AndCardFilter;
            if (and != null) foreach (CardFilter f in and.m_TargetFilters) if (f is HasResourceCost) cost = (HasResourceCost)f;
            if (cost != null && cost.ComparisonOp == EComparisons.LessThanOrEqual) return;   // already done
            if (cost == null || cost.ComparisonOp != EComparisons.Equals) { Debug.LogWarning("[HexRevival] [CardFixes] Ruin of Ripplewood: no exact-cost filter, left as it is"); return; }
            cost.ComparisonOp = EComparisons.LessThanOrEqual;

            // The texts: the target, the ability, its effects, and the card versions (what the card shows).
            int texts = 0;
            texts += Retext(target, Exact, OrLess);
            texts += Retext(ability, Exact, OrLess);
            if (ability.m_AbilityEffectList != null)
                foreach (AbilityEffectTargetMapping m in ability.m_AbilityEffectList) texts += Retext(tm.GetAbilityEffectTemplate(m.m_EffectTemplateId), Exact, OrLess);
            foreach (CardTemplate c in tm.Cards.Values)
                if (c != null && c.m_Name == "The Ruin of Ripplewood") texts += Retext(c, Exact, OrLess);
            Debug.Log("[HexRevival] [CardFixes] Ruin of Ripplewood with Pandemonium Perforators: opposing cards with cost X or less (" + users.Count + " version(s), " + texts + " text(s))");
        }

        /// <summary>The object's m_GameText with "from" replaced by "to" (once: not if "to" is already there); 1 if changed.</summary>
        private static int Retext(object o, string from, string to)
        {
            if (o == null) return 0;
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField("m_GameText", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f == null || f.FieldType != typeof(string)) continue;
                string s = f.GetValue(o) as string;
                if (s == null || s.IndexOf(from, StringComparison.Ordinal) < 0 || (to.Contains(from) && s.IndexOf(to, StringComparison.Ordinal) >= 0)) return 0;
                f.SetValue(o, s.Replace(from, to));
                return 1;
            }
            return 0;
        }
    }
}
