using System.Collections.Generic;
using Game.Client.GameState;
using Reckoning.Game;
using UnityEngine;

namespace HexRevival
{
    /// <summary>
    /// How to play, drawn over the game's login screen. First the online profile: it logs in with its own account and
    /// opens the online lobby (see OnlineProfile, OnlineLobby); the first time, its form. Then the offline accounts
    /// (local saves), with "Create a new account" (name, "unlock everything", "play the tutorial", prices and starting
    /// gold); choosing an account logs in with it. Same look as the Quick Match menu (see GameSkin).
    /// </summary>
    public class AccountMenu : MonoBehaviour
    {
        private enum Screen { List, Create, Online, Delete, Problem }
        /// <summary>The account the Delete screen asks about.</summary>
        private Saves.Info m_ToDelete;

        // The Problem screen: the account that was not opened, its file and what is wrong with it.
        private Saves.Info m_Blocked;
        private string m_ProblemFile;
        private SaveFile.State m_Problem;
        /// <summary>Damaged files the player chose to go on with.</summary>
        private readonly HashSet<string> m_Accepted = new HashSet<string>();

        private Screen m_Screen = Screen.List;
        private List<Saves.Info> m_Saves;
        private Vector2 m_Scroll;
        private string m_Name = "";
        private bool m_Unlock;
        private bool m_Tutorial = true;
        private bool m_GoldPrices = true;
        private bool m_AllGems;
        private bool m_Crafting;
        private bool m_ExtraStore;
        private bool m_CheapPacks;
        private string m_StartGold = "0", m_StartPlatinum = "0";
        private string m_GoldPerPlatinum = Store.DefaultGoldPerPlatinum.ToString(), m_GoldDivisor = "1";
        private string m_GoldPerSack = Store.DefaultGoldPerPrize.ToString(), m_GoldPerCosmic = Store.DefaultGoldPerPrize.ToString();
        private Vector2 m_CreateScroll;
        private float m_CreateHeight = 1000;
        private string m_Error;
        private readonly ProfileForm m_Profile = new ProfileForm();
        private static AccountMenu s_Instance;
        private void Awake() { s_Instance = this; }

        /// <summary>Dev: "profile edit|list" (the screen shown), "profile play &lt;account&gt;|online", "profile logout".</summary>
        public static string Command(string[] parts)
        {
            if (s_Instance == null) return "no menu";
            string sub = parts.Length > 1 ? parts[1] : "";
            if (sub == "profile") s_Instance.EditProfile();
            else if (sub == "play" && parts.Length > 2)
            {
                // Dev: logs in with an offline account (created, everything unlocked, if missing) or "online".
                string name = string.Join(" ", parts, 2, parts.Length - 2);
                s_Instance.Play(name == "online" ? Saves.Online : Saves.FindOrCreate(name));
                return "logging in " + name;
            }
            else if (sub == "playnew" && parts.Length > 2)
            {
                // Dev: a new progression account (cards earned by playing).
                string name = string.Join(" ", parts, 2, parts.Length - 2);
                s_Instance.Play(Saves.Create(name, false));
                return "logging in new account " + name;
            }
            else if (sub == "logout") { Singleton<Main>.Instance.RequestLogOut(); return "logging out"; }
            else if (sub == "delete" && parts.Length > 2)
            {
                // Dev: "profile delete <account> [confirm]" = the Delete screen for that account; "confirm" deletes it as its button does.
                bool confirm = parts[parts.Length - 1] == "confirm";
                string name = string.Join(" ", parts, 2, parts.Length - (confirm ? 3 : 2));
                Saves.Info target = Saves.List().Find(x => x.Name == name);
                if (target == null) return "no account " + name;
                if (confirm) { string to = Saves.Delete(target); s_Instance.m_Saves = Saves.List(); s_Instance.m_Screen = Screen.List; return to != null ? "deleted, moved to " + to : "not deleted"; }
                s_Instance.m_ToDelete = target;
                s_Instance.m_Screen = Screen.Delete;
            }
            else if (sub == "create")
            {
                // Dev: "profile create [nogold] [down]" = the new account screen, with "Pay everything in gold" off and
                // scrolled down if asked (on the login screen, for screenshots of the form).
                s_Instance.ResetCreate();
                s_Instance.m_GoldPrices = System.Array.IndexOf(parts, "nogold") < 0;
                if (System.Array.IndexOf(parts, "down") >= 0) s_Instance.m_CreateScroll = new Vector2(0, 10000);
            }
            else s_Instance.m_Screen = Screen.List;
            OnlineProfile op = OnlineProfile.Current;
            return s_Instance.m_Screen + " - " + op.Name + " " + op.PlayerId;
        }
        /// <summary>The new account screen, with its default choices.</summary>
        private void ResetCreate()
        {
            m_Screen = Screen.Create;
            m_Name = ""; m_Unlock = false; m_Tutorial = true; m_Error = null;
            m_GoldPrices = true; m_StartGold = "0"; m_StartPlatinum = "0"; m_AllGems = false; m_Crafting = false; m_ExtraStore = false; m_CheapPacks = false;
            m_GoldPerPlatinum = Store.DefaultGoldPerPlatinum.ToString(); m_GoldDivisor = "1"; m_CreateScroll = Vector2.zero;
            m_GoldPerSack = Store.DefaultGoldPerPrize.ToString(); m_GoldPerCosmic = Store.DefaultGoldPerPrize.ToString();
        }

        private bool m_LoggingIn;
        private float m_LoginRequestedAt, m_BackSince = -1f;
        private bool m_LeftLogin;
        private readonly List<Behaviour> m_DisabledUi = new List<Behaviour>();

        private static bool OnLoginScreen()
        {
            try
            {
                Main main = Singleton<Main>.Instance;
                if (main == null || main.m_GameClient == null || main.m_GameClient.StateManager == null) return false;
                // The login screen shows up as Login, Title or Unknown depending on how it was reached.
                EGameState s = main.m_GameClient.StateManager.CurrentGameState;
                if (s != EGameState.Login && s != EGameState.Title && s != EGameState.Unknown) return false;
                UILoginDialogViewModel login = FindObjectOfType<UILoginDialogViewModel>();
                return login != null && login.isActiveAndEnabled;
            }
            catch { return false; }
        }

        private bool Visible { get { return !m_LoggingIn && OnLoginScreen(); } }

        private void Update()
        {
            SaveFile.Tick();
            bool onLogin = OnLoginScreen();
            // Back on the login screen after logging out: choose an account again.
            float now = Time.realtimeSinceStartup;
            if (!onLogin && m_LoggingIn && now - m_LoginRequestedAt > 5f) m_LoggingIn = false;
            // Logged out within these 5 seconds: the login screen was left, and has been back for a moment (not only between
            // two screens of the login).
            if (!onLogin) { m_LeftLogin = true; m_BackSince = -1f; }
            else if (m_LoggingIn && m_LeftLogin)
            {
                if (m_BackSince < 0f) m_BackSince = now;
                else if (now - m_BackSince > 1.5f) m_LoggingIn = false;
            }
            BlockGameUi(Visible);
            if (Visible && m_Saves == null) m_Saves = Saves.List();
            if (!Visible) m_Saves = null;
        }

        private void OnApplicationQuit() { SaveFile.WritePending(); }

        /// <summary>Blocks clicks to the game's login dialog under the menu.</summary>
        private void BlockGameUi(bool block)
        {
            if (block && m_DisabledUi.Count == 0)
            {
                foreach (UICamera c in Controls.UiCameras())
                    if (c != null && c.enabled) { c.enabled = false; m_DisabledUi.Add(c); }
            }
            else if (!block && m_DisabledUi.Count > 0)
            {
                foreach (Behaviour b in m_DisabledUi) if (b != null) b.enabled = true;
                m_DisabledUi.Clear();
            }
        }

        /// <summary>Logs in with the chosen account (the game's own login, answered locally).</summary>
        private void Play(Saves.Info save)
        {
            if (!CanOpen(save)) return;
            save = Saves.Reread(save);
            if (save.Unreadable) { Block(save, "account.txt", SaveFile.State.Locked); return; }
            m_Accepted.Clear();
            m_Screen = Screen.List;
            Saves.Select(save);
            UILoginDialogViewModel login = FindObjectOfType<UILoginDialogViewModel>();
            if (login == null) return;
            m_LoggingIn = true;
            m_LoginRequestedAt = Time.realtimeSinceStartup;
            m_LeftLogin = false;
            m_BackSince = -1f;
            BlockGameUi(false);
            login.LoginToGame();
        }

        /// <summary>
        /// Checks the account's files before anything is loaded or written. A locked file: not opened (michel, 2026-12-23: the
        /// game went on without it, then saved over it). A damaged one: the player chooses first.
        /// </summary>
        private bool CanOpen(Saves.Info save)
        {
            string locked = SaveFile.FirstLocked(Saves.FilesOf(save));
            if (locked != null) { Block(save, locked, SaveFile.State.Locked); return false; }
            List<SaveFile.Spec> files = Saves.SpecsOf(save);
            string path = null;
            try
            {
                foreach (SaveFile.Spec f in files) { path = f.Path; SaveFile.Recover(path); }
                foreach (SaveFile.Spec f in files)
                {
                    SaveFile.State state = SaveFile.Inspect(f);
                    if (state == SaveFile.State.Ok || state != SaveFile.State.Locked && m_Accepted.Contains(f.Path)) continue;
                    Block(save, f.Path, state);
                    return false;
                }
                // Read now, all together: the login uses what was read here, a file locked meanwhile changes nothing.
                foreach (SaveFile.Spec f in files) { path = f.Path; SaveFile.Open(f); }
                return true;
            }
            catch (SaveLockedException) { Block(save, path, SaveFile.State.Locked); return false; }
        }

        private void Block(Saves.Info save, string path, SaveFile.State state)
        {
            m_Blocked = save;
            m_ProblemFile = path;
            m_Problem = state;
            m_Screen = Screen.Problem;
            Debug.LogWarning("[HexRevival] [Saves] account " + save.Name + " not opened: " + System.IO.Path.GetFileName(path) + " " + state);
        }

        /// <summary>Why the account was not opened: try again (locked), or go on with the backup or what is left (damaged).</summary>
        private void DrawProblem(Rect area)
        {
            float S = GameSkin.Scale;
            if (m_Blocked == null) { m_Screen = Screen.List; return; }
            string file = System.IO.Path.GetFileName(m_ProblemFile);
            bool locked = m_Problem == SaveFile.State.Locked, backup = m_Problem == SaveFile.State.Restorable;
            string text = locked ? Loc.Get("save_locked", file)
                : backup ? Loc.Get("save_restorable", file, SaveFile.BackupDate(m_ProblemFile).ToString("g", System.Globalization.CultureInfo.CurrentCulture))
                : Loc.Get("save_damaged", file);
            GameSkin.Label(new Rect(area.x, area.y + 20 * S, area.width, 40 * S), m_Blocked.Name, GameSkin.Style("title", 20, GameSkin.Gold, TextAnchor.UpperCenter));
            GameSkin.Label(new Rect(area.x, area.y + 70 * S, area.width, 200 * S), text, GameSkin.Style("body", 18, GameSkin.Text, TextAnchor.UpperCenter, true));
            GameSkin.Label(new Rect(area.x, area.y + 290 * S, area.width, 100 * S), Loc.Get(locked ? "save_untouched" : "save_kept"),
                GameSkin.Style("body", 14, GameSkin.Muted, TextAnchor.UpperCenter, true));
            float by = area.yMax - 56 * S;
            if (GameSkin.RedButton(new Rect(area.x, by, 180 * S, 52 * S), Loc.Get("back")))
            {
                m_Blocked = null;
                m_Accepted.Clear();
                m_Saves = Saves.List();
                m_Screen = Screen.List;
                return;
            }
            Rect go = new Rect(area.xMax - 320 * S, by, 320 * S, 52 * S);
            if (GameSkin.GreenButton(go, Loc.Get(locked ? "save_retry" : backup ? "save_restore" : "save_continue")))
            {
                if (!locked) m_Accepted.Add(m_ProblemFile);
                Play(m_Blocked);
            }
        }

        private void OnGUI()
        {
            if (!Visible || m_Saves == null) return;
            float S = GameSkin.Scale;
            GUI.depth = -1000;
            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, UnityEngine.Screen.width, UnityEngine.Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // The new account form of a progression account is taller (gold prices, crafting, starting gold).
            float fullH = m_Screen == Screen.Create && !m_Unlock ? 780f : 640f;
            float w = Mathf.Min(720f * S, UnityEngine.Screen.width - 24f), h = Mathf.Min(fullH * S, UnityEngine.Screen.height - 24f);
            Rect win = new Rect((UnityEngine.Screen.width - w) / 2f, (UnityEngine.Screen.height - h) / 2f + 10f * S, w, h);
            if (!GameSkin.Sprite(win, "A_Frames", "Frame_With_Header_Hard_Corner"))
                GUI.DrawTexture(win, GameSkin.Solid(new Color(0.06f, 0.07f, 0.1f, 0.97f)));
            Rect title = new Rect(win.center.x - 240 * S, win.y - 22 * S, 480 * S, 64 * S);
            GameSkin.Sprite(title, "A_Frames", "Frame_Title_Bar");
            string key = m_Screen == Screen.List ? "play_title" : m_Screen == Screen.Create ? "new_account_title" : m_Screen == Screen.Delete ? "delete_account_title" : m_Screen == Screen.Problem ? "save_problem_title" : "online_mode";
            GameSkin.Label(title, Loc.Get(key), GameSkin.Style("title", 28, GameSkin.Gold, TextAnchor.MiddleCenter));

            Rect inner = new Rect(win.x + 40 * S, win.y + 64 * S, win.width - 80 * S, win.height - 100 * S);
            switch (m_Screen)
            {
                case Screen.List:
                {
                    // Exit Game: the options menu's red button (99_Button_ExitGame, Generic_Button_Decorated_Red_*), smaller.
                    float bh = 52 * S;
                    DrawList(new Rect(inner.x, inner.y, inner.width, inner.height - bh - 14 * S));
                    if (GameSkin.RedButton(new Rect(inner.center.x - 120 * S, inner.yMax - bh, 240 * S, bh), Loc.Get("exit_game"))) Application.Quit();
                    break;
                }
                case Screen.Create: DrawCreate(inner); break;
                case Screen.Delete: DrawDelete(inner); break;
                case Screen.Problem: DrawProblem(inner); break;
                default: DrawOnline(inner); break;
            }
        }

        private void DrawList(Rect area)
        {
            float S = GameSkin.Scale;
            float rowH = 64 * S, gap = 4 * S, newH = 54 * S, headH = 34 * S;
            // Online first, then the offline accounts.
            float offlineTop = headH + rowH + 14 * S;
            float contentH = offlineTop + headH + newH + gap + m_Saves.Count * (rowH + gap);
            bool needBar = contentH > area.height;
            Rect view = new Rect(0, 0, area.width - (needBar ? 20 * S : 0), contentH);
            m_Scroll = GUI.BeginScrollView(area, m_Scroll, view, false, false, GUIStyle.none, needBar ? GameSkin.ScrollBar : GUIStyle.none);

            GameSkin.Label(new Rect(0, 0, view.width, headH), Loc.Get("section_online"), GameSkin.Style("title", 19, GameSkin.Gold));
            // The online profile opens the online lobby (its own account, see Saves.Online); the first time, its form.
            OnlineProfile op = OnlineProfile.Current;
            if (GameSkin.Row(new Rect(0, headH, view.width, rowH), op.Name.Length > 0 ? Loc.Get("online_profile", op.Name) : Loc.Get("online_no_profile"), Loc.Get("online_where"), false))
            {
                if (op.Name.Length > 0) Play(Saves.Online);
                else EditProfile();
            }

            float y = offlineTop;
            GameSkin.Label(new Rect(0, y, view.width, headH), Loc.Get("section_offline"), GameSkin.Style("title", 19, GameSkin.Gold));
            y += headH;
            Rect nr = new Rect(0, y, view.width, newH);
            bool over = nr.Contains(Event.current.mousePosition);
            GameSkin.Sprite(nr, "A_Buttons", over ? "Button_Bar_Main_hover" : "Button_Bar_Main_Mid");
            GameSkin.Sprite(new Rect(nr.x + 16 * S, nr.y + (newH - 34 * S) / 2f, 34 * S, 34 * S), "A_Buttons", over ? "Button_Add_Hover" : "Button_Add_Base", 1f, false);
            GameSkin.Label(new Rect(nr.x + 62 * S, nr.y, nr.width - 70 * S, newH), Loc.Get("new_account"), GameSkin.Style("title", 18, over ? Color.white : GameSkin.Gold));
            if (GUI.Button(nr, GUIContent.none, GUIStyle.none))
            {
                ResetCreate();
            }
            y += newH + gap;

            for (int i = 0; i < m_Saves.Count; i++)
            {
                Saves.Info s = m_Saves[i];
                Rect r = new Rect(0, y + i * (rowH + gap), view.width, rowH);
                string detail = Loc.Get("last_played", s.LastPlayed.ToString("g", System.Globalization.CultureInfo.CurrentCulture));
                // Delete, at the row's right end (user 2026-11-17). Drawn over the row, whose button takes the click (it
                // comes first): a click there is the Delete button's.
                // The game's bin icon (the deck editor's Delete Deck, user 2026-11-17: smaller than a labelled button); the
                // labelled red button if the atlas is not loaded.
                float dw = 38 * S, dh = 38 * S;
                Rect dr = new Rect(r.xMax - dw - 14 * S, r.y + (r.height - dh) / 2f, dw, dh);
                bool onDelete = dr.Contains(Event.current.mousePosition);
                bool clicked = GameSkin.Row(r, s.Name, detail, false, null, dw + 24 * S);
                bool down = onDelete && Input.GetMouseButton(0);
                if (!GameSkin.Sprite(dr, "A_Icons", down ? "Icon_DeleteDeck_Click" : onDelete ? "Icon_DeleteDeck_Hover" : "Icon_DeleteDeck", 1f, false))
                {
                    dw = 120 * S;
                    dr = new Rect(r.xMax - dw - 12 * S, dr.y, dw, dh);
                    onDelete = dr.Contains(Event.current.mousePosition);
                    GameSkin.RedButton(dr, Loc.Get("delete_account"), 16);
                }
                if (clicked && onDelete) { m_ToDelete = s; m_Screen = Screen.Delete; }
                else if (clicked) Play(s);
            }
            GUI.EndScrollView();
            if (m_Saves.Count == 0)
                GUI.Label(new Rect(area.x, area.y + y + 10 * S, area.width, 40 * S), Loc.Get("no_account"), GameSkin.Style("body", 15, GameSkin.Muted, TextAnchor.MiddleCenter));
        }

        /// <summary>The online profile, the first time (no name yet): saved, then the online account logs in.</summary>
        private void DrawOnline(Rect area)
        {
            float S = GameSkin.Scale;
            m_Profile.Draw(area);
            float by = area.yMax - 56 * S;
            if (GameSkin.RedButton(new Rect(area.x, by, 180 * S, 52 * S), Loc.Get("back"))) m_Screen = Screen.List;
            if ((GameSkin.GreenButton(new Rect(area.xMax - 260 * S, by, 260 * S, 52 * S), Loc.Get("online_join")) || ProfileForm.SubmitPressed()) && m_Profile.Save())
            {
                Play(Saves.Online);
            }
        }

        /// <summary>Asks before deleting an account: Cancel, or Delete (the folder goes to HexRevivalSaves\_deleted).</summary>
        private void DrawDelete(Rect area)
        {
            float S = GameSkin.Scale;
            if (m_ToDelete == null) { m_Screen = Screen.List; return; }
            GameSkin.Label(new Rect(area.x, area.y + 40 * S, area.width, 160 * S), Loc.Get("delete_account_confirm", m_ToDelete.Name),
                GameSkin.Style("body", 18, GameSkin.Text, TextAnchor.UpperCenter, true));
            GameSkin.Label(new Rect(area.x, area.y + 210 * S, area.width, 120 * S), Loc.Get("delete_account_where"),
                GameSkin.Style("body", 14, GameSkin.Muted, TextAnchor.UpperCenter, true));
            float by = area.yMax - 56 * S;
            if (GameSkin.GoldButton(new Rect(area.x, by, 200 * S, 52 * S), Loc.Get("cancel"))) { m_ToDelete = null; m_Screen = Screen.List; return; }
            if (GameSkin.RedButton(new Rect(area.xMax - 240 * S, by, 240 * S, 52 * S), Loc.Get("delete_account_do")))
            {
                try { Saves.Delete(m_ToDelete); }
                catch (System.Exception e) { Debug.LogError("[HexRevival] [Saves] delete " + m_ToDelete.Name + ": " + e); }
                m_ToDelete = null;
                m_Saves = Saves.List();
                m_Screen = Screen.List;
            }
        }

        /// <summary>The profile screen, filled with the saved profile.</summary>
        private void EditProfile()
        {
            m_Profile.Load();
            m_Screen = Screen.Online;
        }

        private void DrawCreate(Rect area)
        {
            float S = GameSkin.Scale;
            // The form scrolls (mouse wheel, a bar when needed): with the price fields it no longer fits every window (Criesener, 2026-11-01).
            float by = area.yMax - 56 * S;
            Rect body = new Rect(area.x, area.y, area.width, by - 12 * S - area.y);
            bool needBar = m_CreateHeight > body.height;
            Rect view = new Rect(0, 0, body.width - (needBar ? 20 * S : 0), Mathf.Max(m_CreateHeight, body.height));
            m_CreateScroll = GUI.BeginScrollView(body, m_CreateScroll, view, false, false, GUIStyle.none, needBar ? GameSkin.ScrollBar : GUIStyle.none);
            float w = view.width, y = 6 * S;
            GameSkin.Label(new Rect(0, y, w, 30 * S), Loc.Get("account_name"), GameSkin.Style("title", 19, GameSkin.Gold));
            if (!string.IsNullOrEmpty(m_Error))
                GUI.Label(new Rect(0, y, w, 30 * S), Loc.Get(m_Error), GameSkin.Style("body", 15, new Color(1f, 0.55f, 0.45f), TextAnchor.MiddleRight));
            y += 36 * S;
            Rect field = new Rect(0, y, w, 40 * S);
            GameSkin.Sprite(field, "A_Frames", "Frame_Inner");
            GUI.DrawTexture(new Rect(field.x + 2, field.y + 2, field.width - 4, field.height - 4), GameSkin.Solid(new Color(0, 0, 0, 0.45f)));
            GUI.SetNextControlName("hexrevival_account_name");
            m_Name = GUI.TextField(field, m_Name ?? "", 32, GameSkin.Field);
            if (GUI.GetNameOfFocusedControl() == "") GUI.FocusControl("hexrevival_account_name");
            y += 60 * S;

            m_Unlock = Checkbox(new Rect(0, y, w, 66 * S), m_Unlock, Loc.Get("opt_unlock"), Loc.Get("opt_unlock_desc"));
            y += 80 * S;
            m_Tutorial = Checkbox(new Rect(0, y, w, 86 * S), m_Tutorial, Loc.Get("opt_tutorial"), Loc.Get("opt_tutorial_desc"));
            y += 94 * S;
            m_AllGems = Checkbox(new Rect(0, y, w, 66 * S), m_AllGems, Loc.Get("opt_allgems"), Loc.Get("opt_allgems_desc"));
            y += 78 * S;
            // Progression accounts only (an "unlock everything" account has its gold and gold prices, and no crafting).
            if (!m_Unlock)
            {
                // A longer text than the other options' (it names the three currencies): more room.
                m_GoldPrices = Checkbox(new Rect(0, y, w, 90 * S), m_GoldPrices, Loc.Get("opt_goldprices"), Loc.Get("opt_goldprices_desc", Factor(m_GoldPerPlatinum) > 0 ? Factor(m_GoldPerPlatinum) : Store.DefaultGoldPerPlatinum));
                y += 102 * S;
                m_Crafting = Checkbox(new Rect(0, y, w, 66 * S), m_Crafting, Loc.Get("opt_crafting"), Loc.Get("opt_crafting_desc"));
                y += 78 * S;
                m_ExtraStore = Checkbox(new Rect(0, y, w, 66 * S), m_ExtraStore, Loc.Get("opt_extrastore"), Loc.Get("opt_extrastore_desc"));
                y += 78 * S;
                m_CheapPacks = Checkbox(new Rect(0, y, w, 66 * S), m_CheapPacks, Loc.Get("opt_cheappacks"), Loc.Get("opt_cheappacks_desc"));
                y += 78 * S;
                float half = (w - 20 * S) / 2f;
                m_StartGold = NumberField(new Rect(0, y, half, 70 * S), Loc.Get("start_gold"), m_StartGold, "hexrevival_start_gold");
                m_StartPlatinum = NumberField(new Rect(half + 20 * S, y, half, 70 * S), Loc.Get("start_platinum"), m_StartPlatinum, "hexrevival_start_platinum");
                y += 76 * S;
                // The prices (Criesener, 2026-11-01): what a platinum, a Siege Sack and a Cosmic Coin are worth in gold (only
                // with prices in gold, user 2026-11-17), and the divisor of every gold price.
                if (m_GoldPrices)
                {
                    m_GoldPerPlatinum = NumberField(new Rect(0, y, half, 70 * S), Loc.Get("opt_goldperplat"), m_GoldPerPlatinum, "hexrevival_gold_per_plat");
                    m_GoldPerSack = NumberField(new Rect(half + 20 * S, y, half, 70 * S), Loc.Get("opt_goldpersack"), m_GoldPerSack, "hexrevival_gold_per_sack");
                    y += 72 * S;
                    m_GoldPerCosmic = NumberField(new Rect(0, y, half, 70 * S), Loc.Get("opt_goldpercosmic"), m_GoldPerCosmic, "hexrevival_gold_per_cosmic");
                }
                m_GoldDivisor = NumberField(new Rect(m_GoldPrices ? half + 20 * S : 0, y, half, 70 * S), Loc.Get("opt_golddivisor"), m_GoldDivisor, "hexrevival_gold_divisor");
                y += 72 * S;
                // What these settings mean, live: a booster and a Common chest spin.
                GUI.Label(new Rect(0, y, w, 24 * S), Store.PriceExample(m_GoldPrices, Factor(m_GoldPerPlatinum), Factor(m_GoldDivisor)), GameSkin.Style("body", 14, GameSkin.Gold));
                y += 26 * S;
                GUI.Label(new Rect(0, y, w, 48 * S), (m_GoldPrices ? Loc.Get("opt_goldperplat_desc") + " " : "") + Loc.Get("opt_golddivisor_desc"), GameSkin.Style("body", 13, GameSkin.Muted, TextAnchor.UpperLeft, true));
                y += 52 * S;
                if (m_GoldPrices)
                {
                    GUI.Label(new Rect(0, y, w, 48 * S), Loc.Get("opt_goldperprize_desc"), GameSkin.Style("body", 13, GameSkin.Muted, TextAnchor.UpperLeft, true));
                    y += 52 * S;
                }
            }
            m_CreateHeight = y;
            GUI.EndScrollView();

            if (GameSkin.RedButton(new Rect(area.x, by, 180 * S, 52 * S), Loc.Get("cancel"))) m_Screen = Screen.List;
            bool submit = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            if (GameSkin.GreenButton(new Rect(area.xMax - 220 * S, by, 220 * S, 52 * S), Loc.Get("create")) || submit)
            {
                string name = (m_Name ?? "").Trim();
                m_Error = Saves.CheckName(name);
                if (m_Error == null) Play(Saves.Create(name, m_Unlock, m_Tutorial, m_GoldPrices, Amount(m_StartGold), Amount(m_StartPlatinum), m_AllGems, m_Crafting,
                    Factor(m_GoldPerPlatinum), Factor(m_GoldDivisor), m_ExtraStore, m_CheapPacks, Factor(m_GoldPerSack), Factor(m_GoldPerCosmic)));
            }
        }

        /// <summary>A typed factor: at least 1 (an empty or zero field: 0, the default).</summary>
        private static int Factor(string text)
        {
            long v = Amount(text);
            return v <= 0 ? 0 : v > 1000000 ? 1000000 : (int)v;
        }

        /// <summary>A labeled field that only takes digits; returns the new text.</summary>
        private static string NumberField(Rect r, string title, string value, string control)
        {
            float S = GameSkin.Scale;
            GameSkin.Label(new Rect(r.x, r.y, r.width, 28 * S), title, GameSkin.Style("title", 17, GameSkin.Gold));
            Rect field = new Rect(r.x, r.y + 30 * S, r.width, 38 * S);
            GameSkin.Sprite(field, "A_Frames", "Frame_Inner");
            GUI.DrawTexture(new Rect(field.x + 2, field.y + 2, field.width - 4, field.height - 4), GameSkin.Solid(new Color(0, 0, 0, 0.45f)));
            GUI.SetNextControlName(control);
            string text = GUI.TextField(field, value ?? "", 9, GameSkin.Field);
            System.Text.StringBuilder digits = new System.Text.StringBuilder();
            foreach (char c in text) if (c >= '0' && c <= '9') digits.Append(c);
            return digits.ToString();
        }

        private static long Amount(string text)
        {
            long v;
            return long.TryParse(text, out v) ? v : 0;
        }

        /// <summary>Check box with a title and a one-line description; returns the new value.</summary>
        private static bool Checkbox(Rect r, bool value, string title, string desc)
        {
            float S = GameSkin.Scale;
            bool hover = r.Contains(Event.current.mousePosition);
            Rect box = new Rect(r.x, r.y + 4 * S, 30 * S, 30 * S);
            GameSkin.Sprite(box, "A_Frames", "Frame_Inner");
            GUI.DrawTexture(new Rect(box.x + 2, box.y + 2, box.width - 4, box.height - 4), GameSkin.Solid(new Color(0, 0, 0, 0.5f)));
            if (value) GUI.DrawTexture(new Rect(box.x + 7 * S, box.y + 7 * S, box.width - 14 * S, box.height - 14 * S), GameSkin.Solid(GameSkin.Gold));
            GameSkin.Label(new Rect(box.xMax + 14 * S, r.y, r.width - box.width - 14 * S, 36 * S), title, GameSkin.Style("title", 18, hover ? Color.white : GameSkin.Gold));
            GUI.Label(new Rect(box.xMax + 14 * S, r.y + 34 * S, r.width - box.width - 14 * S, r.height - 34 * S), desc, GameSkin.Style("body", 14, GameSkin.Muted, TextAnchor.UpperLeft, true));
            return GUI.Button(r, GUIContent.none, GUIStyle.none) ? !value : value;
        }
    }
}
