using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Local saves, which play the part of player accounts. Each save is a folder
    /// HexRevivalSaves/&lt;name&gt;/ holding account.txt (settings, gold), collection.txt (cards owned,
    /// progression mode only), decks.txt, champions.txt and campaign.txt.
    ///
    /// All saves work the same way (cards are earned by playing); a save created with "unlock
    /// everything" simply owns every card and every equipment from the start.
    /// </summary>
    public static class Saves
    {
        public class Info
        {
            public string Name;
            /// <summary>Folder outside the account list (quest simulation), null for accounts.</summary>
            public string Folder;
            /// <summary>account.txt could not be read: the account is listed, and read again before it is opened (Reread).</summary>
            public bool Unreadable;
            public bool UnlockAll;
            public long Gold;
            public long Platinum;
            public DateTime LastPlayed;
            // Account level (see Progression).
            public int AccountLevel = 1;
            public int AccountXp;          // total account XP
            public int XpInPeriod;         // XP earned in the current daily period
            public DateTime PeriodStart;   // first win of the current daily period
            /// <summary>The game's tutorial is to be played at the next login (chosen when the account was created).</summary>
            public bool TutorialPending;
            public int CosmicCoins;        // Cosmic Coins (earned at the Cosmic tier of the ladders)
            /// <summary>
            /// What sold for platinum sells for gold (platinum cannot be earned offline, only by cheats or chosen at
            /// creation). Chosen when the account is created; always on for "unlock everything" accounts.
            /// </summary>
            public bool GoldPrices = true;
            /// <summary>
            /// What a platinum is worth in gold (Criesener, 2026-11-01: chosen per account, Store.DefaultGoldPerPlatinum by
            /// default): what sold for platinum (boosters, decks, entries) costs that many gold per platinum.
            /// </summary>
            public int GoldPerPlatinum = Store.DefaultGoldPerPlatinum;
            /// <summary>
            /// What a Siege Sack and a Cosmic Coin are worth in gold (user 2026-11-17, after Talekith: Cosmic Coins cannot
            /// be earned offline): with GoldPrices, the Prize Exchange sells for gold at these rates, as platinum does.
            /// </summary>
            public int GoldPerSiegeSack = Store.DefaultGoldPerPrize, GoldPerCosmicCoin = Store.DefaultGoldPerPrize;
            /// <summary>
            /// Every price that was gold in the original (stardust, Wheel of Fate spins) is divided by it
            /// (Criesener, 2026-11-01: chosen per account; 1 = the original prices).
            /// </summary>
            public int GoldDivisor = 1;
            /// <summary>
            /// Every gem in PvE decks (campaign, dungeons), not only the Standard and class gems the PvE format allows
            /// (Src.Game: GemHelper.IsGemLegalInFormat); the arena already allows every gem (mornox, 2026-10-30). Off by
            /// default, as in the original game.
            /// </summary>
            public bool AllGems;
            /// <summary>
            /// Breaking down and crafting (see Crafting): off by default, also for the accounts made before it existed
            /// (Criesener, 2026-10-31); never on "unlock everything" accounts.
            /// </summary>
            public bool Crafting;
            /// <summary>
            /// "Additional items in the store" (user 2026-11-02): products the original store did not sell, for players
            /// who would rather buy than wait for an event or open chests: the PvE full sets (see PveFullSets, Criesener's
            /// idea) and the holiday gift boxes (see SpecialPacks). Off by default, also for the accounts made before it
            /// existed; never on "unlock everything" accounts, which own everything.
            /// </summary>
            public bool ExtraStore;
            /// <summary>
            /// "Cheaper campaign packs" (user 2026-11-04): the campaign packs at the mod's reduced prices instead of the
            /// normal ones (Store.CampaignPackGold). Off by default, also for the accounts made before it existed.
            /// </summary>
            public bool CheapPacks;
            /// <summary>
            /// Wheel of Fate upgrades of a primal chest (Zymmer's proposal, user 2026-11-03): a chest cannot go above primal,
            /// so each upgrade beyond it gives a random PvP card and a random PvE card of the chest's set instead (see
            /// Packs.Spin). On by default, also for the accounts made before it existed; changed in Settings, Account tab.
            /// </summary>
            public bool PrimalBonus = true;
            /// <summary>
            /// The original's daily account XP limit (Progression.DailyCap: 4,000, 8,000 from level 20). Off by default, also
            /// for the accounts made before it was an option (ZymmerOP 2026-11-19: no reason to keep it offline); changed in
            /// Settings, Account tab. The doubled first 1,200 XP of each period stay either way.
            /// </summary>
            public bool DailyXpLimit;
            /// <summary>Champion levels up to 20 (LevelCap). Off by default: beyond the original game.</summary>
            public bool Level20;
            /// <summary>With Level20: each class's level 30 talent can be taken at level 20 (LevelCap). Off by default.</summary>
            public bool Level30Talent;
            /// <summary>
            /// Crafting with one gem per color and no rarity (Crafting.Unified; Talekith 2026-11-30): a card breaks down into
            /// 1/10/100/1000 gems by rarity and crafts for twice that. Off by default: beyond the mod's own crafting rules.
            /// </summary>
            public bool UnifiedGems;
            /// <summary>The gold price divisor also divides the mercenary upgrade price (Mercenaries.UpgradeCost; Talekith 2026-11-30). Off by default.</summary>
            public bool MercGoldDivisor;
            /// <summary>One-time rewards already received ("champion:reward" keys).</summary>
            public HashSet<string> Claims = new HashSet<string>();
        }

        public const long UnlockedGold = 100000;

        private static Info s_Current;

        /// <summary>The save in use (null before an account is chosen).</summary>
        public static Info Current { get { return s_Current; } }

        private static string RootDir { get { return Path.Combine(LocalServer.Root, "HexRevivalSaves"); } }

        /// <summary>The folder of a save.</summary>
        public static string FolderOf(Info i) { return i.Folder ?? Path.Combine(RootDir, i.Name); }

        /// <summary>Path of a file of the current save.</summary>
        public static string File(string name)
        {
            if (s_Current == null) throw new InvalidOperationException("no save selected");
            return Path.Combine(s_Current.Folder ?? Path.Combine(RootDir, s_Current.Name), name);
        }

        /// <summary>Replaces the save in use without logging in (quest simulation); returns the previous one.</summary>
        internal static Info Swap(Info save)
        {
            Info old = s_Current;
            s_Current = save;
            return old;
        }

        /// <summary>Saves, most recently played first.</summary>
        public static List<Info> List()
        {
            List<Info> res = new List<Info>();
            if (Directory.Exists(RootDir))
                foreach (string dir in Directory.GetDirectories(RootDir))
                {
                    Info i = Read(Path.GetFileName(dir));
                    if (i != null) res.Add(i);
                }
            res.Sort((a, b) => b.LastPlayed.CompareTo(a.LastPlayed));
            return res;
        }

        /// <summary>The folder (in HexRevivalSaves) deleted accounts are moved to.</summary>
        public const string DeletedDir = "_deleted";

        /// <summary>
        /// Deletes an offline account (user 2026-11-17): its folder leaves the list, moved to HexRevivalSaves\_deleted
        /// under its name and the date, from where it can still be brought back by hand. Returns where it went (null: not done).
        /// </summary>
        public static string Delete(Info i)
        {
            if (i == null || i.Folder != null || string.IsNullOrEmpty(i.Name) || i.Name == DeletedDir) return null;   // not the online account
            string from = Path.Combine(RootDir, i.Name);
            if (!Directory.Exists(from)) return null;
            string bin = Path.Combine(RootDir, DeletedDir);
            Directory.CreateDirectory(bin);
            string to = Path.Combine(bin, i.Name + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            Directory.Move(from, to);
            SaveFile.Forget(from);
            if (s_Current != null && s_Current.Folder == null && s_Current.Name == i.Name) s_Current = null;
            UnityEngine.Debug.Log("[HexRevival] [Saves] account " + i.Name + " deleted (moved to " + to + ")");
            return to;
        }

        /// <summary>Why a name cannot be used (null if it can).</summary>
        public static string CheckName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Trim().Length == 0) return "account_name_empty";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Trim() != name || name.Length > 32) return "account_name_invalid";
            if (Directory.Exists(Path.Combine(RootDir, name)) || name == DeletedDir) return "account_name_taken";
            return null;
        }

        /// <summary>
        /// A new account. On progression accounts, the player chooses the gold and platinum to start with (0 by
        /// default), whether platinum prices are converted to gold, the gold a platinum is worth and the divisor of
        /// the gold prices (0: the defaults).
        /// </summary>
        public static Info Create(string name, bool unlockAll, bool tutorial = false, bool goldPrices = true, long gold = 0, long platinum = 0, bool allGems = false, bool crafting = false,
            int goldPerPlatinum = 0, int goldDivisor = 0, bool extraStore = false, bool cheapPacks = false, int goldPerSack = 0, int goldPerCosmic = 0)
        {
            Directory.CreateDirectory(Path.Combine(RootDir, name));
            Info i = new Info { Name = name, UnlockAll = unlockAll, LastPlayed = DateTime.Now, TutorialPending = tutorial };
            i.Gold = unlockAll ? UnlockedGold : Math.Max(0, gold);
            i.Platinum = unlockAll ? 0 : Math.Max(0, platinum);
            i.GoldPrices = unlockAll || goldPrices;
            if (!unlockAll && goldPerPlatinum > 0) i.GoldPerPlatinum = goldPerPlatinum;
            if (!unlockAll && goldPerSack > 0) i.GoldPerSiegeSack = goldPerSack;
            if (!unlockAll && goldPerCosmic > 0) i.GoldPerCosmicCoin = goldPerCosmic;
            if (!unlockAll && goldDivisor > 0) i.GoldDivisor = goldDivisor;
            i.AllGems = allGems;
            i.Crafting = !unlockAll && crafting;
            i.ExtraStore = !unlockAll && extraStore;
            i.CheapPacks = !unlockAll && cheapPacks;
            Write(i);
            return i;
        }

        /// <summary>The save with this name, created (everything unlocked) if missing.</summary>
        public static Info FindOrCreate(string name)
        {
            foreach (Info i in List()) if (string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return Create(CheckName(name) == null ? name : "Offline", true);
        }

        /// <summary>
        /// The files that must open before this account is played: all of its own, and the ones every account shares. The game
        /// would count a locked one as empty and save over it.
        /// </summary>
        public static List<string> FilesOf(Info i)
        {
            List<string> res = new List<string>();
            string dir = FolderOf(i);
            if (Directory.Exists(dir))
                foreach (string f in Directory.GetFiles(dir))
                    if ((f.EndsWith(".txt") || f.EndsWith(".json")) && !res.Contains(f)) res.Add(f);
            foreach (string f in new[] { "decks_common.txt", "decks_common_ai.json", "deck_ids.txt", "ai_defaults.json", "siege_world.json" })
                res.Add(Path.Combine(RootDir, f));
            return res;
        }

        /// <summary>
        /// The account's files that are read before the login, each with its backup (see SaveFile). The others (json: arena,
        /// battlegrounds, siege, AI settings) are only checked for a lock.
        /// </summary>
        public static List<SaveFile.Spec> SpecsOf(Info i)
        {
            string dir = FolderOf(i);
            return new List<SaveFile.Spec>
            {
                AccountSpec(Path.Combine(dir, "account.txt")),
                Champions.FileSpec(Path.Combine(dir, "champions.txt")),
                Campaign.FileSpec(Path.Combine(dir, "campaign.txt")),
                Quests.FileSpec(Path.Combine(dir, "quests.txt")),
                Dungeons.FileSpec(Path.Combine(dir, "dungeons.txt")),
                Decks.FileSpec(Path.Combine(dir, "decks.txt")),
                Decks.FileSpec(Decks.CommonPath),
                DeckTemplates.FileSpec(Path.Combine(dir, "decktemplates.txt")),
                Collection.FileSpec(Path.Combine(dir, "collection.txt")),
                Collection.FileSpec(Path.Combine(dir, "collection_extended.txt")),
                Inventory.FileSpec(Path.Combine(dir, "inventory.txt")),
                Mercenaries.PartiesSpec(Path.Combine(dir, "parties.txt")),
                Mercenaries.LevelsSpec(Path.Combine(dir, "merc_levels.txt")),
                Packs.FileSpec(Path.Combine(dir, "chests.txt"))
            };
        }

        private static SaveFile.Spec AccountSpec(string path) { return new SaveFile.Spec { Path = path, Valid = line => line.IndexOf('=') > 0 }; }

        /// <summary>The account as its file says now (the list may date from when the file was locked).</summary>
        public static Info Reread(Info i) { return i.Folder != null ? OpenOnline(true) : Read(i.Name, true) ?? i; }

        /// <summary>Selects the save used by the next login.</summary>
        public static void Select(Info save)
        {
            s_Current = save;
            save.LastPlayed = DateTime.Now;
            Write(save);
            Campaign.Reset();
            Debug.Log("[HexRevival] [Saves] account '" + save.Name + "'" + (save.UnlockAll ? " (unlock all)" : ""));
        }

        /// <summary>Saves the current account settings (gold...).</summary>
        public static void SaveCurrent()
        {
            if (s_Current != null) Write(s_Current);
        }

        // ------------------------------------------------------------------
        // The online profile's account
        // ------------------------------------------------------------------

        /// <summary>
        /// The account the online profile plays with: not one of the offline accounts (its own folder, outside the
        /// account list), everything unlocked. Decks outside the campaign are shared by every account anyway.
        /// </summary>
        private static string OnlineDir { get { return Path.Combine(LocalServer.Root, "HexRevivalOnline" + Instance.Suffix); } }

        public static Info Online { get { return OpenOnline(false); } }

        private static Info OpenOnline(bool open)
        {
            Info i = ReadFrom(OnlineDir, "account.txt", open) ?? new Info { UnlockAll = true, Gold = UnlockedGold, LastPlayed = DateTime.Now };
            i.Folder = OnlineDir;
            i.Name = string.IsNullOrEmpty(OnlineProfile.Current.Name) ? "Online" : OnlineProfile.Current.Name;
            i.UnlockAll = true;
            i.GoldPrices = true;
            i.GoldPerPlatinum = Store.DefaultGoldPerPlatinum;
            i.GoldDivisor = 1;
            return i;
        }

        /// <summary>Logged in with the online profile: the solo features (cheats...) are hidden.</summary>
        public static bool IsOnline { get { return s_Current != null && s_Current.Folder == OnlineDir; } }

        private static Info Read(string name, bool open = false)
        {
            Info i = ReadFrom(Path.Combine(RootDir, name), "account.txt", open);
            if (i != null) i.Name = name;
            return i;
        }

        /// <summary>open: to play it (its backup is made or used). Otherwise only to list it.</summary>
        private static Info ReadFrom(string dir, string file, bool open)
        {
            string path = Path.Combine(dir, file);
            string name = Path.GetFileName(dir);
            if (!SaveFile.Exists(path)) return null;
            Info i = new Info { Name = name };
            try
            {
                foreach (string line in open ? SaveFile.Lines(AccountSpec(path)) : new List<string>(System.IO.File.ReadAllLines(path)))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                    if (k == "unlock") i.UnlockAll = v == "1";
                    else if (k == "gold") long.TryParse(v, out i.Gold);
                    else if (k == "platinum") long.TryParse(v, out i.Platinum);
                    else if (k == "lastplayed") { long t; if (long.TryParse(v, out t)) i.LastPlayed = new DateTime(t); }
                    else if (k == "level") int.TryParse(v, out i.AccountLevel);
                    else if (k == "xp") int.TryParse(v, out i.AccountXp);
                    else if (k == "xpperiod") int.TryParse(v, out i.XpInPeriod);
                    else if (k == "periodstart") { long t; if (long.TryParse(v, out t)) i.PeriodStart = new DateTime(t); }
                    else if (k == "tutorial") i.TutorialPending = v == "1";
                    else if (k == "cosmic") int.TryParse(v, out i.CosmicCoins);
                    else if (k == "goldprices") i.GoldPrices = v != "0";
                    else if (k == "goldperplat") { int n; if (int.TryParse(v, out n) && n > 0) i.GoldPerPlatinum = n; }
                    else if (k == "goldpersack") { int n; if (int.TryParse(v, out n) && n > 0) i.GoldPerSiegeSack = n; }
                    else if (k == "goldpercosmic") { int n; if (int.TryParse(v, out n) && n > 0) i.GoldPerCosmicCoin = n; }
                    else if (k == "golddivisor") { int n; if (int.TryParse(v, out n) && n > 0) i.GoldDivisor = n; }
                    else if (k == "allgems") i.AllGems = v == "1";
                    else if (k == "crafting") i.Crafting = v == "1";
                    else if (k == "extrastore") i.ExtraStore = v == "1";
                    else if (k == "cheappacks") i.CheapPacks = v == "1";
                    else if (k == "primalbonus") i.PrimalBonus = v != "0";
                    else if (k == "xplimit") i.DailyXpLimit = v == "1";
                    else if (k == "level20") i.Level20 = v == "1";
                    else if (k == "level30talent") i.Level30Talent = v == "1";
                    else if (k == "unifiedgems") i.UnifiedGems = v == "1";
                    else if (k == "mercgolddivisor") i.MercGoldDivisor = v == "1";
                    else if (k == "claims") i.Claims.UnionWith(v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                }
            }
            // Listed all the same: an account whose file was locked looked deleted.
            catch (Exception e) { Debug.LogError("[HexRevival] [Saves] read " + name + ": " + e.Message); return new Info { Name = name, Unreadable = true, LastPlayed = System.IO.File.GetLastWriteTime(System.IO.File.Exists(path) ? path : path + ".bak") }; }
            return i;
        }

        private static void Write(Info i)
        {
            try
            {
                string dir = i.Folder ?? Path.Combine(RootDir, i.Name);
                Directory.CreateDirectory(dir);
                SaveFile.WriteLines(Path.Combine(dir, "account.txt"), new List<string> {
                    "unlock=" + (i.UnlockAll ? "1" : "0"),
                    "gold=" + i.Gold,
                    "platinum=" + i.Platinum,
                    "lastplayed=" + i.LastPlayed.Ticks,
                    "level=" + i.AccountLevel,
                    "xp=" + i.AccountXp,
                    "xpperiod=" + i.XpInPeriod,
                    "periodstart=" + i.PeriodStart.Ticks,
                    "tutorial=" + (i.TutorialPending ? "1" : "0"),
                    "cosmic=" + i.CosmicCoins,
                    "goldprices=" + (i.GoldPrices ? "1" : "0"),
                    "goldperplat=" + i.GoldPerPlatinum,
                    "goldpersack=" + i.GoldPerSiegeSack,
                    "goldpercosmic=" + i.GoldPerCosmicCoin,
                    "golddivisor=" + i.GoldDivisor,
                    "allgems=" + (i.AllGems ? "1" : "0"),
                    "crafting=" + (i.Crafting ? "1" : "0"),
                    "extrastore=" + (i.ExtraStore ? "1" : "0"),
                    "cheappacks=" + (i.CheapPacks ? "1" : "0"),
                    "primalbonus=" + (i.PrimalBonus ? "1" : "0"),
                    "xplimit=" + (i.DailyXpLimit ? "1" : "0"),
                    "level20=" + (i.Level20 ? "1" : "0"),
                    "level30talent=" + (i.Level30Talent ? "1" : "0"),
                    "unifiedgems=" + (i.UnifiedGems ? "1" : "0"),
                    "mercgolddivisor=" + (i.MercGoldDivisor ? "1" : "0"),
                    "claims=" + string.Join(",", new List<string>(i.Claims).ToArray()) });
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Saves] write " + i.Name + ": " + e.Message); }
        }
    }
}
