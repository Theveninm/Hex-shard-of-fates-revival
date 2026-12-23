using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game.Client.Network.Profile;
using Game.Shared;
using Game.Shared.Domain;
using Game.Shared.Mechanics;
using Game.Shared.Network.Profile;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Campaign champions of the local profile: AddChampion / DeleteChampion / UpdateChampionDeckID,
    /// saved in HexRevival.champions.txt. Without a file, a default champion is created.
    /// </summary>
    public static class Champions
    {
        private static readonly List<champion_bits> s_Champions = new List<champion_bits>();
        private static UID s_ReckId;

        private static string FilePath { get { return Saves.File("champions.txt"); } }

        public static List<champion_bits> Load(UID reckId, string defaultName)
        {
            s_ReckId = reckId;
            s_Champions.Clear();
            try
            {
                foreach (string line in SaveFile.Lines(FileSpec(FilePath)))
                {
                    champion_bits c = ParseLine(line);
                    if (Find(c.Id) == null) s_Champions.Add(c);   // the backup's version of a champion comes after its own
                }
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Champions] read: " + e); }
            foreach (champion_bits c in s_Champions) c.LastCampaignID = Campaign.HasSave(c.Id) ? c.Id : 0UL;
            if (s_Champions.Count == 0)
            {
                champion_bits c = New(1UL, defaultName);
                c.Race = ERace.Human; c.ChampionClass = EChampionClass.Warrior; c.Gender = EGender.Male;
                s_Champions.Add(c);
            }
            // Champion without a saved deck: attach the last PvE deck it owns.
            try
            {
                foreach (string line in SaveFile.Lines(Decks.FileSpec(Saves.File("decks.txt"))))
                {
                    string[] p = line.Split('|');
                    if (p.Length < 4 || p[0] != "DECK") continue;
                    ulong pve; ulong id;
                    if (!ulong.TryParse(p[3], out pve) || !ulong.TryParse(p[1], out id)) continue;
                    champion_bits c = Find(pve);
                    if (c != null && c.LastDeckID == 0) c.LastDeckID = id;
                }
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Champions] decks: " + e); }
            LevelCap.Apply();   // the account's level cap option: the XP table, then each champion's level
            Debug.Log("[HexRevival] [Champions] " + s_Champions.Count + " champion(s)");
            return new List<champion_bits>(s_Champions);
        }

        /// <summary>The champions saved in a champions.txt (also another account's: its campaign decks played online).</summary>
        public static List<champion_bits> ReadFile(string path)
        {
            List<champion_bits> res = new List<champion_bits>();
            try
            {
                if (File.Exists(path))
                    foreach (string line in File.ReadAllLines(path))
                    {
                        champion_bits c = null;
                        try { c = ParseLine(line); } catch (Exception e) { Debug.LogError("[HexRevival] [Champions] unreadable line skipped: " + line + ": " + e.Message); }
                        if (c != null) res.Add(c);
                    }
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Champions] read " + path + ": " + e); }
            return res;
        }

        /// <summary>How champions.txt is read (Saves.SpecsOf, before the login).</summary>
        internal static HexRevival.SaveFile.Spec FileSpec(string path) { return new HexRevival.SaveFile.Spec { Path = path, Valid = line => ParseLine(line) != null, Merge = true }; }

        /// <summary>The champion on a line of champions.txt: null if it is cut short, an exception if a value is unreadable.</summary>
        private static champion_bits ParseLine(string line)
        {
            string[] p = line.Split('|');
            if (p.Length < 10) return null;
            champion_bits c = New(ulong.Parse(p[0]), p[1]);
            c.Level = int.Parse(p[2]);
            c.ChampionClass = (EChampionClass)Enum.Parse(typeof(EChampionClass), p[3]);
            c.Race = (ERace)Enum.Parse(typeof(ERace), p[4]);
            c.Gender = (EGender)Enum.Parse(typeof(EGender), p[5]);
            c.OwnerChampionId = ulong.Parse(p[6]);
            c.LastDeckID = ulong.Parse(p[7]);
            c.DeckTemplateId = ulong.Parse(p[8]);
            c.PetName = p[9];
            if (p.Length > 10)
                foreach (string t in p[10].Split(';'))
                    if (t.Length > 0) { try { c.ChampionTalents.Add(new ResourceId(t)); } catch { } }
            if (p.Length > 11) { int xp; if (int.TryParse(p[11], out xp)) c.CurrentXP = xp; }
            return c;
        }

        /// <summary>Reloads the champions of the save in use.</summary>
        public static void Reload() { Load(s_ReckId, null); }

        /// <summary>A champion outside the account (the other player's, online).</summary>
        public static champion_bits Make(ulong id, string name) { return New(id, name); }

        private static champion_bits New(ulong id, string name)
        {
            champion_bits c = new champion_bits();
            c.Id = id;
            c.Name = name ?? "";
            c.Level = 1;
            c.ReckID = s_ReckId;
            c.PetName = "";
            c.ChampionStats = new Dictionary<EChampionStatType, int>();
            c.ChampionTalents = new List<ResourceId>();
            return c;
        }

        public static object Handle(object args)
        {
            try { return HandleRequest(args); }
            catch (Exception e)
            {
                // An exception here would leave the request unanswered (the client waits forever).
                Debug.LogError("[HexRevival] [Champions] " + (args != null ? args.GetType().Name : "null") + ": " + e);
                return Failed(args);
            }
        }

        /// <summary>An error answer of the response type matching the request (null if unknown).</summary>
        private static object Failed(object args)
        {
            if (args is AddChampionRequestArgs) return LocalServer.Fail<AddChampionResponse>();
            if (args is DeleteChampionRequestArgs) return LocalServer.Fail<DeleteChampionResponse>();
            if (args is UpdateChampionTalentsRequestArgs) return LocalServer.Fail<UpdateChampionTalentsResponse>();
            if (args is UpdateChampionDeckIDRequestArgs) return LocalServer.Fail<UpdateChampionDeckIDResponse>();
            return null;
        }

        /// <summary>
        /// Id of a new champion: above every champion's, and above every id still found in the saves. The id of the last
        /// champion was given again once it was deleted, and the new champion took over what the saves still kept under
        /// it: its map, dungeon run, quests and hometown flags, mercenary party (found while looking into g00dbye's
        /// new champions, 2026-12-02). A deleted champion's saves stay (unused) under an id no one gets again.
        /// </summary>
        private static ulong NextId()
        {
            // A champion's id is also its map's campaign id (AZ1), so it must stay below the next campaign range (AZ2's,
            // then panoramas, dungeons, quests): an id of 500000 or more made the champion's map an AZ2 or dungeon id, and
            // the champion could not be played (g00dbye 2026-12-02/03: "OnStartUp_GetSummary failed ... 1500005", then
            // new champions getting ids around 500005). A larger number found in the saves is not a champion id: skipped,
            // and logged with where it came from.
            ulong limit = Campaign.FirstNonChampionId;
            ulong max = 0;
            string source = "champions";
            Consider("champions", Ids(), limit, ref max, ref source);
            try { Consider("campaign", Campaign.ChampionsWithSaves(), limit, ref max, ref source); } catch (Exception e) { Debug.LogWarning("[HexRevival] [Champions] ids: " + e.Message); }
            try { Consider("dungeons", Dungeons.ChampionsWithRuns(), limit, ref max, ref source); } catch (Exception e) { Debug.LogWarning("[HexRevival] [Champions] ids: " + e.Message); }
            try { Consider("quests", Quests.ChampionsWithProgress(), limit, ref max, ref source); } catch (Exception e) { Debug.LogWarning("[HexRevival] [Champions] ids: " + e.Message); }
            try { Consider("parties", Mercenaries.ChampionsWithParties(), limit, ref max, ref source); } catch (Exception e) { Debug.LogWarning("[HexRevival] [Champions] ids: " + e.Message); }
            Debug.Log("[HexRevival] [Champions] new champion id " + (max + 1) + " (highest used: " + max + ", in " + source + ")");
            return max + 1;
        }

        private static IEnumerable<ulong> Ids() { foreach (champion_bits x in s_Champions) yield return x.Id; }

        private static void Consider(string what, IEnumerable<ulong> ids, ulong limit, ref ulong max, ref string source)
        {
            foreach (ulong id in ids)
            {
                if (id >= limit) { Debug.LogWarning("[HexRevival] [Champions] ids: " + id + " in " + what + " is not a champion id, skipped"); continue; }
                if (id > max) { max = id; source = what; }
            }
        }

        private static object HandleRequest(object args)
        {
            AddChampionRequestArgs add = args as AddChampionRequestArgs;
            if (add != null)
            {
                champion_bits c = New(NextId(), add.ChampionName);
                c.Race = add.Race; c.ChampionClass = add.ChampionClass; c.Gender = add.Gender;
                c.OwnerChampionId = add.OwnerChampionId;
                c.PetName = add.PetName ?? "";
                deck_bits deck;
                if (c.OwnerChampionId != 0)
                {
                    // Sub-champion (the AZ2 boat, created by the client when its campaign needs it): its deck is a
                    // profile deck template, first a copy of its owner's deck (the client's deck editor does the same).
                    deck = Decks.CreateForChampion(c.Name, c.Id, null);
                    champion_bits owner = Find(c.OwnerChampionId);
                    Game.Shared.Profile.ProfileDeckTemplate t = owner != null ? Decks.ToProfileTemplate(owner.LastDeckID) : null;
                    if (t != null)
                    {
                        Reckoning.Game.ChampionTemplate ct = champion_bits.GetChampionTemplate(c.Level, c.Race, c.ChampionClass, c.Gender);
                        if (ct != null) t.Champ = ct.m_Id;
                        t.Name = c.Name;
                        c.DeckTemplateId = DeckTemplates.Put(t, 0);
                    }
                }
                else
                {
                    // Like a new champion of the original game: it receives its race's starter deck.
                    Reckoning.Game.DeckTemplate starter = null;
                    try { starter = Singleton<Reckoning.Game.TemplateManager>.Instance.GetPvEStarterDeckForRace(c.Race); } catch { }
                    Collection.GrantDeck(starter);
                    deck = Decks.CreateForChampion(c.Name, c.Id, starter);
                    c.LastDeckID = deck.Id;
                }
                s_Champions.Add(c);
                Save();
                // The ship's talent points were earned when it was named, before the client created it: its level and
                // starting talents go with the answer, before its talent window opens.
                if (c.OwnerChampionId != 0 && c.ChampionClass == EChampionClass.Boat) Campaign.SyncShipLevel(c.OwnerChampionId);
                AddChampionResponse r = LocalServer.Ok<AddChampionResponse>();
                r.ChampionBits = c;
                r.DeckBits = deck;
                return r;
            }
            DeleteChampionRequestArgs del = args as DeleteChampionRequestArgs;
            if (del != null)
            {
                champion_bits c = Find(del.ChampionId);
                if (c == null) return Failed(args);
                s_Champions.Remove(c);
                Save();
                DeleteChampionResponse r = LocalServer.Ok<DeleteChampionResponse>();
                r.ChampionBits = c;
                return r;
            }
            UpdateChampionTalentsRequestArgs tal = args as UpdateChampionTalentsRequestArgs;
            if (tal != null)
            {
                champion_bits c = Find(tal.ChampionId);
                if (c == null) return Failed(args);
                c.ChampionTalents = tal.Talents != null ? new List<ResourceId>(tal.Talents) : new List<ResourceId>();
                Save();
                UpdateChampionTalentsResponse r = LocalServer.Ok<UpdateChampionTalentsResponse>();
                r.ChampionBits = c;
                return r;
            }
            UpdateChampionDeckIDRequestArgs upd = args as UpdateChampionDeckIDRequestArgs;
            if (upd != null)
            {
                champion_bits c = Find(upd.ChampionID);
                if (c == null) return Failed(args);
                c.LastDeckID = upd.LastDeckID;
                c.DeckTemplateId = upd.DeckTemplateID;
                Save();
                UpdateChampionDeckIDResponse r = LocalServer.Ok<UpdateChampionDeckIDResponse>();
                r.ChampionBits = c;
                return r;
            }
            return null;
        }

        /// <summary>Deck of a champion, created from its race's starter deck if it has none.</summary>
        public static ulong EnsureDeck(ulong championId)
        {
            deck_bits created;
            return EnsureDeck(championId, out created);
        }

        /// <summary>Gives a starter deck to every champion without one; returns the decks created.</summary>
        public static List<deck_bits> EnsureDecks()
        {
            List<deck_bits> res = new List<deck_bits>();
            foreach (champion_bits c in new List<champion_bits>(s_Champions))
            {
                deck_bits created;
                EnsureDeck(c.Id, out created);
                if (created != null) res.Add(created);
            }
            return res;
        }

        private static ulong EnsureDeck(ulong championId, out deck_bits created)
        {
            created = null;
            champion_bits c = Find(championId);
            if (c == null) return 0UL;
            if (c.OwnerChampionId != 0) return c.LastDeckID;   // a sub-champion plays its deck template (see Boat)
            if (c.LastDeckID != 0 && Decks.Exists(c.LastDeckID)) return c.LastDeckID;
            // No deck, or one that no longer exists (deleted, or decks.txt from another save):
            // a champion selected with a missing deck would leave the client waiting for it.
            if (c.LastDeckID != 0) Debug.LogWarning("[HexRevival] [Champions] champion " + c.Id + ": deck " + c.LastDeckID + " not found");
            Reckoning.Game.DeckTemplate starter = null;
            try { starter = Singleton<Reckoning.Game.TemplateManager>.Instance.GetPvEStarterDeckForRace(c.Race); } catch { }
            Collection.GrantDeck(starter);
            created = Decks.CreateForChampion(c.Name, c.Id, starter);
            c.LastDeckID = created.Id;
            Save();
            Debug.Log("[HexRevival] [Champions] champion " + c.Id + " had no deck: starter deck " + c.LastDeckID + " created");
            return c.LastDeckID;
        }

        /// <summary>New deck created for a champion (first save): it becomes its deck.</summary>
        /// <summary>The champion has a deck of its own that still exists.</summary>
        public static bool HasDeck(ulong championId)
        {
            champion_bits c = Find(championId);
            return c != null && c.LastDeckID != 0 && Decks.Exists(c.LastDeckID);
        }

        public static void SetDeck(ulong championId, ulong deckId)
        {
            champion_bits c = Find(championId);
            if (c == null || c.LastDeckID == deckId) return;
            c.LastDeckID = deckId;
            Save();
        }

        /// <summary>
        /// Adds champion XP and recomputes the level from the game's own XP table. Returns the
        /// updated champion (null if unknown); levelsGained is the number of new levels.
        /// </summary>
        public static champion_bits AddXp(ulong championId, int xp, out int levelsGained)
        {
            levelsGained = 0;
            champion_bits c = Find(championId);
            if (c == null || xp <= 0) return c;
            c.CurrentXP += xp;
            int level = Progression.ChampionLevelForXp(c.CurrentXP);
            if (level > c.Level) { levelsGained = level - c.Level; c.Level = level; }
            Save();
            return c;
        }

        public static champion_bits Get(ulong id) { return Find(id); }

        /// <summary>Sets a champion's level (the AZ2 ship's level carries its talent points).</summary>
        public static void SetLevel(ulong id, int level)
        {
            champion_bits c = Find(id);
            if (c == null || c.Level == level) return;
            c.Level = level;
            Save();
        }

        /// <summary>
        /// Gives a champion the talents its level makes mandatory (the game's ETalentSelectionType.NoDeselect ones, such as
        /// the ship's four starting talents). The client adds them only when it saves talents, and its talent window
        /// locks every talent that needs them: a new ship's window offered nothing until a first Set Sail (Stigro,
        /// 2026-11-08). True when some were added.
        /// </summary>
        public static bool AddMandatoryTalents(ulong id)
        {
            champion_bits c = Find(id);
            if (c == null) return false;
            if (c.ChampionTalents == null) c.ChampionTalents = new List<ResourceId>();
            int had = c.ChampionTalents.Count;
            Game.Shared.Talents.TalentManager.AddMandatoryTalents(c, c.ChampionTalents);
            if (c.ChampionTalents.Count == had) return false;
            Save();
            return true;
        }

        /// <summary>Each champion's level brought to what its XP gives under the account's level cap (LevelCap).</summary>
        public static void FitLevels()
        {
            if (s_Champions == null) return;
            bool changed = false;
            foreach (champion_bits c in s_Champions) if (LevelCap.Fit(c)) { changed = true; Debug.Log("[HexRevival] [Champions] " + c.Name + " level " + c.Level); }
            if (changed) Save();
        }

        /// <summary>A champion's sub-champion of that class (the AZ2 boat), null if not created yet.</summary>
        public static champion_bits SubChampion(ulong owner, EChampionClass cls)
        {
            foreach (champion_bits c in s_Champions) if (c.OwnerChampionId == owner && c.ChampionClass == cls) return c;
            return null;
        }

        private static champion_bits Find(ulong id)
        {
            foreach (champion_bits c in s_Champions) if (c.Id == id) return c;
            return null;
        }

        private static void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (champion_bits c in s_Champions)
                {
                    sb.Append(c.Id).Append('|').Append((c.Name ?? "").Replace("|", "/")).Append('|').Append(c.Level).Append('|')
                      .Append(c.ChampionClass).Append('|').Append(c.Race).Append('|').Append(c.Gender).Append('|')
                      .Append(c.OwnerChampionId).Append('|').Append(c.LastDeckID).Append('|').Append(c.DeckTemplateId).Append('|')
                      .Append((c.PetName ?? "").Replace("|", "/")).Append('|');
                    if (c.ChampionTalents != null) foreach (ResourceId t in c.ChampionTalents) sb.Append(t).Append(';');
                    sb.Append('|').Append(c.CurrentXP);
                    sb.Append('\n');
                }
                SaveFile.Write(FilePath, sb.ToString());
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Champions] save: " + e); }
        }
    }
}
