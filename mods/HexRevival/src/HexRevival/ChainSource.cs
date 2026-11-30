using Game.Shared;
using Game.Shared.Mechanics;

namespace HexRevival
{
    /// <summary>
    /// A troop put into play by an effect whose own ability goes on the chain at once (a Vaarician summoned by
    /// Cartomancy, its Deploy) stayed shown in the middle of the board, enlarged, for the rest of the match (ZymmerOP,
    /// 2026-11-26).
    ///
    /// Cause (traced with the dev "viewtrace", 2026-11-30): the server's "ability pushed on chain" event for the Deploy
    /// arrives before the client knows the new card. Its view is then still a blank placeholder (no zone, no name, its
    /// card in no collection). UIBattle.OnAbilityPushedOnChain shows a copy of the card on the chain for a card in play,
    /// but the real card when its collection is CastSpells (a card being cast) or None. So the real Vaarician went on the
    /// chain while its own move into the warzone, received in the same frame, was queued. That move took it off the
    /// chain, the chain's animation put it back, and its target zone kept saying "warzone". When the Deploy resolved, the
    /// chain sent it home with UIBattle.MoveCardViewHome, which moves nothing when the target zone is already home.
    ///
    /// Here (Harmony prefix and postfix on OnAbilityPushedOnChain): for such a placeholder, the card counts as in play
    /// while the game decides, so the chain shows a copy, as for any troop in play. The copy is made when the chain
    /// animation starts, after the card's own event has filled the view in.
    /// </summary>
    public static class ChainSource
    {
        /// <summary>Prefix: returns the card whose collection was changed (the postfix puts None back), null otherwise.</summary>
        public static CardRepresentation Before(UIBattle battle, AbilityPushedOnChainSessionEventArgs args)
        {
            if (battle == null || args == null) return null;
            GoCardView v = battle.GetCardView(args.SourceCardId);
            if (v == null || v.Card == null || v.Card.Collection != ECardCollections.None || v.CardZone != null || v.TargetCardZone != null) return null;
            v.Card.Collection = ECardCollections.Warzone;
            return v.Card;
        }

        /// <summary>Postfix: the placeholder's collection back to None (the card's own event sets the real one).</summary>
        public static void After(CardRepresentation changed)
        {
            if (changed != null && changed.Collection == ECardCollections.Warzone) changed.Collection = ECardCollections.None;
        }
    }
}
