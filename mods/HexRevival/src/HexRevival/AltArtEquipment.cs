using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Game.Shared;
using Game.Shared.Mechanics;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// Equipment on alternate art cards (Stigro: War Machinist's alternate art kept its text with Tinkerer's Robe).
    /// A card's equipment versions are listed in its template's rule data (AlternateVersions, each with its
    /// RequiredEquipment); the game files list them on the base card only, not on its alternate art. The game picks the
    /// version in two places: CardTemplate.GetEquippedCardTemplate (deck editor, card text) and
    /// Session.CheckForAlternateCardTemplate (battle). For an alternate art without versions, both now take the base
    /// card's version and give it the alternate art's picture: a copy of the equipped template, registered under an id
    /// made from both ids (the same on every PC, for online games).
    ///
    /// The same goes for any other printing of a card with the same name and text but no versions of its own (reprints
    /// in other sets, e.g. Boulder Brute, Execute, Immortal Tears; found by the dev "eqscan", 2026-12-01): its equipment
    /// did nothing either.
    /// </summary>
    public static class AltArtEquipment
    {
        private static Dictionary<string, CardTemplate> s_Bases;
        private static readonly Dictionary<string, CardTemplate> s_Copies = new Dictionary<string, CardTemplate>();

        /// <summary>Postfix of both lookups: the equipped version of an alternate art, from its base card's.</summary>
        public static CardTemplate Equipped(CardTemplate asked, CardTemplate found, Func<CardTemplate, CardTemplate> lookup)
        {
            try
            {
                if (asked == null || found != asked || asked.m_EquipmentModifiedCard || HasVersions(asked)) return found;
                CardTemplate b = Base(asked);
                if (b == null || b == asked || (!asked.m_HasAlternateArt && b.m_GameText != asked.m_GameText)) return found;
                CardTemplate equipped = lookup(b);
                return equipped == null || equipped == b ? found : Copy(equipped, asked);
            }
            catch (Exception e) { Debug.LogWarning("[HexRevival] [AltArtEquipment] " + e); return found; }
        }

        private static bool HasVersions(CardTemplate t)
        {
            TACList l = t.tac != null ? t.tac.Get(ListAttrs.AlternateVersions) : null;
            return l != null && l.Count > 0;
        }

        /// <summary>The card with the same name that has equipment versions and is neither an alternate art nor an equipped version.</summary>
        private static CardTemplate Base(CardTemplate alt)
        {
            if (s_Bases == null)
            {
                s_Bases = new Dictionary<string, CardTemplate>();
                foreach (CardTemplate t in Singleton<TemplateManager>.Instance.Cards.Values)
                    if (t != null && !t.m_HasAlternateArt && !t.m_EquipmentModifiedCard && HasVersions(t) && !s_Bases.ContainsKey(t.m_Name))
                        s_Bases[t.m_Name] = t;
            }
            CardTemplate b;
            return s_Bases.TryGetValue(alt.m_Name, out b) ? b : null;
        }

        /// <summary>
        /// Dev "eqscan [name]": every card printing (same name) without the equipment versions another printing of
        /// that name has; with a name, every printing of that card.
        /// </summary>
        public static string Scan(string name)
        {
            Dictionary<string, List<CardTemplate>> byName = new Dictionary<string, List<CardTemplate>>();
            foreach (CardTemplate t in Singleton<TemplateManager>.Instance.Cards.Values)
            {
                if (t == null || t.m_Name == null || t.m_EquipmentModifiedCard) continue;
                List<CardTemplate> l;
                if (!byName.TryGetValue(t.m_Name, out l)) byName[t.m_Name] = l = new List<CardTemplate>();
                l.Add(t);
            }
            StringBuilder sb = new StringBuilder();
            int n = 0;
            foreach (KeyValuePair<string, List<CardTemplate>> kv in byName)
            {
                if (name.Length > 0 && !string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)) continue;
                CardTemplate withVersions = kv.Value.Find(HasVersions);
                if (name.Length == 0 && (withVersions == null || kv.Value.Count < 2)) continue;
                foreach (CardTemplate t in kv.Value)
                {
                    if (name.Length == 0 && HasVersions(t)) continue;
                    n++;
                    sb.Append(kv.Key).Append(" | ").Append(t.m_Id.m_Guid).Append(" versions=").Append(HasVersions(t) ? t.tac.Get(ListAttrs.AlternateVersions).Count : 0)
                      .Append(" altArt=").Append(t.m_HasAlternateArt).Append(" set=").Append(t.m_SetId).Append(" rarity=").Append(t.m_CardRarity)
                      .Append(" sameText=").Append(withVersions != null && withVersions.m_GameText == t.m_GameText)
                      .Append(" image=").Append(t.m_CardImagePath).Append('\n');
                }
            }
            return n + " printing(s)\n" + sb;
        }

        /// <summary>Dev "eqversions &lt;card guid&gt;": the card's equipment versions and, in a battle, whether each one's condition holds for the human player.</summary>
        public static string Versions(string guid)
        {
            CardTemplate t = Singleton<TemplateManager>.Instance.GetCardTemplate(new ResourceId(new Guid(guid)));
            if (t == null || !HasVersions(t)) return "no versions";
            StandaloneSession ss = Server.CurrentSession;
            Player human = null;
            if (ss != null) foreach (Player pl in ss.GetAllPlayers()) if (pl != null && !Server.IsAIId(pl.m_PlayerId)) human = pl;
            StringBuilder sb = new StringBuilder();
            sb.Append("session=").Append(ss != null).Append(" human=").Append(human != null ? human.m_PlayerId.ToString() + " equipment=" + string.Join(",", human.m_Equipment.ConvertAll(e => e.m_Guid.ToString().Substring(0, 8)).ToArray()) : "none");
            if (human != null) { CardTemplate pick = ss.CheckForAlternateCardTemplate(t, human); sb.Append(" game's pick=").Append(pick != null ? pick.m_Id.m_Guid.ToString() : "null"); }
            sb.Append('\n');
            foreach (TAC v in t.tac.Get(ListAttrs.AlternateVersions))
            {
                TAC cond = v.Get(TACAttrs.Condition);
                string holds = "?";
                if (human != null && cond != null)
                    try { holds = ss.EvaluateCondition(cond, new TAC(), human).ToString(); } catch (Exception e) { holds = "error " + e.Message; }
                sb.Append(v.Get(StringAttrs.Guid)).Append(" condition=").Append(holds).Append('\n').Append(v.ToString()).Append("\n\n");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Dev "eqtext": every card version made by one equipment item, compared with that item's own text. Lists the
        /// abilities the version adds whose text is not in the item's description (e.g. Spirit of Retribution's
        /// "[DIAMOND]:" threshold, g00dbye 2026-12-03; The Ruin of Ripplewood's "or less", ZymmerOP 2026-12-02).
        /// </summary>
        public static string TextCheck()
        {
            TemplateManager tm = Singleton<TemplateManager>.Instance;
            StringBuilder sb = new StringBuilder();
            int versions = 0, odd = 0;
            foreach (CardTemplate t in tm.Cards.Values)
            {
                if (t == null || !HasVersions(t) || t.m_CardAbilities == null) continue;
                HashSet<ResourceId> baseAbilities = new HashSet<ResourceId>();
                foreach (CardAbilityContainer a in t.m_CardAbilities) baseAbilities.Add(a.m_CardAbilityId);
                foreach (TAC v in t.tac.Get(ListAttrs.AlternateVersions))
                {
                    TAC cond = v.Get(TACAttrs.Condition);
                    TACList req = cond != null ? cond.Get(ListAttrs.RequiredEquipment) : null;
                    if (req == null || req.Count != 1) continue;   // one item: its text must describe the whole change
                    string g = v.Get(StringAttrs.Guid), ig = req[0].Get(StringAttrs.Guid);
                    if (string.IsNullOrEmpty(g) || string.IsNullOrEmpty(ig)) continue;
                    CardTemplate vt = tm.GetCardTemplate(new ResourceId(new Guid(g)));
                    InventoryItemData item = tm.GetInventoryItem(new ResourceId(new Guid(ig)));
                    if (vt == null || item == null || vt.m_CardAbilities == null) continue;
                    versions++;
                    string desc = Plain(item.m_Description);
                    foreach (CardAbilityContainer a in vt.m_CardAbilities)
                    {
                        if (baseAbilities.Contains(a.m_CardAbilityId)) continue;
                        AbilityTemplate at = tm.GetAbilityTemplate(a.m_CardAbilityId);
                        if (at == null) continue;
                        string text = Plain(at.m_GameText);
                        string cond2 = at.m_AbilityCondition != null ? at.m_AbilityCondition.GetType().Name : "";
                        if (text.Length == 0 || desc.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        odd++;
                        sb.Append(t.m_Name).Append(" + ").Append(item.m_Name).Append(" (").Append(g.Substring(0, 8)).Append(")\n  card:  ").Append(text)
                          .Append(cond2.Length > 0 ? "  [condition " + cond2 + "]" : "").Append("\n  item:  ").Append(desc).Append('\n');
                    }
                }
            }
            return versions + " one-item versions, " + odd + " added abilities not in their item's text\n" + sb;
        }

        /// <summary>Text without markup, quotes or the X marker, spaces collapsed.</summary>
        private static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>|\\[[a-z/][^\\]]*\\]", "");
            s = s.Replace("[(X)]", "X").Replace("\"", "").Replace("\n", " ");
            return System.Text.RegularExpressions.Regex.Replace(s, "\\s+", " ").Trim();
        }

        /// <summary>
        /// Dev "eqdupes [name]": equipment names held by several item templates, with how many card versions require each
        /// id: a copy whose id no version requires does nothing on its card.
        /// </summary>
        public static string Dupes(string name)
        {
            Dictionary<ResourceId, int> required = new Dictionary<ResourceId, int>();
            foreach (CardTemplate t in Singleton<TemplateManager>.Instance.Cards.Values)
            {
                if (t == null || !HasVersions(t)) continue;
                foreach (TAC v in t.tac.Get(ListAttrs.AlternateVersions))
                {
                    TAC cond = v.Get(TACAttrs.Condition);
                    TACList req = cond != null ? cond.Get(ListAttrs.RequiredEquipment) : null;
                    if (req == null) continue;
                    foreach (TAC r in req)
                    {
                        string g = r.Get(StringAttrs.Guid);
                        if (string.IsNullOrEmpty(g)) continue;
                        ResourceId id = new ResourceId(new Guid(g));
                        int n; required.TryGetValue(id, out n); required[id] = n + 1;
                    }
                }
            }
            Dictionary<string, List<InventoryItemData>> byName = new Dictionary<string, List<InventoryItemData>>();
            foreach (InventoryItemData i in Singleton<TemplateManager>.Instance.InventoryItems.Values)
            {
                if (!(i is InventoryEquipmentData) || i.m_Name == null) continue;
                List<InventoryItemData> l;
                if (!byName.TryGetValue(i.m_Name.Trim(), out l)) byName[i.m_Name.Trim()] = l = new List<InventoryItemData>();
                l.Add(i);
            }
            StringBuilder sb = new StringBuilder();
            int groups = 0;
            foreach (KeyValuePair<string, List<InventoryItemData>> kv in byName)
            {
                if (name.Length > 0 ? !string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase) : kv.Value.Count < 2) continue;
                groups++;
                foreach (InventoryItemData i in kv.Value)
                {
                    int n; required.TryGetValue(i.m_Id, out n);
                    sb.Append(kv.Key).Append(" | ").Append(i.m_Id.m_Guid).Append(" required by ").Append(n).Append(" version(s), owned ").Append(Inventory.Count(i.m_Id)).Append('\n');
                }
            }
            return groups + " name(s)\n" + sb;
        }

        /// <summary>The equipped template with the other printing's picture and frame.</summary>
        private static CardTemplate Copy(CardTemplate equipped, CardTemplate alt)
        {
            string key = equipped.m_Id.m_Guid + "|" + alt.m_Id.m_Guid;
            CardTemplate c;
            if (s_Copies.TryGetValue(key, out c)) return c;
            c = (CardTemplate)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(equipped, null);
            using (MD5 md5 = MD5.Create())
                c.m_Id = new ResourceId(new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes("HexRevival.AltArtEquipment|" + key))));
            c.m_CardImagePath = alt.m_CardImagePath;
            c.m_ArtNumber = alt.m_ArtNumber;
            c.m_ArtistName = alt.m_ArtistName;
            c.m_ArtStatus = alt.m_ArtStatus;
            c.m_HasAlternateArt = alt.m_HasAlternateArt;
            c.m_HasExtendedArt = alt.m_HasExtendedArt;
            c.m_CardLayoutId = alt.m_CardLayoutId;
            c.m_DefaultLayout = alt.m_DefaultLayout;
            c.m_HasExtendedLayout = alt.m_HasExtendedLayout;
            c.m_ExtendedLayout = alt.m_ExtendedLayout;
            FieldInfo cards = typeof(TemplateManager).GetField("m_Cards", BindingFlags.Instance | BindingFlags.NonPublic);
            Dictionary<ResourceId, CardTemplate> all = cards != null ? cards.GetValue(Singleton<TemplateManager>.Instance) as Dictionary<ResourceId, CardTemplate> : null;
            if (all != null) all[c.m_Id] = c;
            s_Copies[key] = c;
            Debug.Log("[HexRevival] [AltArtEquipment] " + alt.m_Name + ": equipped version " + equipped.m_Id.m_Guid + " with the alternate art of " + alt.m_Id.m_Guid + " -> " + c.m_Id.m_Guid);
            return c;
        }
    }
}
