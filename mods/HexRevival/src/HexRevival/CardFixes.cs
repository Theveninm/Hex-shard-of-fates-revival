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
    /// Spirit of Retribution with Spectral Ambush Boots (g00dbye, 2026-12-03): the item gives "When an opposing troop
    /// attacks, if this is in your hand, you may put this into play.", but the card's two Boots versions (Boots alone, and
    /// with the other Spirit item) add it as "[DIAMOND]: ...", active only with a Diamond threshold: the Spirit is a
    /// Sapphire card, so in most decks the Boots did nothing. The dev "eqtext" scan (AltArtEquipment.TextCheck) found no
    /// other version adding a threshold its item does not state. PLACEHOLDER: the item's text is followed (no threshold).
    /// </summary>
    public static class CardFixes
    {
        private static bool s_Done;
        private static float s_NextTry;
        private static int s_LastCount = -1;

        private static readonly ResourceId RuinOpposingAbility = Id("a2056f12-6c1b-6d28-0f88-cd02a3d5b15e");   // "Put each opposing card with cost [(X)] into ..."
        private static readonly ResourceId RuinOpposingTarget = Id("11419d70-cd30-ffd2-ac6f-c08364819ddc");    // "each opposing card with cost [(X)]"
        private const string Exact = "opposing card with cost [(X)]", OrLess = "opposing card with cost [(X)] or less";
        private static readonly ResourceId SpiritAmbushAbility = Id("77d53a24-bc61-bedb-6a24-685d9b546261");   // "[DIAMOND]: When an opposing troop attacks, ..."
        private const string Diamond = "[DIAMOND]: When an opposing troop attacks", NoDiamond = "When an opposing troop attacks";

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
            Spirit(tm);
            return true;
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

        private static void Spirit(TemplateManager tm)
        {
            AbilityTemplate ability = tm.GetAbilityTemplate(SpiritAmbushAbility);
            if (ability == null) return;
            List<string> users = Holders(tm, SpiritAmbushAbility);
            foreach (string u in users)
                if (!u.EndsWith("Spirit of Retribution")) { Debug.LogWarning("[HexRevival] [CardFixes] Spirit of Retribution: its ability is also on " + u + ", left as it is"); return; }
            if (ability.m_AbilityCondition == null) return;   // already done
            if (ability.m_AbilityCondition.GetType().Name != "AbilityControllerHasThresholdAbilityCondition")
            { Debug.LogWarning("[HexRevival] [CardFixes] Spirit of Retribution: unexpected condition " + ability.m_AbilityCondition.GetType().Name + ", left as it is"); return; }
            ability.m_AbilityCondition = null;
            int texts = Retext(ability, Diamond, NoDiamond);
            foreach (CardTemplate c in tm.Cards.Values)
                if (c != null && c.m_Name == "Spirit of Retribution") texts += Retext(c, Diamond, NoDiamond);
            Debug.Log("[HexRevival] [CardFixes] Spirit of Retribution with Spectral Ambush Boots: no Diamond threshold (" + users.Count + " version(s), " + texts + " text(s))");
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
