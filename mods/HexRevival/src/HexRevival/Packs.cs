using System;
using System.Collections.Generic;
using System.IO;
using Game.Client;
using Game.Client.Network.Profile;
using Game.Shared;
using Game.Shared.Domain;
using Game.Shared.Mechanics;
using Game.Shared.Network.Profile;
using Game.Shared.Resources;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Booster packs opened on the game's Pack Opening screen, their treasure chests and the Wheel of Fate, as in the
    /// original: a bought booster goes to the inventory; opening it (ProfileService.OpenCardPack) drops its cards in the
    /// fountain and gives a treasure chest; the chest can be spun on the Wheel of Fate for gold (SpinWheelOfFate) and is
    /// opened for its loot (OpenChest). Before 1.2.10 packs were opened at purchase, without chest (SirBeastmaster).
    ///
    /// Sources. Src.Game: the requests and their answers; the spin costs (ChestUtils.GetChestSpinCost: 1,200 / 3,100 /
    /// 8,500 / 30,000 gold, Primal chests and free spins 0; the same on the wiki's "Wheels of Fate"); the client's texts: a booster holds "1 Treasure Chest", a
    /// primal pack "1 Legendary Treasure Chest", "Most chests contain a single item. Legendary and Primal chests will have
    /// additional items", and the payout table: 1 / 2 / 3 eyes = paid spin / free spin / upgrade chest; three stars a
    /// mercenary, crowns a PvE card's equipment, hands an upgrade, moons a PvE card, mushrooms sleeves, skulls an alternate
    /// art card, hearts two upgrades, spiders a PvP rare card, each with a paid spin; "1 or 2 gold icons gift Gold. 3 gold
    /// icons gift exclusive rewards", "3 Red Icons gift exclusive rewards". Src.Zymmer: what each set's wheel and chests
    /// held. Src.Survey2014: how often each outcome came, by chest rarity (see Survey). Src.HexServer: 500 / 2,500 gold
    /// for 1 / 2 gold reels. Src.HexCodex: each set's Wheel of Fate and chest sleeves (see Sleeves). Src.Survey2015: what a chest holds, by chest rarity (Zymmer.ChestTable); Src.Survey2014 also which version
    /// (common, uncommon, rare) of a wheel prize came (Zymmer.Wheel*); both as tabulated by Src.HexServer. PLACEHOLDER: the
    /// reel colors' odds; which alternate art; "exclusive rewards" = one of the set's wheel items; a legendary chest 2
    /// items, a primal one 3.
    /// </summary>
    public static class Packs
    {
        private class Chest
        {
            public ulong Id;
            public ETreasureChestType Rarity;
            public EChestSpinStatus Spin;
            public ResourceId Set;   // the booster's card set
            public ResourceId Template = ResourceId.Invalid;   // a campaign pack's item (Howling Plains Pack...), else invalid
            public string LootPack;                             // a campaign pack's loot table (Loot.Open), else null
        }

        /// <summary>Chest instance ids: apart from the inventory's (numbered from 1 at each login).</summary>
        private const ulong ChestBase = 800000000UL;

        private static readonly Dictionary<ulong, Chest> s_Chests = new Dictionary<ulong, Chest>();
        private static ulong s_NextChest = ChestBase + 1;
        private static string FilePath { get { return Saves.File("chests.txt"); } }
        private static readonly System.Random s_Rng = new System.Random();

        // ------------------------------------------------------------------
        // Requests
        // ------------------------------------------------------------------

        /// <summary>Pack opening, wheel and chest requests (null: not one of them).</summary>
        public static object Handle(object args)
        {
            try
            {
                OpenCardPackRequestArgs open = args as OpenCardPackRequestArgs;
                if (open != null) return OpenPacks(open.ItemId, open.OpenAmount);
                SpinWheelOfFateRequestArgs spin = args as SpinWheelOfFateRequestArgs;
                if (spin != null) return Spin(spin.ChestID);
                OpenChestRequestArgs chest = args as OpenChestRequestArgs;
                if (chest != null) return OpenChests(chest.ChestIds);
            }
            catch (Exception e)
            {
                // An exception would leave the screen waiting forever: an error answer instead.
                Debug.LogError("[HexRevival] [Packs] " + args.GetType().Name + ": " + e);
                if (args is OpenCardPackRequestArgs) { OpenCardPackResponse r = Empty<OpenCardPackResponse>(); r.Error = EOpenCardPackError.InternalServerError; return r; }
                if (args is SpinWheelOfFateRequestArgs) { SpinWheelOfFateResponse r = Empty<SpinWheelOfFateResponse>(); r.Error = ESpinWheelOfFateError.InternalServerError; return r; }
                if (args is OpenChestRequestArgs) { OpenChestResponse r = Empty<OpenChestResponse>(); r.Error = EOpenChestError.InternalServerError; return r; }
            }
            return null;
        }

        private static T Empty<T>() where T : new()
        {
            T r = LocalServer.Ok<T>();
            OpenCardPackResponse p = r as OpenCardPackResponse;
            if (p != null) { p.NewCardInstances = new List<card_instance_bits>(); p.NewGemInstances = new List<inventory_bits>(); p.NewChestInstances = new List<chest_bits>(); }
            SpinWheelOfFateResponse s = r as SpinWheelOfFateResponse;
            if (s != null) { s.RewardedItems = new List<inventory_bits>(); s.RewardCards = new List<card_instance_bits>(); s.SpinEntryColors = new List<int>(); s.SpinEntrySymbols = new List<int>(); }
            OpenChestResponse c = r as OpenChestResponse;
            if (c != null) { c.validChestIds = new List<ulong>(); c.inventoryTemplateIDs = new List<ResourceId>(); c.cardTemplateIDs = new List<ResourceId>(); }
            return r;
        }

        /// <summary>Opens n packs of that item (-1: all): their cards, and a chest each.</summary>
        private static OpenCardPackResponse OpenPacks(ResourceId item, int amount)
        {
            OpenCardPackResponse r = Empty<OpenCardPackResponse>();
            InventoryCardPack pack = Singleton<TemplateManager>.Instance.GetInventoryItem(item) as InventoryCardPack;
            CardSetTemplate set;
            if (pack == null || !Singleton<TemplateManager>.Instance.CardSets.TryGetValue(pack.m_SetId, out set)) { r.Error = EOpenCardPackError.InvalidItemType; return r; }
            int owned = Inventory.Count(item);
            int n = amount < 0 ? owned : Math.Min(amount, owned);
            if (n <= 0) { r.Error = EOpenCardPackError.NotEnoughInventory; return r; }
            Load();
            bool primal = pack.m_CardPackType == ECardPackType.PrimalPack;
            int gifts = 0;
            for (int i = 0; i < n; i++)
            {
                List<CardTemplate> cards = primal ? Primal(set) : Progression.OpenPack(set);
                foreach (CardTemplate t in cards) r.NewCardInstances.AddRange(Collection.GrantSilently(t.m_Id, 1));
                // The pack's one chest ("Each Booster Pack contains: 12 Commons, 4 Uncommons, 1 Rare or Legendary,
                // 1 Treasure Chest", Src.Game: BoosterPack_Content_Combined; a primal pack's is legendary, Src.HexServer).
                // Sometimes a holiday's gift box in its place (see GiftBoxFor), never both (user 2026-11-03).
                InventoryItemData box = primal ? null : GiftBoxFor(DateTime.Now);
                if (box != null) { Chest g = NewGiftBox(box); r.NewChestInstances.Add(Bits(g)); s_NewGiftBoxes.Add(g); gifts++; }
                else r.NewChestInstances.Add(Bits(NewChest(primal ? ETreasureChestType.Legendary : RollRarity(), set.m_Id)));
                // "Obtained by opening [set] Booster Packs" (Src.HexCodex: Doombringer's): sometimes one of them
                // (PLACEHOLDER chance), given when the opening is over.
                if (!primal && UnityEngine.Random.value < BoosterSleeveChance)
                {
                    InventoryDeckSleeve sl = Sleeves.OfSet("booster", set.m_Name);
                    if (sl != null) s_AfterOpening.Add(sl);
                }
            }
            Inventory.Remove(item, n);
            Save();
            // The client takes the cards and chests from the answer (PlayerProfile.HandleOpenCardPack); the packs are
            // ours to take, once the (delayed) answer is delivered: earlier, the screen's pack list is rebuilt before
            // the opening animation (issue #25).
            s_ToRemove.Add(new KeyValuePair<ResourceId, int>(item, n));
            Debug.Log("[HexRevival] [Packs] opened " + n + " x " + pack.m_Name + ": " + r.NewCardInstances.Count + " card(s), " + n + " chest(s)" + (gifts > 0 ? ", " + gifts + " gift box(es)" : ""));
            return r;
        }

        private static readonly List<KeyValuePair<ResourceId, int>> s_ToRemove = new List<KeyValuePair<ResourceId, int>>();

        /// <summary>Gift boxes of the packs being opened, made promotional chests on the client once the answer was delivered.</summary>
        private static readonly List<Chest> s_NewGiftBoxes = new List<Chest>();

        /// <summary>Sleeves found in the packs being opened, given once the opening's answer was delivered.</summary>
        private static readonly List<InventoryDeckSleeve> s_AfterOpening = new List<InventoryDeckSleeve>();

        /// <summary>After an OpenCardPack answer was delivered (LocalServer.Pump): the opened packs leave the client's inventory.</summary>
        public static void OnPackAnswerDelivered()
        {
            foreach (InventoryDeckSleeve sl in s_AfterOpening) Sleeves.Grant(sl);
            s_AfterOpening.Clear();
            // One at a time: RemoveInventoryItem(template, n) lowers the quantity of the first matching item only, and the
            // packs are items of 1 each (bought or given one by one): opening 10 at once took 1 off the list.
            foreach (KeyValuePair<ResourceId, int> kv in s_ToRemove)
                for (int i = 0; i < kv.Value; i++)
                    try { GameClient.Instance.PlayerProfile.RemoveInventoryItem(kv.Key, 1); }
                    catch (Exception e) { Debug.LogWarning("[HexRevival] [Packs] " + e.Message); }
            s_ToRemove.Clear();
            foreach (Chest g in s_NewGiftBoxes) AsPromoChest(GameClient.Instance.PlayerProfile, g);
            s_NewGiftBoxes.Clear();
        }

        /// <summary>
        /// A gift box or a campaign pack on the client: the chest the game makes of such an item (PlayerProfile.
        /// ProcessNonStandardChests, CacheRewards: ChestUtils.CreateChest from the item, with its promotional id and set).
        /// The one made from our chest_bits has neither, so the Pack Opening screen's Open Multiple found no chest like the
        /// one chosen and opened nothing (UIPackListViewModel.OnOpenMultiplePromoChests, InventoryTreasureChest.
        /// IsSameTemplate; Zymmer 2026-11-02 for the gift boxes, user 2026-11-03 for the Howling Plains packs).
        /// The spin status stays ours (none): IsSameTemplate also compares it with the chest the screen lists, made from
        /// our chest_bits, and CreateChest takes the item's, a paid spin for some packs (the Kraken's Cove Pack): Open
        /// Multiple then found none of them and the rewards window came up empty (Zymmer 2026-11-19).
        /// </summary>
        private static void AsPromoChest(PlayerProfile profile, Chest c)
        {
            try
            {
                InventoryTreasureChest box = Singleton<TemplateManager>.Instance.GetInventoryItem(c.Template) as InventoryTreasureChest;
                if (box == null || profile == null) return;
                InventoryTreasureChest made = Game.Shared.Chests.ChestUtils.CreateChest(box, new inventory_bits { Id = c.Id, TemplateID = c.Template });
                made.TreasureSpinType = c.Spin;
                profile.InventoryChests[c.Id] = made;
            }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [Packs] gift box " + c.Id + ": " + e.Message); }
        }

        /// <summary>A primal pack: 2 legendaries and 13 rares of the set (Src.Forum2017).</summary>
        public static List<CardTemplate> Primal(CardSetTemplate set)
        {
            List<CardTemplate> res = new List<CardTemplate>();
            for (int k = 0; k < 2; k++) res.Add(Progression.RandomCard(set, ERarity.Legendary, null));
            for (int k = 0; k < 13; k++) res.Add(Progression.RandomCard(set, ERarity.Rare, null));
            res.RemoveAll(c => c == null);
            return res;
        }

        /// <summary>
        /// A booster's chest: of a random rarity, mostly common. Src.Wiki ("Treasure Chest", 2014): "one Treasure Chest
        /// of a random rarity (common, uncommon, rare or legendary)", without odds. Players' pack openings on video
        /// (Stigro 2026-11-08): 100 packs, one of them primal, gave 5 legendary, 10 rare, 28 uncommon and 61 common
        /// chests (youtu.be/opra-_rYYMQ), and 50 beta packs 2 legendary (youtu.be/OtEsywfZokk): about 4% legendary,
        /// 10% rare, 27% uncommon. Src.Survey2015's 93 booster chests were all common, but its sheet seems to have
        /// recorded only common chests; the videos are what was actually opened. A primal pack's chest is legendary.
        /// PLACEHOLDER: uncommon 27%, rare 10%, legendary 4% (small samples; no source gives the odds).
        /// </summary>
        private static ETreasureChestType RollRarity()
        {
            int v = s_Rng.Next(1000);
            if (v < 40) return ETreasureChestType.Legendary;
            if (v < 140) return ETreasureChestType.Rare;
            if (v < 410) return ETreasureChestType.Uncommon;
            return ETreasureChestType.Common;
        }

        // ------------------------------------------------------------------
        // Holiday gift boxes
        // ------------------------------------------------------------------

        /// <summary>A chest's LootPack when it is a holiday gift box (SpecialPacks.OpenGiftBox).</summary>
        private const string GiftBoxLoot = "@giftbox";

        /// <summary>
        /// The holiday gift boxes (Harvest of Souls, Night of Bells, Feast of Abundance) came with the booster packs opened
        /// during their holiday, not from the store (user 2026-11-02; Src.Game: promo treasure chests without a spin,
        /// base price 1, the holiday sleeves "Awarded during the [year] [holiday] Holiday"). A booster holds one treasure
        /// chest (Src.Game), so a gift box takes its place (user 2026-11-03: chest kinds were mutually exclusive). How often:
        /// no source found (PLACEHOLDER): 1 booster in 10 during the holiday (Sleeves.HolidaysNow, PLACEHOLDER dates), and
        /// outside the holidays 1 in 50 brings a random one, so they can be had all year offline.
        /// </summary>
        internal const float HolidayGiftBoxChance = 0.1f;
        internal const float OffSeasonGiftBoxChance = 0.02f;

        /// <summary>The gift box a booster opened now comes with (null: none).</summary>
        private static InventoryItemData GiftBoxFor(DateTime now)
        {
            List<InventoryItemData> boxes = SpecialPacks.GiftBoxes();
            if (boxes.Count == 0) return null;
            List<string> holidays = Sleeves.HolidaysNow(now);
            InventoryItemData box = null;
            foreach (InventoryItemData b in boxes) if (holidays.Contains(SpecialPacks.GiftBoxHoliday(b))) { box = b; break; }
            if (box != null && UnityEngine.Random.value >= HolidayGiftBoxChance) return null;
            if (box == null && UnityEngine.Random.value < OffSeasonGiftBoxChance) box = boxes[s_Rng.Next(boxes.Count)];
            return box != null && GiftBoxesWanted(box) ? box : null;
        }

        /// <summary>
        /// Whether one more gift box of that holiday holds something (Zymmer 2026-11-02: hundreds of boxes, from every
        /// booster of the holiday, gave only gold): fewer boxes waiting than the pieces still to give, each box giving one
        /// sleeve and one equipment piece (SpecialPacks.OpenGiftBox).
        /// </summary>
        private static bool GiftBoxesWanted(InventoryItemData box)
        {
            string holiday = SpecialPacks.GiftBoxHoliday(box);
            int sleeves = SpecialPacks.HolidaySleeves(holiday).FindAll(x => !Sleeves.Owned(x.m_Id)).Count;
            int equipment = Sleeves.HolidayEquipmentPool(holiday).FindAll(x => Inventory.Count(x.m_Id) == 0).Count;
            int waiting = 0;
            foreach (Chest c in s_Chests.Values) if (c.LootPack == GiftBoxLoot && c.Template == box.m_Id) waiting++;
            return waiting < Math.Max(sleeves, equipment);
        }

        private static Chest NewGiftBox(InventoryItemData box)
        {
            Chest c = new Chest { Id = s_NextChest++, Rarity = ETreasureChestType.Promo, Spin = EChestSpinStatus.NoSpin, Set = ResourceId.Invalid, Template = box.m_Id, LootPack = GiftBoxLoot };
            s_Chests[c.Id] = c;
            return c;
        }

        /// <summary>PLACEHOLDER: the gold in a gift box when its holiday has nothing left the player does not own (a chest's fallback).</summary>
        internal const int EmptyGiftBoxGold = 500;

        // ------------------------------------------------------------------
        // The Wheel of Fate
        // ------------------------------------------------------------------

        private enum Outcome { Mercenary, Equipment, Sleeves, PveCard, AltArt, PvpRare, Upgrade, DoubleUpgrade, FreeSpin, PaidSpin, Failed }

        /// <summary>
        /// Src.Survey2014: the players' Wheels of Fate survey (2,167 spins, Google sheet 1CAfwv-xqUZN-pJXx4r7Kpbz0PCtcmOFuzh0eSFAQ6Gw):
        /// how many spins of each chest rarity gave each outcome, in Outcome's order. Legendary chests (4 spins in the
        /// survey) use the rare chests' counts.
        /// </summary>
        private static readonly int[][] Survey =
        {
            new[] { 53, 69, 50, 62, 67, 81, 213, 64, 109, 241, 798 },   // common chest (1,807 spins)
            new[] { 12, 9, 12, 10, 9, 15, 35, 8, 17, 28, 132 },          // uncommon (287)
            new[] { 1, 0, 1, 6, 5, 6, 8, 3, 3, 10, 26 },                 // rare (69)
        };

        private static Outcome Draw(ETreasureChestType rarity)
        {
            int[] w = Survey[Math.Min(2, Math.Max(0, (int)rarity))];
            int total = 0;
            foreach (int x in w) total += x;
            int v = s_Rng.Next(total);
            for (int i = 0; i < w.Length; i++) { if (v < w[i]) return (Outcome)i; v -= w[i]; }
            return Outcome.Failed;
        }

        /// <summary>Three reel symbols showing the outcome (the client's payout table).</summary>
        private static void ShowReels(Outcome o, List<int> reels)
        {
            int triple = -1;
            switch (o)
            {
                case Outcome.Mercenary: triple = 0; break;
                case Outcome.Equipment: triple = 1; break;
                case Outcome.PveCard: triple = 3; break;
                case Outcome.Sleeves: triple = 5; break;
                case Outcome.AltArt: triple = 6; break;
                case Outcome.DoubleUpgrade: triple = 7; break;
                case Outcome.PvpRare: triple = 9; break;
                case Outcome.Upgrade: triple = s_Rng.Next(2) == 0 ? Eye : 2; break;   // three eyes or three hands
            }
            if (triple >= 0) { reels.Add(triple); reels.Add(triple); reels.Add(triple); return; }
            int eyes = o == Outcome.PaidSpin ? 1 : o == Outcome.FreeSpin ? 2 : 0;
            List<int> others = new List<int>(Symbols);
            others.Remove(Eye);
            for (int i = 0; i < 3 - eyes; i++) reels.Add(others[s_Rng.Next(others.Count)]);
            // A failed spin is not a triple.
            if (eyes == 0 && reels[0] == reels[1] && reels[1] == reels[2]) reels[2] = others[(others.IndexOf(reels[2]) + 1) % others.Count];
            for (int i = 0; i < eyes; i++) reels.Insert(s_Rng.Next(reels.Count + 1), Eye);
        }

        // Reel symbols of the client (UIPackListViewModel.SetPayoutHighlights): 0 star, 1 crown, 2 hand, 3 moon, 4 eye,
        // 5 mushroom, 6 skull, 7 heart, 9 spider; colors: 0 plain, 1 red, 2 gold.
        private static readonly int[] Symbols = { 0, 1, 2, 3, 4, 5, 6, 7, 9 };
        private const int Eye = 4;

        private static SpinWheelOfFateResponse Spin(ulong chestId)
        {
            SpinWheelOfFateResponse r = Empty<SpinWheelOfFateResponse>();
            Load();
            Chest c;
            if (!s_Chests.TryGetValue(chestId, out c)) { r.Error = ESpinWheelOfFateError.ChestDoesNotBelongToPlayer; return r; }
            if (c.Spin == EChestSpinStatus.NoSpin) { r.Error = ESpinWheelOfFateError.NoSpinLeftOnChest; return r; }
            int cost = SpinCost(c);
            if (Saves.Current.Gold < cost) { r.Error = ESpinWheelOfFateError.NotEnoughGoldForSpin; r.Chest = Bits(c); return r; }
            Saves.Current.Gold -= cost;

            // The outcome, with the community survey's frequencies for the chest's rarity (Src.Survey2014), then reels
            // that show it. The reel colors are independent: PLACEHOLDER red 20%, gold 5%.
            Outcome o = Draw(c.Rarity);
            ShowReels(o, r.SpinEntrySymbols);
            for (int i = 0; i < 3; i++)
            {
                double v = s_Rng.NextDouble();
                r.SpinEntryColors.Add(v < 0.05 ? 2 : v < 0.25 ? 1 : 0);
            }
            List<int> sym = r.SpinEntrySymbols, col = r.SpinEntryColors;
            int golds = col.FindAll(x => x == 2).Count, reds = col.FindAll(x => x == 1).Count;
            CardSetTemplate set;
            Singleton<TemplateManager>.Instance.CardSets.TryGetValue(c.Set, out set);
            string wheel = "Set " + Zymmer.SetNumber(set) + " Wheels of Fate";
            List<string> won = new List<string>();

            // Every triple also gives a paid spin (the client's payout table).
            c.Spin = o == Outcome.Failed ? EChestSpinStatus.NoSpin : o == Outcome.FreeSpin ? EChestSpinStatus.FreeSpin : EChestSpinStatus.PaidSpin;
            switch (o)
            {
                case Outcome.PaidSpin: won.Add("paid re-spin"); break;
                case Outcome.FreeSpin: won.Add("free re-spin"); break;
                case Outcome.Upgrade: PrimalBonus(Upgrade(c, 1), set, wheel, r, won); won.Add("upgrade"); if (sym[0] == Eye) c.Spin = EChestSpinStatus.NoSpin; break;   // 3 eyes: the upgrade only
                case Outcome.DoubleUpgrade: PrimalBonus(Upgrade(c, 2), set, wheel, r, won); won.Add("double upgrade"); break;
                // Which version of a prize (common, uncommon, rare): Src.Survey2014's counts (Zymmer.Wheel*).
                case Outcome.Mercenary: Prize(Zymmer.WheelMercenary(wheel) ?? Zymmer.WheelEquipment(wheel), r, won); break;
                case Outcome.Equipment: Prize(Zymmer.WheelEquipment(wheel), r, won); break;
                case Outcome.PveCard: Prize(Zymmer.WheelPveCard(wheel), r, won); break;
                case Outcome.Sleeves:
                {
                    // One of the set's Wheel of Fate sleeves not owned yet (Src.HexCodex, see Sleeves); none left: a rare.
                    InventoryDeckSleeve sl = Sleeves.OfSet("wheel", set != null ? set.m_Name : null);
                    Prize(sl != null ? new Loot.Drop { Item = sl.m_Id } : RareOf(set), r, won);
                    break;
                }
                case Outcome.AltArt: Prize(Zymmer.WheelAltArt(set) ?? RareOf(set), r, won); break;   // an alternate art of the set (which one: PLACEHOLDER)
                case Outcome.PvpRare: Prize(RareOf(set), r, won); break;
            }
            if (golds == 1) r.GoldAward += 500;
            else if (golds == 2) r.GoldAward += 2500;
            if (golds == 3 || reds == 3)
            {
                // "Exclusive rewards": one of the set's wheel items (PLACEHOLDER, see the class).
                Loot.Drop ex = s_Rng.Next(2) == 0 ? Zymmer.RandomCard(wheel) : Zymmer.WheelEquipment(wheel);
                Prize(ex ?? RareOf(set), r, won);
            }
            if (r.GoldAward > 0) { Saves.Current.Gold += r.GoldAward; won.Add(r.GoldAward + " gold"); }
            Saves.SaveCurrent();
            Save();
            r.Chest = Bits(c);
            LocalServer.Later(() => { try { GameClient.Instance.PlayerProfile.UpdateBalance((int)Saves.Current.Gold, (int)Saves.Current.Platinum); } catch { } });
            Debug.Log("[HexRevival] [Packs] wheel " + string.Join(",", sym.ConvertAll(x => x.ToString()).ToArray()) + " / " + string.Join(",", col.ConvertAll(x => x.ToString()).ToArray())
                + " for " + cost + " gold: " + (won.Count > 0 ? string.Join(", ", won.ToArray()) : "nothing") + "; chest " + c.Rarity + " " + c.Spin);
            return r;
        }

        /// <summary>Gold per spin of a Common chest (ChestUtils.GetChestSpinCost), before the account's divisor.</summary>
        internal const int CommonSpinCost = 1200;

        private static int SpinCost(Chest c)
        {
            if (c.Rarity == ETreasureChestType.Primal || c.Spin == EChestSpinStatus.FreeSpin) return 0;
            switch (c.Rarity)   // after the account's gold divisor (Store.Gold)
            {
                case ETreasureChestType.Common: return Store.Gold(CommonSpinCost);
                case ETreasureChestType.Uncommon: return Store.Gold(3100);
                case ETreasureChestType.Rare: return Store.Gold(8500);
                default: return Store.Gold(30000);
            }
        }

        /// <summary>
        /// A chest's rarity goes up; an upgraded legendary chest "becomes a primal chest", the only way to get one
        /// (Src.Wiki: hextcg.fandom.com "Treasure Chest"; the client knows primal chests and opens them).
        /// </summary>
        private static int Upgrade(Chest c, int steps)
        {
            int target = (int)c.Rarity + steps, v = Math.Min((int)ETreasureChestType.Primal, target);
            if (c.Rarity < ETreasureChestType.Primal) c.Rarity = (ETreasureChestType)v;
            return Math.Max(0, target - (int)ETreasureChestType.Primal);   // the steps beyond primal
        }

        /// <summary>
        /// Upgrades beyond primal (Zymmer's proposal, user 2026-11-03; the account's "primal chest upgrades" option): each
        /// gives a random PvP card of the chest's set (any rarity, every card alike: PLACEHOLDER) and a random PvE card of
        /// its Wheel of Fate (as the wheel's PvE card prize). The chest's own contents do not change.
        /// </summary>
        private static void PrimalBonus(int steps, CardSetTemplate set, string wheel, SpinWheelOfFateResponse r, List<string> won)
        {
            if (steps <= 0 || Saves.Current == null || !Saves.Current.PrimalBonus) return;
            for (int k = 0; k < steps; k++)
            {
                Prize(AnyCardOf(set) ?? RareOf(set), r, won);
                Prize(Zymmer.WheelPveCard(wheel), r, won);
            }
        }

        /// <summary>A random ownable card of a set, any rarity (null: none).</summary>
        private static Loot.Drop AnyCardOf(CardSetTemplate set)
        {
            List<CardTemplate> pool = new List<CardTemplate>();
            foreach (ERarity rarity in new[] { ERarity.Common, ERarity.Uncommon, ERarity.Rare, ERarity.Legendary }) pool.AddRange(Progression.Pool(set, rarity));
            return pool.Count > 0 ? new Loot.Drop { Card = pool[s_Rng.Next(pool.Count)] } : null;
        }

        /// <summary>A prize of the wheel: silently granted, the answer gives it to the client (PlayerProfile.HandleChestUpdate).</summary>
        private static void Prize(Loot.Drop d, SpinWheelOfFateResponse r, List<string> won)
        {
            if (d == null) return;
            if (d.Card != null) { r.RewardCards.AddRange(Collection.GrantSilently(d.Card.m_Id, 1)); won.Add(d.Card.m_Name); return; }
            InventoryItemData data = Singleton<TemplateManager>.Instance.GetInventoryItem(d.Item);
            InventoryMercenaryData merc = data as InventoryMercenaryData;
            if (merc != null && Inventory.Count(merc.m_Id) > 0) return;
            inventory_bits it = Inventory.GrantSilently(d.Item);
            if (it == null) return;
            r.RewardedItems.Add(it);
            if (merc != null) { if (merc.DeckTemplate != null) Collection.GrantDeck(merc.DeckTemplate); Mercenaries.OnEarned(merc.m_Id); }
            if (data != null) won.Add(data.m_Name.Trim());
        }

        private static Loot.Drop RareOf(CardSetTemplate set)
        {
            CardTemplate t = Progression.RandomCard(set, ERarity.Rare, null);
            return t != null ? new Loot.Drop { Card = t } : null;
        }

        // ------------------------------------------------------------------
        // Opening a chest
        // ------------------------------------------------------------------

        /// <summary>PLACEHOLDER: how often a booster also holds one of its set's booster sleeves.</summary>
        internal const float BoosterSleeveChance = 0.02f;

        /// <summary>The line of Zymmer.ChestTable for a chest rarity (0 common .. 4 primal).</summary>
        internal static int ChestTier(ETreasureChestType t)
        {
            switch (t)
            {
                case ETreasureChestType.Common: return 0;
                case ETreasureChestType.Uncommon: return 1;
                case ETreasureChestType.Rare: return 2;
                case ETreasureChestType.Legendary: return 3;
                default: return 4;
            }
        }

        private static OpenChestResponse OpenChests(List<ulong> ids)
        {
            OpenChestResponse r = Empty<OpenChestResponse>();
            Load();
            int emptyBoxes = 0;
            foreach (ulong id in ids ?? new List<ulong>())
            {
                Chest c;
                if (!s_Chests.TryGetValue(id, out c)) { Debug.Log("[HexRevival] [Packs] open: no chest " + id); r.Error = EOpenChestError.InvalidChestID; continue; }
                if (c.LootPack == GiftBoxLoot)
                {
                    // A holiday gift box: one of its sleeves and equipment pieces not owned yet, else gold.
                    InventoryItemData box = Singleton<TemplateManager>.Instance.GetInventoryItem(c.Template);
                    List<Loot.Drop> gift = SpecialPacks.OpenGiftBox(box);
                    foreach (Loot.Drop d in gift)
                    {
                        Progression.GiveDrop(d);
                        r.inventoryTemplateIDs.Add(d.Item);
                    }
                    if (gift.Count == 0)
                    {
                        r.goldAcquired += EmptyGiftBoxGold;
                        Saves.Current.Gold += EmptyGiftBoxGold;
                        emptyBoxes++;
                    }
                    s_Chests.Remove(id);
                    r.validChestIds.Add(id);
                    ulong opened = id;
                    LocalServer.Later(() => { try { GameClient.Instance.PlayerProfile.RemoveInventoryItem(new UID(UID.Type.InventoryItem, opened)); } catch { } });
                    Debug.Log("[HexRevival] [Packs] gift box " + (box != null ? box.m_Name.Trim() : c.Template.ToString()) + " opened: " + gift.Count + " item(s)");
                    continue;
                }
                if (c.LootPack != null)
                {
                    // A campaign pack (Howling Plains Pack, Tranquil Dream Pack...): its table's cards and equipment.
                    List<Loot.Drop> loot = Loot.Open(c.LootPack);
                    foreach (Loot.Drop d in loot)
                    {
                        Progression.GiveDrop(d);
                        if (d.Card != null) r.cardTemplateIDs.Add(d.Card.m_Id); else r.inventoryTemplateIDs.Add(d.Item);
                    }
                    s_Chests.Remove(id);
                    r.validChestIds.Add(id);
                    ulong taken = id;
                    LocalServer.Later(() => { try { GameClient.Instance.PlayerProfile.RemoveInventoryItem(new UID(UID.Type.InventoryItem, taken)); } catch { } });
                    Debug.Log("[HexRevival] [Packs] campaign pack " + c.LootPack + " opened: " + loot.Count + " item(s)");
                    continue;
                }
                CardSetTemplate set;
                Singleton<TemplateManager>.Instance.CardSets.TryGetValue(c.Set, out set);
                // The set's chest loot: kinds by chest rarity from the players' 2015 survey, items from the set's lists
                // (Zymmer.OpenChest); the chest sleeves ("Found in Chests for [set]", Src.HexCodex) come from primal chests.
                ERarity rarity = c.Rarity == ETreasureChestType.Common ? ERarity.Common : c.Rarity == ETreasureChestType.Uncommon ? ERarity.Uncommon
                    : c.Rarity == ETreasureChestType.Rare ? ERarity.Rare : ERarity.Legendary;
                int setNumber = Zymmer.SetNumber(set);
                List<Loot.Drop> drops = Zymmer.OpenChest(set, ChestTier(c.Rarity));
                if (drops.Count == 0)
                {
                    // A set without a chest list: gold (the account chests' old PLACEHOLDER).
                    r.goldAcquired += rarity >= ERarity.Rare ? 1000 : 500;
                    Saves.Current.Gold += rarity >= ERarity.Rare ? 1000 : 500;
                }
                foreach (Loot.Drop d in drops)
                {
                    Progression.GiveDrop(d);
                    if (d.Card != null) r.cardTemplateIDs.Add(d.Card.m_Id); else r.inventoryTemplateIDs.Add(d.Item);
                }
                s_Chests.Remove(id);
                r.validChestIds.Add(id);
                ulong gone = id;
                LocalServer.Later(() => { try { GameClient.Instance.PlayerProfile.RemoveInventoryItem(new UID(UID.Type.InventoryItem, gone)); } catch { } });
                Debug.Log("[HexRevival] [Packs] chest " + c.Rarity + " (set " + setNumber + ") opened: " + drops.Count + " item(s)");
            }
            // One notice for the empty gift boxes of the request (Open Multiple opens up to 10).
            if (emptyBoxes == 1) Notices.Show(Loc.Get("giftbox_empty", EmptyGiftBoxGold.ToString("N0")));
            else if (emptyBoxes > 1) Notices.Show(Loc.Get("giftbox_empty_n", emptyBoxes, (emptyBoxes * EmptyGiftBoxGold).ToString("N0")));
            Saves.SaveCurrent();
            Save();
            LocalServer.Later(() => { try { GameClient.Instance.PlayerProfile.UpdateBalance((int)Saves.Current.Gold, (int)Saves.Current.Platinum); } catch { } });
            return r;
        }

        // ------------------------------------------------------------------
        // Storage
        // ------------------------------------------------------------------

        private static chest_bits Bits(Chest c)
        {
            return new chest_bits { InventoryId = c.Id, ChestRarity = (int)c.Rarity, WOFSpinStatus = (int)c.Spin, BoosterPackType = c.Set, TempateID = c.Template.IsValid ? c.Template : BuiltInResources.CommonTreasureChest };
        }

        private static Chest NewChest(ETreasureChestType rarity, ResourceId set)
        {
            Chest c = new Chest { Id = s_NextChest++, Rarity = rarity, Spin = EChestSpinStatus.PaidSpin, Set = set };
            s_Chests[c.Id] = c;
            return c;
        }

        /// <summary>
        /// A campaign pack won (Src.Video: the reward window read "You received 1 Howling Plains Pack(s)" with an Open
        /// button, MHS Ardent 2017-01-15 [D1m-I19keFw] 2:14; Zymmer 2026-10-31: packs were opened automatically): a chest of
        /// the pack's item, given to the client now, opened later (the window's Open button, or the Pack Opening screen)
        /// for the loot table's cards. Returns the inventory line for the reward window, null if the game has no such item.
        /// </summary>
        public static inventory_bits GiveCampaignPack(string lootPack)
        {
            InventoryItemData item = null;
            string name = Loot.PackItemName(lootPack);
            foreach (InventoryItemData i in Singleton<TemplateManager>.Instance.InventoryItems.Values)
                if (i is InventoryTreasureChest && i.m_Name != null && i.m_Name.Trim() == name) { item = i; break; }
            if (item == null) return null;
            Load();
            Chest c = new Chest { Id = s_NextChest++, Rarity = ETreasureChestType.Common, Spin = EChestSpinStatus.NoSpin, Set = ResourceId.Invalid, Template = item.m_Id, LootPack = lootPack };
            s_Chests[c.Id] = c;
            Save();
            // The client registers the chest itself from the reward's inventory line (CacheRewards: adding it here too
            // threw "same key").
            inventory_bits inv = new inventory_bits();
            inv.Id = c.Id;
            inv.TemplateID = item.m_Id;
            inv.ItemQuantity = 1;
            inv.ClaimDate = DateTime.MinValue;
            inv.EscrowStatus = "";
            inv.OwnerReckId = GameClient.Instance.PlayerProfile.ReckoningID.GetInstanceId();
            return inv;
        }

        /// <summary>
        /// A campaign pack bought in the store, given to the client as at login (LoadClient): its chest and its inventory
        /// line. Sent in the purchase's inventory instead, it did not show on the Pack Opening screen until the next login.
        /// </summary>
        public static void ShowChest(ulong id)
        {
            Chest c;
            if (!s_Chests.TryGetValue(id, out c)) return;
            LocalServer.Later(() =>
            {
                try
                {
                    PlayerProfile profile = GameClient.Instance.PlayerProfile;
                    profile.AddChestItem(c.Id, Bits(c));
                    profile.AddInventoryItem(new UID(UID.Type.InventoryItem, c.Id), c.Template, 1);
                    AsPromoChest(profile, c);
                }
                catch (Exception e) { Debug.LogWarning("[HexRevival] [Packs] chest " + id + " to the client: " + e.Message); }
            });
        }

        /// <summary>How chests.txt is read (Saves.SpecsOf, before the login).</summary>
        internal static HexRevival.SaveFile.Spec FileSpec(string path) { return new HexRevival.SaveFile.Spec { Path = path, Valid = line => { ulong id; int n; string[] p = line.Split(' '); return p.Length >= 4 && ulong.TryParse(p[0], out id) && int.TryParse(p[1], out n) && int.TryParse(p[2], out n); }, MayBeEmpty = true }; }

        private static string s_Loaded;

        private static void Load()
        {
            if (s_Loaded == FilePath) return;
            s_Loaded = FilePath;
            s_Chests.Clear();
            s_NextChest = ChestBase + 1;
            try
            {
                foreach (string line in SaveFile.Lines(FileSpec(FilePath)))
                {
                    string[] p = line.Split(' ');
                    if (p.Length < 4) continue;
                    Chest c = new Chest { Id = ulong.Parse(p[0]), Rarity = (ETreasureChestType)int.Parse(p[1]), Spin = (EChestSpinStatus)int.Parse(p[2]), Set = new ResourceId(p[3]) };
                    // A campaign pack: its item, then its loot table (the rest of the line, it may hold spaces).
                    if (p.Length >= 6) { c.Template = new ResourceId(p[4]); c.LootPack = string.Join(" ", p, 5, p.Length - 5); }
                    // A gift box: a promotional chest, as the game's own (1.2.14 and 1.2.15 made them common chests,
                    // listed as "Common Chest" and not opened by Open Multiple: Zymmer 2026-11-02).
                    if (c.LootPack == GiftBoxLoot) c.Rarity = ETreasureChestType.Promo;
                    s_Chests[c.Id] = c;
                    if (c.Id >= s_NextChest) s_NextChest = c.Id + 1;
                }
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Packs] read: " + e); }
        }

        private static void Save()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (Chest c in s_Chests.Values)
                    lines.Add(c.Id + " " + (int)c.Rarity + " " + (int)c.Spin + " " + c.Set + (c.LootPack != null ? " " + c.Template + " " + c.LootPack : ""));
                SaveFile.WriteLines(FilePath, lines);
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Packs] save: " + e); }
        }

        /// <summary>At login: the save's unopened chests to the client's profile (its chest list and inventory).</summary>
        public static void LoadClient(PlayerProfile profile)
        {
            s_Loaded = null;
            Load();
            foreach (Chest c in s_Chests.Values)
            {
                profile.AddChestItem(c.Id, Bits(c));
                profile.AddInventoryItem(new UID(UID.Type.InventoryItem, c.Id), c.Template.IsValid ? c.Template : BuiltInResources.CommonTreasureChest, 1);
                if (c.LootPack != null) AsPromoChest(profile, c);   // gift boxes and campaign packs: chests of their item
            }
            if (s_Chests.Count > 0) Debug.Log("[HexRevival] [Packs] " + s_Chests.Count + " chest(s) waiting");
        }

        /// <summary>Dev: "packs [state] | give &lt;pack_name&gt; [n] | camp &lt;loot_pack&gt; [n] | open | flip | gather | spin | sim".</summary>
        public static string Command(string[] parts)
        {
            Load();
            string sub = parts.Length > 1 ? parts[1] : "state";
            if (sub == "open")
            {
                // dev: "packs open" = drops the first pack of the Pack Opening screen into the well (as the drag does)
                UIPackListViewModel vm = UnityEngine.Object.FindObjectOfType<UIPackListViewModel>();
                if (vm == null) return "not on the Pack Opening screen";
                foreach (PlayerInventoryItem i in GameClient.Instance.PlayerProfile.InventoryItems)
                    if (i.Template is InventoryCardPack)
                    {
                        typeof(UIPackListViewModel).GetField("m_CurrentlySelectedPack", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(vm, i);
                        vm.OnOpenPackClicked(i);
                        return "opening " + i.Template.m_Name;
                    }
                return "no pack";
            }
            if (sub == "flip" || sub == "gather")
            {
                // dev: "packs flip" = turns the pack's rare over (a click on it), "packs gather" = closes the cards (Continue)
                int k = 0;
                foreach (UIPackContentViewModel vm in UnityEngine.Object.FindObjectsOfType<UIPackContentViewModel>())
                    if (vm.IsVisible()) { if (sub == "flip") vm.FlipRare(); else vm.OnClose(); k++; }
                return sub + " on " + k + " view(s)";
            }
            if (sub == "spin" && parts.Length > 2)
            {
                // dev: "packs spin <chest id> [n]" = up to n wheel spins of that chest (server side only, as the well's spin; a failed spin does not stop it), until an upgrade
                ulong id = ulong.Parse(parts[2]);
                int n = parts.Length > 3 ? int.Parse(parts[3]) : 1;
                List<string> outl = new List<string>();
                for (int k = 0; k < n; k++)
                {
                    Chest dc;
                    if (s_Chests.TryGetValue(id, out dc) && dc.Spin == EChestSpinStatus.NoSpin) dc.Spin = EChestSpinStatus.PaidSpin;   // dev: spun again after a failed spin
                    SpinWheelOfFateResponse sr = Spin(id);
                    outl.Add(sr.Error + " " + string.Join("", sr.SpinEntrySymbols.ConvertAll(x => x.ToString()).ToArray()) + " cards " + sr.RewardCards.Count + " items " + sr.RewardedItems.Count);
                    if (sr.Error != ESpinWheelOfFateError.Ok || sr.SpinEntrySymbols.FindAll(x => x == 7).Count == 3 || sr.SpinEntrySymbols.FindAll(x => x == 4).Count == 3 || sr.SpinEntrySymbols.FindAll(x => x == 2).Count == 3) break;
                }
                return string.Join("\n", outl.ToArray());
            }
            if (sub == "sim" && parts.Length > 2)
            {
                // dev: "packs sim <set_name> [n]" = n boosters of that set drawn (nothing given): cards per rarity, packs without a rare
                // (as the game shows them: an epic has its base card's rarity), fused cards, alternate arts, chest rarities
                CardSetTemplate set = Progression.FindSet(parts[2].Replace('_', ' '));
                if (set == null) return "no set " + parts[2];
                int n = parts.Length > 3 ? int.Parse(parts[3]) : 100, noRare = 0, total = 0, fused = 0, badMix = 0;
                Dictionary<string, int> alts = new Dictionary<string, int>();
                Dictionary<ERarity, int> count = new Dictionary<ERarity, int>();
                for (int k = 0; k < n; k++)
                {
                    List<CardTemplate> cards = Progression.OpenPack(set);
                    total += cards.Count;
                    if (!cards.Exists(t => t.CardRarity >= ERarity.Rare)) noRare++;
                    fused += cards.FindAll(Progression.IsFused).Count;
                    // a pack's cards as the game shows them: 12 commons, 4 uncommons, 1 rare or legendary (campaign sets aside)
                    if (cards.FindAll(t => t.CardRarity == ERarity.Common).Count != 12 || cards.FindAll(t => t.CardRarity == ERarity.Uncommon).Count != 4) badMix++;
                    foreach (CardTemplate t in cards) if (t.m_CardRarity == ERarity.Epic) { string rk = t.CardRarity.ToString(); int v; alts.TryGetValue(rk, out v); alts[rk] = v + 1; }
                    foreach (CardTemplate t in cards) { int v; count.TryGetValue(t.m_CardRarity, out v); count[t.m_CardRarity] = v + 1; }
                }
                List<string> outl = new List<string>();
                foreach (KeyValuePair<ERarity, int> kv in count) outl.Add(kv.Key + "=" + kv.Value);
                foreach (ERarity r in new[] { ERarity.Common, ERarity.Uncommon, ERarity.Rare, ERarity.Epic, ERarity.Legendary })
                    outl.Add("pool " + r + "=" + Progression.Pool(set, r).Count);
                List<string> al = new List<string>();
                foreach (KeyValuePair<string, int> kv in alts) al.Add(kv.Key + " " + kv.Value);
                outl.Add("fused drawn=" + fused + ", packs not 12/4/1 as shown=" + badMix + ", alternate arts by shown rarity: " + string.Join(" ", al.ToArray()));
                Dictionary<ETreasureChestType, int> chests = new Dictionary<ETreasureChestType, int>();
                for (int k = 0; k < n; k++) { ETreasureChestType c = RollRarity(); int v; chests.TryGetValue(c, out v); chests[c] = v + 1; }
                foreach (KeyValuePair<ETreasureChestType, int> kv in chests) outl.Add("chest " + kv.Key + "=" + kv.Value);
                return set.m_Name + ": " + n + " packs, " + total + " cards, " + noRare + " without a rare; " + string.Join(", ", outl.ToArray());
            }
            if (sub == "client")
            {
                // dev: "packs client" = the client's chests (as Open Multiple compares them) and the Pack Opening screen's selected one
                List<string> o = new List<string>();
                UIPackListViewModel vm = UnityEngine.Object.FindObjectOfType<UIPackListViewModel>();
                InventoryTreasureChest sel = vm != null ? typeof(UIPackListViewModel).GetField("m_Curr_SelectedChest", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(vm) as InventoryTreasureChest : null;
                Func<InventoryTreasureChest, string> d = x => x == null ? "null" : x.m_Name + " inst=" + x.TreasureChestInstance + " set=" + x.SetId + " type=" + x.TreasureChestType + " promo=" + x.PromotionalID + " spin=" + x.TreasureSpinType;
                o.Add("selected: " + d(sel));
                foreach (KeyValuePair<ulong, InventoryTreasureChest> kv in GameClient.Instance.PlayerProfile.InventoryChests)
                    o.Add(kv.Key + ": " + d(kv.Value) + (sel != null && sel.IsSameTemplate(kv.Value) ? " SAME" : ""));
                return string.Join("\n", o.ToArray());
            }
            if (sub == "camp" && parts.Length > 2)
            {
                // dev: "packs camp <loot_pack> [n]" = n campaign packs of that loot table (e.g. Kraken's_Cove), as bought in the store
                string lp = parts[2].Replace('_', ' ');
                int n = parts.Length > 3 ? int.Parse(parts[3]) : 1;
                for (int k = 0; k < n; k++)
                {
                    inventory_bits b = GiveCampaignPack(lp);
                    if (b == null) return "no campaign pack " + lp;
                    ShowChest(b.Id);
                }
                return n + " x " + Loot.PackItemName(lp);
            }
            if (sub == "give" && parts.Length > 2)
            {
                string name = parts[2].Replace('_', ' ');
                int n = parts.Length > 3 ? int.Parse(parts[3]) : 1;
                foreach (InventoryItemData i in Singleton<TemplateManager>.Instance.InventoryItems.Values)
                    if (i is InventoryCardPack && i.m_Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        for (int k = 0; k < n; k++) { inventory_bits b = Inventory.GrantSilently(i.m_Id); if (b != null) GameClient.Instance.PlayerProfile.AddInventoryItem(b); }
                        return n + " x " + i.m_Name;
                    }
                return "no pack " + name;
            }
            List<string> l = new List<string>();
            foreach (Chest c in s_Chests.Values) l.Add(c.Id + " " + c.Rarity + " " + c.Spin);
            return s_Chests.Count + " chest(s)" + (l.Count > 0 ? ": " + string.Join(", ", l.ToArray()) : "");
        }
    }
}
