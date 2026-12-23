using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game.Client;
using Game.Client.Campaign;
using Game.Shared;
using Game.Shared.Campaign.Messages;
using Game.Shared.Domain;
using Game.Shared.Network;
using Reckoning.Profile.Messages;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Campaign mercenaries (AZ2 rewards: Augustine, Katsuhiro, Mayor Galway, Sister of the Herd; Sin'glar at account
    /// level 9; Rosina Leckermaul in Siege Packs; from Zymmer's notes (Src.Zymmer): G24A-19 and Sister of the Herd in
    /// Alachian Sea Packs, Clatterclank in Great Machine Graveyard Packs (Loot), the four Kismet's Reserve mercenaries
    /// in the store's Kismet packs (Store), the set chest mercenaries in account level and booster chests, the Wheel of Fate ones on the wheel (Packs); all of
    /// them on "unlock everything" saves). A mercenary is
    /// an inventory item (InventoryMercenaryData); the reward window's "MERCPAC" line makes the client put it in
    /// the champion's party with its starter deck, saved as a profile deck template (see DeckTemplates). The party
    /// (ClientCampaignManager.SaveChampionParty, a server request) is saved here in parties.txt. A battle launched
    /// with a mercenary selected ("merc=" in the start event) is played by the mercenary: its deck, and its card
    /// as champion (champion_bits.MercID, the game's InstantiateMercenaryCard).
    /// </summary>
    public static class Mercenaries
    {
        private static Dictionary<ulong, CampSysGeneral.Party.ChampionParty> s_Parties;
        private static string s_LoadedFrom;

        private static string FilePath { get { return Saves.File("parties.txt"); } }

        /// <summary>Champions with a saved party (Champions.NextId).</summary>
        internal static IEnumerable<ulong> ChampionsWithParties() { return new List<ulong>(All.Keys); }

        // File: one line per champion: champId|merc item id:deck template id:upgrade;...
        /// <summary>How parties.txt is read (Saves.SpecsOf, before the login).</summary>
        internal static HexRevival.SaveFile.Spec PartiesSpec(string path) { return new HexRevival.SaveFile.Spec { Path = path, Valid = line => { ulong c; string[] p = line.Split('|'); return p.Length >= 2 && ulong.TryParse(p[0], out c); }, MayBeEmpty = true }; }

        /// <summary>How merc_levels.txt is read (Saves.SpecsOf, before the login).</summary>
        internal static HexRevival.SaveFile.Spec LevelsSpec(string path) { return new HexRevival.SaveFile.Spec { Path = path, Valid = line => { ResourceId id; int n; string[] p = line.Split('|'); return p.Length >= 3 && ResourceId.TryParse(p[0], out id) && int.TryParse(p[1], out n) && int.TryParse(p[2], out n); }, MayBeEmpty = true }; }

        private static Dictionary<ulong, CampSysGeneral.Party.ChampionParty> All
        {
            get
            {
                if (s_Parties != null && s_LoadedFrom == FilePath) return s_Parties;
                s_LoadedFrom = FilePath;
                s_Parties = new Dictionary<ulong, CampSysGeneral.Party.ChampionParty>();
                try
                {
                    foreach (string line in SaveFile.Lines(PartiesSpec(FilePath)))
                    {
                        string[] p = line.Split('|');
                        ulong champ;
                        if (p.Length < 2 || !ulong.TryParse(p[0], out champ)) continue;
                        CampSysGeneral.Party.ChampionParty party = new CampSysGeneral.Party.ChampionParty { ChampionID = champ };
                        foreach (string m in p[1].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string[] f = m.Split(':');
                            ulong deck; int up;
                            if (f.Length < 3 || !ulong.TryParse(f[1], out deck)) continue;
                            int.TryParse(f[2], out up);
                            party.Members.Add(new CampSysGeneral.Party.ChampionParty.ChampionPartyMember { Mercenary = new ResourceId(f[0]), DeckTemplate = deck, Upgrade = up });
                        }
                        s_Parties[champ] = party;
                    }
                }
                catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] read: " + e); }
                return s_Parties;
            }
        }

        private static bool s_Pending;

        /// <summary>
        /// Login (SeedLocalProfile): party slots now; the parties themselves once the game's templates are parsed
        /// (ApplyPending), since the client drops a party member whose mercenary item it cannot resolve yet.
        /// </summary>
        public static void LoadInto(PlayerProfile profile)
        {
            // Party members count as earned mercenaries (party slots). Their decks' cards are given with them
            // (Progression), not here: the collection is not built yet at this point of the login.
            foreach (CampSysGeneral.Party.ChampionParty party in All.Values)
                foreach (CampSysGeneral.Party.ChampionParty.ChampionPartyMember m in party.Members)
                    if (Saves.Current != null) Saves.Current.Claims.Add("merc:" + m.Mercenary);
            RefreshPartyCap(profile);
            s_Pending = true;
        }

        /// <summary>
        /// The mercenaries a player can own: every mercenary item of the game data with its template, except the
        /// unfinished ones (build tag FutureRelease: "08 Kismet Merc A", Soul Broker Nicholas...). Only Augustine and
        /// Katsuhiro come with a starter deck (Game data); the others play a deck the player builds for them.
        /// The original gave them through campaign rewards, set chests, the Wheel of Fortune, the Kickstarter and
        /// events; "unlock everything" saves own them all (Inventory.Build).
        /// </summary>
        public static List<InventoryMercenaryData> Obtainable()
        {
            List<InventoryMercenaryData> res = new List<InventoryMercenaryData>();
            foreach (InventoryItemData item in Singleton<TemplateManager>.Instance.InventoryItems.Values)
            {
                InventoryMercenaryData m = item as InventoryMercenaryData;
                if (m == null || m.m_BuildTag == "FutureRelease" || m.MercenaryTemplate == null) continue;
                res.Add(m);
            }
            return res;
        }

        /// <summary>A mercenary bought or found (store packs): into the inventory, with its starter deck's cards and a party slot.</summary>
        public static bool Grant(InventoryMercenaryData m, Game.Client.Network.Escrow.PurchaseItemResponse r)
        {
            if (m == null || Inventory.Count(m.m_Id) > 0) return false;
            inventory_bits inv = Inventory.GrantSilently(m.m_Id);
            if (inv == null) return false;
            r.GrantedInventory.Add(inv);
            if (m.DeckTemplate != null) Collection.GrantDeck(m.DeckTemplate);
            OnEarned(m.m_Id);
            Notices.Show(Loc.Get("merc_found", m.m_Name));
            return true;
        }

        /// <summary>The mercenaries of a card set's chests and Wheel of Fate (by their item description; Zymmer's notes list the same 54, Src.Zymmer).</summary>
        public static List<InventoryMercenaryData> OfSet(string setName)
        {
            List<InventoryMercenaryData> res = new List<InventoryMercenaryData>();
            if (string.IsNullOrEmpty(setName)) return res;
            foreach (InventoryMercenaryData m in Obtainable())
            {
                string d = (m.m_Description ?? "").Trim();
                bool setMerc = d == setName + " WOF" || d == setName + " Chest"
                    // Dead of Winter's chest mercenaries are described "08 Chest Merc Rare 01..03" (set 8).
                    || (setName == "Dead of Winter" && d.StartsWith("08 Chest Merc"));
                if (setMerc) res.Add(m);
            }
            return res;
        }


        /// <summary>
        /// An owned mercenary with a starter deck gets it as a party deck template, if it has none: the party screen
        /// takes the mercenary's deck from the templates (PlayerProfile.FindDeckTemplateWithMerc), and without one
        /// the mercenary joins the party without a playable deck. (Campaign rewards get theirs from the client.)
        /// </summary>
        private static void EnsureStarterDecks(PlayerProfile profile)
        {
            HashSet<ResourceId> withDeck = new HashSet<ResourceId>();
            foreach (Game.Shared.Profile.ProfileDeckTemplate t in profile.DeckTemplateList.Values) withDeck.Add(t.Champ);
            int created = 0;
            foreach (InventoryMercenaryData m in Obtainable())
            {
                if (m.DeckTemplate == null || Inventory.Count(m.m_Id) == 0 || withDeck.Contains(m.MercenaryTemplate.m_Id)) continue;
                Game.Shared.Profile.ProfileDeckTemplate t = new Game.Shared.Profile.ProfileDeckTemplate();
                t.Name = m.m_Name;
                t.Champ = m.MercenaryTemplate.m_Id;
                t.Sleeve = m.DeckTemplate.m_DeckSleeve;
                foreach (TemplateCardStack c in m.DeckTemplate.m_DeckResources)
                    t.AddCard(c.m_idTemplate, new List<Game.Shared.Mechanics.EGemTypesNew>(), c.m_Count);
                DeckTemplates.Put(t, 0);
                withDeck.Add(t.Champ);
                created++;
            }
            if (created > 0) Debug.Log("[HexRevival] [Mercenaries] " + created + " starter deck(s) created");
        }

        /// <summary>Gives the client the saved parties, once per login (called when a campaign state is built).</summary>
        public static void ApplyPending()
        {
            if (!s_Pending) return;
            PlayerProfile profile = GameClient.Instance.PlayerProfile;
            if (profile == null) return;
            s_Pending = false;
            try { EnsureStarterDecks(profile); }
            catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] starter decks: " + e); }
            try { PushLevels(profile); }
            catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] levels: " + e); }
            try { TrimParties(profile); }
            catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] party sizes: " + e); }
            foreach (KeyValuePair<ulong, CampSysGeneral.Party.ChampionParty> kv in All)
            {
                try
                {
                    profile.SavedChampionParty(kv.Key, kv.Value);
                    Debug.Log("[HexRevival] [Mercenaries] party of " + kv.Key + " given: " + kv.Value.Members.Count + " saved, " + profile.GetPartyForChampion(kv.Key).Count + " held by the client");
                }
                catch (Exception e) { Debug.LogWarning("[HexRevival] [Mercenaries] party " + kv.Key + ": " + e.Message); }
            }
        }

        /// <summary>
        /// A mercenary earned: one more party slot (the game's hint: "You have just earned a mercenary and a party
        /// slot!"; the client reads the slots from the account flag CAMP_PARTYCAP and caps them by race itself).
        /// </summary>
        public static void OnEarned(ResourceId mercItem)
        {
            if (Saves.Current == null) return;
            Saves.Current.Claims.Add("merc:" + mercItem);
            Saves.SaveCurrent();
            RefreshPartyCap(GameClient.Instance.PlayerProfile);
            InventoryMercenaryData data = Singleton<TemplateManager>.Instance.GetInventoryItem(mercItem) as InventoryMercenaryData;
            if (data != null) try { GameClient.Instance.PlayerProfile.UpdateMercLevel(Info(data)); } catch { }
        }

        private static void RefreshPartyCap(PlayerProfile profile)
        {
            if (Saves.Current == null || profile == null) return;
            int n = 0;
            foreach (string c in Saves.Current.Claims) if (c.StartsWith("merc:")) n++;
            // One slot per mercenary earned, 3 at most (BuiltInResources.Campaign.CampaignBasePartyMax). The client adds
            // a free slot for every point of CAMP_PARTYCAP without capping it (UIPartyMercenarySelector.LoadPartyMembers):
            // an account with 50 mercenaries showed 50 slots on the battle panel. Its race limit (GetMaxPartyForRace: 4
            // for humans, 3 for the others) only shows the slots still locked; a human's fourth slot comes from a talent
            // (PlayerProfile.GetUnlockedPartySlots adds BuiltInResources.Campaign.PartySizeBonusTalents). Until 1.2.35
            // the cap was 4, and every race had 4 slots (Talekith 2026-11-19: a coyotle with 4).
            if (Saves.Current.UnlockAll || n > BasePartyMax) n = BasePartyMax;
            if (n > 0) profile.UpdateSingleUserFlag(new Reckoning.Profile.Messages.FlagData { Name = "CAMP_PARTYCAP", Progress = n, Maximum = BasePartyMax });
        }

        private static int BasePartyMax { get { return Game.Shared.Resources.BuiltInResources.Campaign.CampaignBasePartyMax; } }

        /// <summary>
        /// The mercenaries a champion's party can hold, as the client counts its slots: the slots earned (3 at most), plus
        /// the champion's party size talents.
        /// </summary>
        private static int PartySize(PlayerProfile profile, ulong champ)
        {
            int n = 0;
            if (Saves.Current != null) foreach (string c in Saves.Current.Claims) if (c.StartsWith("merc:")) n++;
            if (Saves.Current != null && Saves.Current.UnlockAll) n = BasePartyMax;
            n = Math.Min(n, BasePartyMax);
            PlayerChampion pc = profile.GetPvEChampionById(champ);
            if (pc != null && pc.SourceBits != null && pc.SourceBits.ChampionTalents != null)
                foreach (ResourceId t in pc.SourceBits.ChampionTalents)
                {
                    int bonus;
                    if (Game.Shared.Resources.BuiltInResources.Campaign.PartySizeBonusTalents.TryGetValue(t, out bonus)) n += bonus;
                }
            return n;
        }

        /// <summary>
        /// A party saved with more mercenaries than its champion has slots (parties made when every race had 4) loses
        /// the last ones: the client would show them in slots the champion does not have, and their passives would count.
        /// A mercenary in it twice keeps one place.
        /// </summary>
        private static void TrimParties(PlayerProfile profile)
        {
            bool changed = false;
            foreach (KeyValuePair<ulong, CampSysGeneral.Party.ChampionParty> kv in All)
            {
                if (profile.GetPvEChampionById(kv.Key) == null) continue;
                // A mercenary twice in a party (OnNewbieMunging): its second copy leaves it.
                HashSet<ResourceId> seen = new HashSet<ResourceId>();
                if (kv.Value.Members.RemoveAll(m => !seen.Add(m.Mercenary)) > 0)
                {
                    Debug.Log("[HexRevival] [Mercenaries] party of " + kv.Key + ": a mercenary was in it twice");
                    changed = true;
                }
                int max = PartySize(profile, kv.Key);
                if (kv.Value.Members.Count <= max) continue;
                Debug.Log("[HexRevival] [Mercenaries] party of " + kv.Key + ": " + kv.Value.Members.Count + " members for " + max + " slot(s), the last ones leave it");
                kv.Value.Members.RemoveRange(max, kv.Value.Members.Count - max);
                changed = true;
            }
            if (changed) Save();
        }

        /// <summary>
        /// ClientCampaignManager.checkNewbiePartyMunging (Harmony prefix; false skips it): a mercenary won in the campaign
        /// (Katsuhiro, Augustine...) gets its starter deck as a deck template and joins the champion's party. The client
        /// adds it without looking at the party's slots or members: a full party got a fifth member in a slot the champion
        /// does not have (mornox, Talekith 2026-11-21: it vanished once taken out), and a mercenary already in it a second
        /// copy. Then only the deck template is made, and the party is left as it is.
        /// </summary>
        public static bool OnNewbieMunging(ulong champ, string mercItem)
        {
            try
            {
                PlayerProfile profile = GameClient.Instance.PlayerProfile;
                ResourceId item;
                InventoryMercenaryData data = ResourceId.TryParse(mercItem, out item) ? Singleton<TemplateManager>.Instance.GetInventoryItem(item) as InventoryMercenaryData : null;
                if (profile == null || data == null || data.MercenaryTemplate == null) return true;
                List<PlayerProfile.PartyMember> members = profile.GetPartyForChampion(champ);
                int count = members != null ? members.Count : 0;
                bool inParty = members != null && members.Exists(m => m.MercTemplate != null && m.MercTemplate.Id == data.MercenaryTemplate.Id);
                if (!inParty && count < PartySize(profile, champ)) return true;
                Debug.Log("[HexRevival] [Mercenaries] " + data.m_Name + " won by " + champ + ": " + (inParty ? "already in the party" : "the party is full (" + count + ")") + ", not added");
                EnsureStarterDecks(profile);
                return false;
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] new mercenary: " + e); return true; }
        }

        /// <summary>ClientCampaignManager.SaveChampionParty (Harmony prefix): saves the party and answers with it.</summary>
        public static void OnSaveParty(CampSysGeneral.Party.ChampionParty party, ClientCampaignManager.PartyMembersCallback callback)
        {
            if (party == null) return;
            All[party.ChampionID] = party;
            Save();
            Debug.Log("[HexRevival] [Mercenaries] party of " + party.ChampionID + ": " + party.Members.Count + " member(s)");
            if (callback != null) Campaign.Enqueue(() => callback(party.ChampionID, party));
        }

        /// <summary>
        /// The deck a mercenary plays for this champion (a player deck refilled from its party deck template, 0 if
        /// none) and its MercenaryTemplate id. mercItem: the InventoryMercenaryData id the client sent.
        /// </summary>
        public static ulong BattleDeck(ulong champ, string mercItem, out ResourceId mercTemplate)
        {
            mercTemplate = ResourceId.Invalid;
            CampSysGeneral.Party.ChampionParty party;
            ResourceId item;
            if (string.IsNullOrEmpty(mercItem) || !ResourceId.TryParse(mercItem, out item) || !item.IsValid || !All.TryGetValue(champ, out party)) return 0;
            InventoryMercenaryData data = Singleton<TemplateManager>.Instance.GetInventoryItem(item) as InventoryMercenaryData;
            CampSysGeneral.Party.ChampionParty.ChampionPartyMember member = party.Members.Find(m => m.Mercenary == item);
            if (data == null || data.MercenaryTemplate == null || member == null) return 0;
            Game.Shared.Profile.ProfileDeckTemplate t = DeckTemplates.Get(member.DeckTemplate);
            if (t == null) return 0;
            mercTemplate = AtLevel(data, Level(item)).Id;   // its upgraded version once leveled (see Level)
            t.Champ = mercTemplate;
            return Decks.FromTemplate(champ, t);
        }

        /// <summary>
        /// MercenaryTemplate ids of a champion's party (each at its upgrade level), for the party passives. The game adds
        /// every party member's "Party:" abilities to the fighter's simulacrum card (AuthoritativeSessionBase.
        /// InstantiateChampionCard / InstantiateMercenaryCard, partyMembers), a list the campaign server sent with the
        /// battle; the local session loads the deck without it (StandaloneSession.HasDeckAndChampInfo returns false),
        /// so no party passive was ever applied. The mercenary playing the battle (fighter, its item id) is left out: its
        /// passive is for the others (GooseChase 2026-11-21: Corinth the Iconoclast's dungeon Sanctum of Suffering only
        /// came when another party member fought; the Dingler King and the Scion of Uruunaz got their own until 1.2.40).
        /// Null if no other member is left.
        /// </summary>
        public static List<ResourceId> PartyTemplateIds(ulong champ, string fighter)
        {
            CampSysGeneral.Party.ChampionParty party;
            if (!All.TryGetValue(champ, out party) || party.Members.Count == 0) return null;
            List<ResourceId> res = new List<ResourceId>();
            ResourceId playing;
            if (string.IsNullOrEmpty(fighter) || !ResourceId.TryParse(fighter, out playing)) playing = ResourceId.Invalid;
            foreach (CampSysGeneral.Party.ChampionParty.ChampionPartyMember m in party.Members)
            {
                if (playing.IsValid && m.Mercenary == playing) continue;
                InventoryMercenaryData data = Singleton<TemplateManager>.Instance.GetInventoryItem(m.Mercenary) as InventoryMercenaryData;
                MercenaryTemplate t = AtLevel(data, Math.Max(m.Upgrade + 1, Level(m.Mercenary)));
                if (t != null) res.Add(t.Id);
            }
            return res.Count > 0 ? res : null;
        }

        // ------------------------------------------------------------------
        // Leveling
        // ------------------------------------------------------------------
        //
        // The client's mercenary sheet (UICampaignCharacterSheet: level arrows, "Challenges n/2", the upgrade button and its
        // gold cost) reads a MercLeveling per mercenary (PlayerProfile.GetMercLevel: Level, Challenge, ChallengeReq,
        // GoldCost) and upgrades with the profile request "mercupd" (Profile.Network.MercAction), answered with a
        // MercLevelingResponse. Each level is the mercenary template's upgrade (m_UpgradeTemplateId, up to its
        // MaxUpgradeLevel). A 2016 Steam forum thread (which one: not noted when it was read): two won "mercenary challenge" dungeon battles plus 25,000
        // gold per upgrade; the client's own default is 2 challenges (PlayerProfile.GetCurrentMercenaryUpgradeTemplate).
        // Where the challenges are: see Dungeons.PickMercNode (PLACEHOLDER). Not reproduced before 1.2.19.

        /// <summary>Gold per upgrade (the 2016 Steam thread; the same for every level and mercenary: PLACEHOLDER).</summary>
        public const int UpgradeGold = 25000;

        /// <summary>
        /// What an upgrade costs this account: UpgradeGold, divided by the gold price divisor when the account's option
        /// says so (Saves.Info.MercGoldDivisor, off by default; Talekith 2026-11-30).
        /// </summary>
        public static int UpgradeCost { get { return Saves.Current != null && Saves.Current.MercGoldDivisor ? Store.Gold(UpgradeGold) : UpgradeGold; } }
        /// <summary>Challenges per upgrade (the 2016 Steam thread; Src.Game: the client's default).</summary>
        public const int ChallengesPerLevel = 2;

        private class Lvl { public int Level = 1, Challenges; }
        private static Dictionary<ResourceId, Lvl> s_Levels;
        private static string s_LevelsFrom;
        private static string LevelsPath { get { return Saves.File("merc_levels.txt"); } }

        // File: one line per mercenary: merc item id|level|challenges
        private static Dictionary<ResourceId, Lvl> Levels
        {
            get
            {
                if (s_Levels != null && s_LevelsFrom == LevelsPath) return s_Levels;
                s_LevelsFrom = LevelsPath;
                s_Levels = new Dictionary<ResourceId, Lvl>();
                try
                {
                    foreach (string line in SaveFile.Lines(LevelsSpec(LevelsPath)))
                    {
                        string[] p = line.Split('|');
                        ResourceId id;
                        int lv, ch;
                        if (p.Length < 3 || !ResourceId.TryParse(p[0], out id) || !int.TryParse(p[1], out lv) || !int.TryParse(p[2], out ch)) continue;
                        s_Levels[id] = new Lvl { Level = Math.Max(1, lv), Challenges = Math.Max(0, ch) };
                    }
                }
                catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] levels: " + e); }
                return s_Levels;
            }
        }

        private static void SaveLevels()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<ResourceId, Lvl> kv in Levels) sb.Append(kv.Key).Append('|').Append(kv.Value.Level).Append('|').Append(kv.Value.Challenges).Append('\n');
                SaveFile.Write(LevelsPath, sb.ToString());
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] save levels: " + e); }
        }

        /// <summary>The mercenary's level (1 = its base template).</summary>
        public static int Level(ResourceId mercItem) { Lvl l; return Levels.TryGetValue(mercItem, out l) ? l.Level : 1; }

        private static Lvl LvlOf(ResourceId mercItem)
        {
            Lvl l;
            if (!Levels.TryGetValue(mercItem, out l)) Levels[mercItem] = l = new Lvl();
            return l;
        }

        /// <summary>The mercenary's template at a level (its base template, upgraded level - 1 times as far as it goes).</summary>
        public static MercenaryTemplate AtLevel(InventoryMercenaryData data, int level)
        {
            MercenaryTemplate t = data != null ? data.MercenaryTemplate : null;
            for (int i = 1; t != null && i < level; i++)
            {
                MercenaryTemplate up = MercenaryTemplate.GetUpgradeTemplate(t);
                if (up == null) break;
                t = up;
            }
            return t;
        }

        private static int MaxLevel(InventoryMercenaryData data)
        {
            int n = 1;
            MercenaryTemplate t = data != null ? data.MercenaryTemplate : null;
            while (t != null && (t = MercenaryTemplate.GetUpgradeTemplate(t)) != null && n < 10) n++;
            return n;
        }

        /// <summary>A mercenary's leveling (inventory id), null if unknown: the reward window's "Challenge Completed" line needs it.</summary>
        public static MercLeveling InfoOf(string mercItem)
        {
            ResourceId id;
            if (string.IsNullOrEmpty(mercItem) || !ResourceId.TryParse(mercItem, out id) || !id.IsValid) return null;
            InventoryMercenaryData data = Singleton<TemplateManager>.Instance.GetInventoryItem(id) as InventoryMercenaryData;
            return data != null ? Info(data) : null;
        }

        private static MercLeveling Info(InventoryMercenaryData data)
        {
            Lvl l = LvlOf(data.m_Id);
            return new MercLeveling { MercId = data.m_Id, Level = l.Level, Challenge = l.Challenges, ChallengeReq = ChallengesPerLevel, GoldCost = UpgradeCost, Owned = true };
        }

        /// <summary>The client's leveling data of every owned mercenary (login, after the templates are parsed).</summary>
        public static void PushLevels(PlayerProfile profile)
        {
            if (profile == null) return;
            int n = 0;
            foreach (InventoryMercenaryData m in Obtainable())
            {
                if (Inventory.Count(m.m_Id) == 0) continue;
                try { profile.UpdateMercLevel(Info(m)); n++; }
                catch (Exception e) { Debug.LogWarning("[HexRevival] [Mercenaries] level " + m.m_Name + ": " + e.Message); return; }
            }
            Debug.Log("[HexRevival] [Mercenaries] leveling data of " + n + " mercenaries given");
        }

        /// <summary>A mercenary challenge won by this mercenary (its item id as the client sent it).</summary>
        public static void AddChallenge(string mercItem)
        {
            ResourceId id;
            if (string.IsNullOrEmpty(mercItem) || !ResourceId.TryParse(mercItem, out id) || !id.IsValid) return;
            InventoryMercenaryData data = Singleton<TemplateManager>.Instance.GetInventoryItem(id) as InventoryMercenaryData;
            if (data == null) return;
            Lvl l = LvlOf(id);
            if (l.Level >= MaxLevel(data)) return;
            if (l.Challenges < ChallengesPerLevel) l.Challenges++;
            SaveLevels();
            try { GameClient.Instance.PlayerProfile.UpdateMercLevel(Info(data)); } catch { }
            Debug.Log("[HexRevival] [Mercenaries] challenge for " + data.m_Name + ": " + l.Challenges + "/" + ChallengesPerLevel);
            Notices.Show(Loc.Get("merc_challenge", data.m_Name, l.Challenges, ChallengesPerLevel));
        }

        /// <summary>Profile.Network.MercAction (Harmony prefix): the mercenary sheet's upgrade button.</summary>
        public static void OnMercAction(ResourceId mercItem, int challenges, int payGold, Action<CustomNetworkResponse<Game.Shared.Profile.Network.Response>> notify)
        {
            CustomNetworkResponse<Game.Shared.Profile.Network.Response> rsp = new CustomNetworkResponse<Game.Shared.Profile.Network.Response>();
            InventoryMercenaryData data = Singleton<TemplateManager>.Instance.GetInventoryItem(mercItem) as InventoryMercenaryData;
            Saves.Info s = Saves.Current;
            Lvl l = data != null ? LvlOf(mercItem) : null;
            string error = data == null || s == null ? "unknown mercenary" : l.Level >= MaxLevel(data) ? "maximum level"
                : l.Challenges < ChallengesPerLevel ? "challenges missing" : s.Gold < UpgradeCost ? "not enough gold" : null;
            if (error != null)
            {
                Debug.LogWarning("[HexRevival] [Mercenaries] upgrade refused: " + error);
                // Not a MercLevelingResponse: the client shows its "Mercenary_Upgrade_Response_Error" alert. (Its button
                // only asks when the challenges are done and the gold is there.)
                rsp.Message = new Game.Shared.Profile.Network.Response { Envelope = EncData.Encode(new MercLeveling { MercId = mercItem }) };
            }
            else
            {
                s.Gold -= UpgradeCost;
                Saves.SaveCurrent();
                l.Level++;
                l.Challenges = 0;
                SaveLevels();
                Debug.Log("[HexRevival] [Mercenaries] " + data.m_Name + " upgraded to level " + l.Level);
                MercLevelingResponse r = new MercLevelingResponse { LevelInfo = Info(data), AccountGold = s.Gold };
                rsp.Message = new Game.Shared.Profile.Network.Response { Envelope = EncData.Encode(r) };
            }
            if (notify != null) Campaign.Enqueue(() => notify(rsp));
        }

        /// <summary>The upgrade price shown by the mercenary sheets again (the option or the divisor changed).</summary>
        public static void RefreshCosts()
        {
            try { if (GameClient.Instance != null && GameClient.Instance.PlayerProfile != null) PushLevels(GameClient.Instance.PlayerProfile); }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [Mercenaries] costs: " + e.Message); }
        }

        // ------------------------------------------------------------------
        // Dismissing
        // ------------------------------------------------------------------
        //
        // Talekith (2026-11-30): mercenaries a player will never use pile up in the party screen's list, with no way to
        // get rid of them. Not in the original game. A mercenary is dismissed from its sheet (MercSheetUi): it leaves the
        // inventory and every party, for DismissGoldPerRarity gold times its rarity (Common 1 to Legendary 4; the
        // player's proposal). Its level, its deck template and its deck's cards stay: found again, it comes back as it was.

        /// <summary>Gold per rarity step for a dismissed mercenary (Talekith's proposal, 2026-11-30: PLACEHOLDER).</summary>
        public const int DismissGoldPerRarity = 1000;

        /// <summary>The gold a mercenary item is dismissed for (1000 × 1-4 by rarity).</summary>
        public static int DismissGold(InventoryMercenaryData m)
        {
            int tier = m != null ? Crafting.Tier(m.m_Rarity) : -1;
            return DismissGoldPerRarity * (tier < 0 ? 1 : tier + 1);
        }

        /// <summary>The owned mercenary item of a mercenary template (any of its levels), null if none.</summary>
        public static InventoryMercenaryData OwnedOf(MercenaryTemplate t)
        {
            if (t == null) return null;
            foreach (InventoryMercenaryData m in Obtainable())
            {
                if (Inventory.Count(m.m_Id) == 0) continue;
                for (MercenaryTemplate at = m.MercenaryTemplate; at != null; at = MercenaryTemplate.GetUpgradeTemplate(at))
                {
                    if (at.Id == t.Id) return m;
                    if (MercenaryTemplate.GetUpgradeTemplate(at) == at) break;
                }
            }
            return null;
        }

        /// <summary>Whether mercenaries can be dismissed on this account (offline, not "unlock everything").</summary>
        public static bool CanDismiss { get { return Saves.Current != null && !Saves.IsOnline && !Saves.Current.UnlockAll; } }

        /// <summary>How many copies of a mercenary item the save owns (an older save or a reward can hold several).</summary>
        public static int Copies(InventoryMercenaryData m) { return m != null ? Inventory.Count(m.m_Id) : 0; }

        /// <summary>
        /// Dismisses copies of an owned mercenary, its gold given per copy. The parties lose it only when no copy is left.
        /// Until 1.2.46 every copy went for one copy's gold (TalekithOP, 2026-12-01). Returns the gold, 0 if refused.
        /// </summary>
        public static int Dismiss(InventoryMercenaryData m, int copies)
        {
            int have = Copies(m);
            copies = Math.Min(copies, have);
            if (m == null || !CanDismiss || copies <= 0) return 0;
            PlayerProfile profile = GameClient.Instance.PlayerProfile;
            int gold = DismissGold(m) * copies;
            Inventory.Remove(m.m_Id, copies);
            int left = copies;
            foreach (PlayerInventoryItem i in profile.InventoryItems.ToArray())
            {
                if (left <= 0) break;
                if (i.TemplateId != m.m_Id) continue;
                profile.RemoveInventoryItem(i.ItemUid);
                left--;
            }
            if (Copies(m) == 0)
            {
                foreach (KeyValuePair<ulong, CampSysGeneral.Party.ChampionParty> kv in All)
                {
                    if (kv.Value.Members.RemoveAll(x => x.Mercenary == m.m_Id) == 0) continue;
                    try { profile.SavedChampionParty(kv.Key, kv.Value); }
                    catch (Exception e) { Debug.LogWarning("[HexRevival] [Mercenaries] party " + kv.Key + ": " + e.Message); }
                }
                Save();
            }
            Saves.Current.Gold += gold;
            Saves.SaveCurrent();
            profile.UpdateBalance((int)Saves.Current.Gold, (int)Saves.Current.Platinum);
            Debug.Log("[HexRevival] [Mercenaries] " + copies + " x " + m.m_Name + " dismissed for " + gold + " gold (" + Copies(m) + " left)");
            return gold;
        }

        /// <summary>True for a mercenary's template (a deck whose champion is a mercenary is played by it).</summary>
        public static bool IsMercenary(ResourceId template)
        {
            return template.IsValid && Singleton<TemplateManager>.Instance.Mercenaries.ContainsKey(template);
        }

        private static void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<ulong, CampSysGeneral.Party.ChampionParty> kv in All)
                {
                    sb.Append(kv.Key).Append('|');
                    foreach (CampSysGeneral.Party.ChampionParty.ChampionPartyMember m in kv.Value.Members)
                        sb.Append(m.Mercenary).Append(':').Append(m.DeckTemplate).Append(':').Append(m.Upgrade).Append(';');
                    sb.Append('\n');
                }
                SaveFile.Write(FilePath, sb.ToString());
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] save: " + e); }
        }
    }
}
