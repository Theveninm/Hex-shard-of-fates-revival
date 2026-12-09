using System.Collections.Generic;
using Game.Shared;
using Game.Shared.Mechanics;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Cards that change the player's collection during a battle: Spectral Acorn's "Replace this in your collection with a
    /// Mystic Squirrel" (Src.Game: TACAbilityEffectTemplate ReplaceCardInCollection, which calls
    /// AuthoritativeSessionBase.ChangeCollectionCardTemplate). The game's own method does nothing: the original server
    /// replaced the card in the player's collection. Offline it did nothing either, so an Acorn could be used again and again
    /// (g00dbye, GooseChase, 2026-12-09).
    ///
    /// Here (Harmony prefix on ChangeCollectionCardTemplate): each replacement of the human player's card is noted, then
    /// applied when the match ends (Progression.OnMatchEnded): one copy of the old card taken from the collection, one copy
    /// of the new one given, and the account's decks holding more copies than the collection now has get the new card
    /// for the extra ones (Decks.ReplaceUnowned). A deck keeps its Acorns while the collection has enough (GooseChase's
    /// suggestion; Stigro: on the original, the Squirrels had to be swapped back out of the decks by hand).
    /// Nothing changes on "unlock everything" saves, in online matches and for cards the collection does not hold.
    /// </summary>
    public static class CollectionTransforms
    {
        private static readonly List<KeyValuePair<ResourceId, ResourceId>> s_Pending = new List<KeyValuePair<ResourceId, ResourceId>>();
        private static object s_Session;

        /// <summary>AuthoritativeSessionBase.ChangeCollectionCardTemplate (prefix).</summary>
        public static void OnChange(object session, UID player, ResourceId oldTemplate, ResourceId newTemplate)
        {
            if (Server.IsAIId(player) || !oldTemplate.IsValid || !newTemplate.IsValid || oldTemplate == newTemplate) return;
            if (!ReferenceEquals(session, s_Session)) { s_Session = session; s_Pending.Clear(); }
            s_Pending.Add(new KeyValuePair<ResourceId, ResourceId>(oldTemplate, newTemplate));
            Debug.Log("[HexRevival] [Collection] replaced in battle: " + oldTemplate + " -> " + newTemplate + " (applied at the end of the match)");
        }

        /// <summary>The match ended: the noted replacements are made in the collection and the decks.</summary>
        public static void OnMatchEnded(object session)
        {
            if (!ReferenceEquals(session, s_Session) || s_Pending.Count == 0) return;
            List<KeyValuePair<ResourceId, ResourceId>> todo = new List<KeyValuePair<ResourceId, ResourceId>>(s_Pending);
            s_Pending.Clear();
            s_Session = null;
            if (Saves.Current == null || Saves.Current.UnlockAll || OnlineMatch.Current != OnlineMatch.Role.None) return;
            int taken = 0, decks = 0;
            foreach (KeyValuePair<ResourceId, ResourceId> kv in todo)
            {
                if (Collection.Take(kv.Key, 1) == 0) continue;   // not in the collection (a shared or AI deck's copy)
                Collection.Grant(kv.Value, 1);
                taken++;
                decks += Decks.ReplaceUnowned(kv.Key, kv.Value);
            }
            Debug.Log("[HexRevival] [Collection] " + taken + " card(s) replaced in the collection, " + decks + " in decks");
        }
    }
}
