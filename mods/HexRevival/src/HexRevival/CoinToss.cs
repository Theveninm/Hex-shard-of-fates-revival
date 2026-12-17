using System;
using System.Collections.Generic;
using System.Reflection;
using Game.Shared;
using Game.Shared.Domain;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// The coin toss of the mod's own matches. The engine (Src.Game: AuthoritativeSessionBase.PerformCoinFlip) tosses the
    /// coin only when the encounter scene has RandomizeStartPlayer; otherwise the AI always wins the toss (and, with two
    /// players and no AI, the second player added always does). The neutral encounter every deck-versus-deck match uses
    /// ("Brutecrown Bluff H-1 - Lair of the Beast") has it off, so the coin always fell on tails and the opponent always
    /// started: quick matches, Practice, the Dueling Pit, Siege, online games (渣打OP, Talekith, 2026-12-17).
    /// The flag is turned on for a match on that scene started as a stand-in (StartMatch, Practice, the landing page's
    /// Challenge AI), and put back to the game's value for everything else, the same scene played as a dungeon battle included.
    /// </summary>
    public static class CoinToss
    {
        private static readonly FieldInfo s_Field = typeof(EncounterScene).GetField("m_RandomizeStartPlayer",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        /// <summary>The game's own value of each scene changed here.</summary>
        private static readonly Dictionary<ResourceId, bool> s_Original = new Dictionary<ResourceId, bool>();

        /// <summary>Before the local session is created: a random toss on the scene, or the game's own rule.</summary>
        public static void Apply(ResourceId sceneId, bool random)
        {
            try
            {
                if (!sceneId.IsValid) return;
                if (s_Field == null || s_Field.FieldType != typeof(bool)) { Debug.LogWarning("[HexRevival] [CoinToss] EncounterScene.m_RandomizeStartPlayer not found"); return; }
                SceneData scene;
                if (!Singleton<TemplateManager>.Instance.CampaignScenes.TryGetValue(sceneId, out scene) || !(scene is EncounterScene)) return;
                bool current = (bool)s_Field.GetValue(scene);
                bool original;
                if (!s_Original.TryGetValue(sceneId, out original)) original = current;
                bool wanted = random || original;
                if (current != wanted) s_Field.SetValue(scene, wanted);
                if (wanted != original) s_Original[sceneId] = original; else s_Original.Remove(sceneId);
                Debug.Log("[HexRevival] [CoinToss] " + scene.m_Name + ": " + (wanted ? "random toss" : "the AI wins the toss (game's rule)")
                    + (wanted != original ? " (game's value off)" : ""));
            }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [CoinToss] " + e.Message); }
        }
    }
}
