using System;
using System.Collections.Generic;
using System.Text;
using Game.Client;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// The mercenary sheet's "Dismiss" button (UICampaignCharacterSheet, the right-click on a mercenary in the party
    /// screen, the champion list or the Stash): see Mercenaries.Dismiss. A copy of the sheet's Close button, right of
    /// it, shown for an owned mercenary on offline accounts; it asks first (UISystem.DisplayConfirm), then closes the sheet.
    /// </summary>
    public static class MercSheetUi
    {
        private static UICampaignCharacterSheet s_Sheet;
        private static InventoryMercenaryData s_Merc;

        /// <summary>UICampaignCharacterSheet.SetMercenary (postfixed).</summary>
        public static void OnSetMercenary(UICampaignCharacterSheet sheet, MercenaryTemplate merc)
        {
            s_Sheet = sheet;
            s_Merc = Mercenaries.CanDismiss ? Mercenaries.OwnedOf(merc) : null;
            Refresh();
        }

        /// <summary>UICampaignCharacterSheet.SetChampion / SetPvPChampion (postfixed): a champion, no button.</summary>
        public static void OnSetChampion(UICampaignCharacterSheet sheet)
        {
            s_Sheet = sheet;
            s_Merc = null;
            Refresh();
        }

        private const string ButtonName = "HexRevival_Dismiss";

        private static void Refresh()
        {
            try
            {
                if (s_Sheet == null) return;
                // The sheet's Close button at the bottom (its frame also has an "X" Button_Close at the top right).
                Transform close = null;
                Transform frame = s_Sheet.transform.Find("Visibility/Frame");
                if (frame != null) foreach (Transform c in frame) if (c.name == "Button_Close" && c.Find("Label_Close") != null) close = c;
                if (close == null) { Debug.LogWarning("[HexRevival] [Mercenaries] no Close button on the sheet"); return; }
                Transform b = close.parent.Find(ButtonName);
                if (b == null)
                {
                    if (s_Merc == null) return;
                    b = Clone(close.gameObject).transform;
                }
                b.gameObject.SetActive(s_Merc != null);
                if (s_Merc == null) return;
                UILabel l = b.GetComponentInChildren<UILabel>(true);
                if (l != null) l.text = Loc.Get("merc_dismiss") + " (+" + Mercenaries.DismissGold(s_Merc).ToString("N0") + ")";
            }
            catch (Exception e) { Debug.LogError("[HexRevival] [Mercenaries] dismiss button: " + e); }
        }

        /// <summary>The Close button's copy, 260 pixels right of it, with our click (as CraftUi.Clone).</summary>
        private static GameObject Clone(GameObject close)
        {
            GameObject b = UiClone.Copy(close, ButtonName);
            UiClone.Strip(b);
            UiClone.ShiftX(b, 260f);
            HashSet<GameObject> wired = new HashSet<GameObject>();
            foreach (UIButton ub in b.GetComponentsInChildren<UIButton>(true))
            {
                ub.onClick.Clear();
                if (wired.Add(ub.gameObject)) ub.onClick.Add(new EventDelegate(OnClick));
            }
            foreach (Collider c in b.GetComponentsInChildren<Collider>(true))
                if (c.GetComponent<UIButton>() == null) UIEventListener.Get(c.gameObject).onClick = go => OnClick();
            return b;
        }

        private static void OnClick()
        {
            InventoryMercenaryData m = s_Merc;
            if (m == null) return;
            string name = m.m_Name.Trim();
            int copies = Mercenaries.Copies(m), each = Mercenaries.DismissGold(m);
            UIModalPopupViewModel.ClickHandler all = () => Done(m, name, copies), extra = () => Done(m, name, copies - 1);
            if (copies <= 1)
                UISystem.DisplayConfirm(Loc.Get("merc_dismiss_confirm", name, each.ToString("N0")), Loc.Get("merc_dismiss_title"), null, all);
            else
                // Several copies (TalekithOP, 2026-12-01): the extra ones only, or all of them.
                UISystem.Display3ButtonPopup(Loc.Get("merc_dismiss_copies", name, copies, each.ToString("N0")), Loc.Get("merc_dismiss_title"),
                    null, extra, all, Localization.Get("Cancel"), Loc.Get("merc_dismiss_extra", copies - 1), Loc.Get("merc_dismiss_all", copies));
        }

        private static void Done(InventoryMercenaryData m, string name, int copies)
        {
            int got = Mercenaries.Dismiss(m, copies);
            if (got <= 0) return;
            if (Mercenaries.Copies(m) == 0)
            {
                s_Merc = null;
                UISystem.SetTaggedUIElementVisible("CharacterSheet", false, true);
            }
            else Refresh();
            Notices.Show(Loc.Get("merc_dismissed", name, got.ToString("N0")));
        }

        /// <summary>Dev "mercsheet &lt;name&gt;": opens the sheet of an owned mercenary (as the champion list's right-click); "mercsheet dump": its tree; "mercsheet click": the Dismiss button.</summary>
        public static string Command(string[] parts)
        {
            string arg = parts.Length > 1 ? string.Join(" ", parts, 1, parts.Length - 1) : "";
            if (arg == "click") { if (s_Merc == null) return "no dismissable mercenary shown"; OnClick(); return "asked"; }
            if (arg == "dump")
            {
                UICampaignCharacterSheet sheet = s_Sheet != null ? s_Sheet : UnityEngine.Object.FindObjectOfType<UICampaignCharacterSheet>();
                if (sheet == null) return "no sheet";
                StringBuilder sb = new StringBuilder();
                Dump(sheet.transform, "", sb);
                return sb.ToString();
            }
            foreach (InventoryMercenaryData m in Mercenaries.Obtainable())
            {
                if (Inventory.Count(m.m_Id) == 0 || m.m_Name == null || m.m_Name.IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0) continue;
                Mercenaries.RefreshCosts();   // as the campaign does at its first load (the sheet's level and upgrade price)
                UICampaignCharacterSheet sheet = UISystem.SetTaggedUIElementVisible("CharacterSheet", true, true) as UICampaignCharacterSheet;
                if (sheet == null) return "no sheet";
                sheet.SetMercenary(m.MercenaryTemplate, 0);
                return "sheet of " + m.m_Name;
            }
            return "no owned mercenary " + arg;
        }

        private static void Dump(Transform t, string path, StringBuilder sb)
        {
            path = path + "/" + t.name;
            if (sb.Length > 12000) return;
            string extra = "";
            UILabel l = t.GetComponent<UILabel>();
            if (l != null) extra += " label='" + l.text + "'";
            foreach (MonoBehaviour mb in t.GetComponents<MonoBehaviour>()) if (mb != null) extra += " " + mb.GetType().Name;
            NguiBinding b = t.GetComponent<NguiBinding>();
            if (b != null) extra += " path=" + b.Path;
            sb.Append(t.gameObject.activeInHierarchy ? "" : "(off) ").Append(path).Append(" pos=").Append(t.localPosition).Append(extra).Append('\n');
            foreach (Transform c in t) Dump(c, path, sb);
        }
    }
}
