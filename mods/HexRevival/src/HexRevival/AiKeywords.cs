using System.Collections.Generic;
using Game.Shared;
using Game.Shared.AI;
using Game.Shared.Mechanics;
using Game.Shared.Mechanics.Abilities;
using Game.Shared.Mechanics.Modifiers;

namespace HexRevival
{
    /// <summary>
    /// Harmful keywords cast on the right side by the AI.
    ///
    /// The game's AI takes any keyword a card gives for good to a troop as a gift (AIAbilityManager.PermamentKeywordBuff)
    /// and gives it to its own most valuable troop, whatever the keyword: it cast Mesmerize ("This can't ready during its
    /// controller's ready step") on its own troops (GooseChase, 2026-12-31: Dream Eagle, the Siren, on a Kraken tentacle).
    /// The same goes for "can't attack" and "can't block". Here, an ability that only gives such keywords goes to the most
    /// valuable opposing card it can target that does not have them yet, or is not cast; and it no longer counts as
    /// positive (AICardEvaluator.IsPositive), which is how the AI picks a side for a target it was not given.
    /// Abilities that also give something good (attack, defense, another keyword) are left to the game's own choice.
    /// </summary>
    public static class AiKeywords
    {
        private const ECardAttributes HarmfulFlags = ECardAttributes.CantReadyAutomatically | ECardAttributes.CantAttack | ECardAttributes.CantBlock | ECardAttributes.Defensive;

        /// <summary>The harmful keywords the ability gives for good, 0 if it gives none or gives anything else.</summary>
        private static ECardAttributes Harm(AIFunctions f, ResourceId ability)
        {
            ECardAttributes harm = 0;
            foreach (object o in f.GetModifiers(ability, typeof(AttributeModifier), true))
            {
                AttributeModifier m = o as AttributeModifier;
                if (m == null || m.m_Operation != EOperations.Add) continue;
                if ((m.m_AttributeFlags & ~HarmfulFlags) != 0) return 0;
                harm |= m.m_AttributeFlags;
            }
            if (harm == 0) return 0;
            if (f.GetModifiers(ability, typeof(IntAttrModifier), false).Count > 0) return 0;
            if (f.GetValueForModifier(ability, typeof(AttackModifier), false) > 0 || f.GetValueForModifier(ability, typeof(DefenseModifier), false) > 0) return 0;
            return harm;
        }

        /// <summary>AIAbilityManager.PermamentKeywordBuff (Harmony prefix): false when the answer was given here.</summary>
        public static bool KeywordBuff(AIFunctions f, ResourceId ability, CardRepresentation card, AIState state, ref Thunk result)
        {
            if (f == null || card == null || state == null || card.IsChampion() || f.IsAutoTarget(ability)) return true;
            ECardAttributes harm = Harm(f, ability);
            if (harm == 0) return true;
            result = new Thunk(false);
            if (!(state.NothingElseToDo || (state.InCombat && !state.MyTurn) || state.JustTesting)) return false;
            List<CardRepresentation> targets = new List<CardRepresentation>();
            foreach (CardRepresentation c in f.FilterListByPlayer(f.GetValidCardTargetsFor(card.SessionId, ability), f.GetOpponent()))
                if ((c.Attributes & harm) != harm) targets.Add(c);
            CardRepresentation best = f.MostValuableCardFrom(targets);
            if (best != null) result = new Thunk(card, best, ability);
            return false;
        }

        /// <summary>AICardEvaluator.IsPositive (Harmony postfix).</summary>
        public static void IsPositive(AIFunctions f, ResourceId ability, ref bool result)
        {
            if (result && f != null && Harm(f, ability) != 0) result = false;
        }
    }
}
