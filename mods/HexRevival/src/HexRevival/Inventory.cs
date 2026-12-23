using System;
using System.Collections.Generic;
using System.IO;
using Game.Shared;
using Game.Shared.Domain;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Inventory items (champion equipment) owned by the current save.
    ///
    /// "Unlock everything" saves own one of each equipment. Progression saves own what is listed
    /// in inventory.txt (one "template count" line per item), earned by playing. Instance ids are
    /// numbered again at each login.
    ///
    /// Crafting materials (gems, ores, parts) are stacked: the client gets one item whose quantity is the count, as the
    /// original server sent stackable items (the Stash adds up PlayerInventoryItem.Quantity). Every other item is one
    /// client item per unit. Unified gems reach hundreds of thousands (a legendary copy breaks down into 1000): one
    /// client object each ran the 32-bit game out of memory while converting, and again at each load of that save
    /// (GooseChase, 2026-12-01). Stacked counts change only through this class (SyncStack), and their client item is
    /// replaced, never removed unit by unit.
    /// </summary>
    public static class Inventory
    {
        private static ulong s_NextId = 1;
        private static UID s_Owner;
        private static readonly Dictionary<ResourceId, int> s_Counts = new Dictionary<ResourceId, int>();

        private static string FilePath { get { return Saves.File("inventory.txt"); } }

        /// <summary>Inventory of the current save, for the profile sent at login.</summary>
        public static List<inventory_bits> Build(UID owner)
        {
            s_Owner = owner;
            s_NextId = 1;
            s_Counts.Clear();
            Crafting.Register();   // the crafting materials' templates, before the client reads the items
            // Items earned or bought (sleeves, coins, battleboards; equipment on progression saves).
            LoadFile();
            if (Saves.Current.UnlockAll)
            {
                // Everything unlocked: every equipment, sleeve, battleboard and coin.
                foreach (InventoryItemData item in Singleton<TemplateManager>.Instance.InventoryItems.Values)
                    if (item is InventoryEquipmentData || (item is InventoryDeckSleeve && Sleeves.HasPicture(item)) || item is InventoryGameboardData || item is InventoryCoinData) s_Counts[item.m_Id] = 1;
                foreach (InventoryMercenaryData m in Mercenaries.Obtainable()) s_Counts[m.m_Id] = 1;
            }
            List<inventory_bits> res = new List<inventory_bits>();
            foreach (KeyValuePair<ResourceId, int> kv in s_Counts)
            {
                if (IsStacked(kv.Key))
                {
                    if (Crafting.Active) res.Add(NewInstance(kv.Key, kv.Value));   // crafting off: its materials kept, not shown
                    continue;
                }
                for (int i = 0; i < kv.Value; i++) res.Add(NewInstance(kv.Key));
            }
            inventory_bits sacks = Siege.SackItem(owner);   // Siege Sacks and Cosmic Coins, inventory currencies
            if (sacks != null) res.Add(sacks);
            inventory_bits coins = Store.CosmicCoinItem(owner);
            if (coins != null) res.Add(coins);
            Debug.Log("[HexRevival] [Inventory] " + res.Count + " item(s)");
            return res;
        }

        /// <summary>
        /// Adds an item to the save; returns the instance to hand to the client (null for equipment on "unlock
        /// everything" saves, which own every equipment already).
        /// </summary>
        public static inventory_bits GrantSilently(ResourceId template)
        {
            if (Saves.Current == null) return null;
            InventoryItemData data = Singleton<TemplateManager>.Instance.GetInventoryItem(template);
            if (Saves.Current.UnlockAll && (data is InventoryEquipmentData || data is InventoryDeckSleeve || data is InventoryGameboardData || data is InventoryCoinData || (data is InventoryMercenaryData && Count(template) > 0))) return null;
            if (IsStacked(template)) { GrantMany(template, 1); return null; }   // the client's stack is updated instead
            int n;
            s_Counts.TryGetValue(template, out n);
            s_Counts[template] = n + 1;
            SaveFile();
            return NewInstance(template);
        }

        /// <summary>
        /// n of an item, saved once; the instances to hand to the client (none for a stacked item: its client stack is
        /// updated here).
        /// </summary>
        public static List<inventory_bits> GrantMany(ResourceId template, int n)
        {
            List<inventory_bits> res = new List<inventory_bits>();
            if (Saves.Current == null || n <= 0) return res;
            int had;
            s_Counts.TryGetValue(template, out had);
            s_Counts[template] = (int)Math.Min(int.MaxValue, (long)had + n);
            SaveFile();
            if (IsStacked(template)) { SyncStack(template); return res; }
            for (int i = 0; i < n; i++) res.Add(NewInstance(template));
            return res;
        }

        /// <summary>Removes up to n of an item from the save (stardust, crafting materials); returns how many were removed.</summary>
        public static int Consume(ResourceId template, int n)
        {
            int taken = Math.Min(n, Count(template));
            if (taken > 0) Remove(template, taken);
            return Math.Max(0, taken);
        }

        /// <summary>Takes n of this item from the save (opened packs).</summary>
        public static void Remove(ResourceId template, int n)
        {
            int have;
            if (!s_Counts.TryGetValue(template, out have)) return;
            if (have <= n) s_Counts.Remove(template); else s_Counts[template] = have - n;
            SaveFile();
            if (IsStacked(template)) SyncStack(template);
        }

        /// <summary>
        /// Takes and gives stacked items in one save (the unified gems conversion): the file holds either the whole
        /// exchange or none of it, whatever happens to the game in between. Takes at most what the save owns.
        /// </summary>
        public static void Exchange(Dictionary<ResourceId, int> take, Dictionary<ResourceId, int> give)
        {
            if (Saves.Current == null) return;
            HashSet<ResourceId> changed = new HashSet<ResourceId>();
            foreach (KeyValuePair<ResourceId, int> kv in take)
            {
                int have = Count(kv.Key), n = Math.Min(have, kv.Value);
                if (n <= 0) continue;
                if (have <= n) s_Counts.Remove(kv.Key); else s_Counts[kv.Key] = have - n;
                changed.Add(kv.Key);
            }
            foreach (KeyValuePair<ResourceId, int> kv in give)
            {
                if (kv.Value <= 0) continue;
                s_Counts[kv.Key] = (int)Math.Min(int.MaxValue, (long)Count(kv.Key) + kv.Value);
                changed.Add(kv.Key);
            }
            SaveFile();
            foreach (ResourceId id in changed) if (IsStacked(id)) SyncStack(id);
        }

        /// <summary>Whether the client gets this item as one stack (crafting materials; see the class summary).</summary>
        public static bool IsStacked(ResourceId template) { return Crafting.IsMaterial(template); }

        /// <summary>The client's stack of a stacked item set to the save's count (replaced, or removed at 0).</summary>
        public static void SyncStack(ResourceId template)
        {
            try
            {
                Game.Client.PlayerProfile profile = Game.Client.GameClient.Instance != null ? Game.Client.GameClient.Instance.PlayerProfile : null;
                if (profile == null) return;
                int n = Crafting.Active ? Count(template) : 0;
                bool same = false;
                foreach (Game.Client.PlayerInventoryItem i in profile.InventoryItems.ToArray())
                {
                    if (i.TemplateId != template) continue;
                    if (!same && i.Quantity == n) { same = true; continue; }   // already right (kept once)
                    profile.RemoveInventoryItem(i.ItemUid);
                }
                if (!same && n > 0) profile.AddInventoryItem(NewInstance(template, n));
            }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [Inventory] stack " + template + ": " + e.Message); }
        }

        /// <summary>The items the save owns (templates).</summary>
        public static List<ResourceId> Owned() { return new List<ResourceId>(s_Counts.Keys); }

        /// <summary>How many of this item the save owns.</summary>
        public static int Count(ResourceId template)
        {
            int n;
            return s_Counts.TryGetValue(template, out n) ? n : 0;
        }

        private static inventory_bits NewInstance(ResourceId template, int quantity = 1)
        {
            inventory_bits inv = new inventory_bits();
            inv.Id = s_NextId++;
            inv.TemplateID = template;
            inv.ItemQuantity = quantity;
            inv.ClaimDate = DateTime.MinValue;
            inv.EscrowStatus = "";
            inv.OwnerReckId = s_Owner.GetInstanceId();
            return inv;
        }

        /// <summary>How inventory.txt is read (Saves.SpecsOf, before the login).</summary>
        internal static HexRevival.SaveFile.Spec FileSpec(string path) { return new HexRevival.SaveFile.Spec { Path = path, Valid = line => { int n; string[] p = line.Split(' '); return p.Length == 2 && int.TryParse(p[1], out n) && new ResourceId(p[0]).IsValid; }, MayBeEmpty = true }; }

        private static void LoadFile()
        {
            try
            {
                foreach (string line in HexRevival.SaveFile.Lines(FileSpec(FilePath)))
                {
                    string[] p = line.Split(' ');
                    int n;
                    if (p.Length == 2 && int.TryParse(p[1], out n) && n > 0) s_Counts[new ResourceId(p[0])] = n;
                }
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Inventory] read: " + e); }
        }

        private static void SaveFile()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (KeyValuePair<ResourceId, int> kv in s_Counts) lines.Add(kv.Key + " " + kv.Value);
                HexRevival.SaveFile.WriteLines(FilePath, lines);
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Inventory] save: " + e); }
        }
    }
}
