using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace HexRevival
{
    /// <summary>A save file another program holds: it is whole, so nothing may be loaded in its place, nor written over it.</summary>
    public class SaveLockedException : IOException
    {
        public readonly string File;
        public SaveLockedException(string path, string why) : base(path + " cannot be opened: " + why) { File = Path.GetFileName(path); }
    }

    /// <summary>
    /// A save file of one record per line that is never lost to a failed read (RomoSJR, 2026-12-23: campaigns gone at
    /// login). A file that could not be read used to count as empty, and the next save wrote over it. Now:
    /// - locked (another program holds it): the account is not opened, the player is told (AccountMenu; michel, 2026-12-23:
    ///   never play on from older data);
    /// - damaged: the player is asked first. The last version read whole, kept as "name.bak", fills in for what cannot be
    ///   read, and the damaged file is renamed "name.damaged-date" before a new one takes its place;
    /// - a new version is written to "name.tmp" first, so a crash while saving leaves a whole file.
    /// </summary>
    public static class SaveFile
    {
        /// <summary>Restorable: damaged or missing, with a usable backup. Damaged: without one.</summary>
        public enum State { Ok, Locked, Restorable, Damaged }

        private const int Tries = 5, WaitMs = 50;   // a file held for a moment by another program (antivirus, cloud backup)
        private const string EmptyMark = "# empty";   // written when there is no record: a file without any text is a damaged one

        private static readonly HashSet<string> s_Damaged = new HashSet<string>();
        private static readonly HashSet<string> s_NotLoaded = new HashSet<string>();   // locked when it was to be loaded

        // Saves that were refused (locked file), with the text to write: tried again by Tick, before the file is loaded, and at exit.
        private static readonly Dictionary<string, string> s_Pending = new Dictionary<string, string>();
        private const int RetryMs = 3000;
        private static int s_LastRetry;

        /// <summary>Every frame (AccountMenu): refused saves are tried again every few seconds.</summary>
        public static void Tick()
        {
            if (s_Pending.Count == 0 || Environment.TickCount - s_LastRetry < RetryMs) return;
            WritePending();
        }

        /// <summary>Tries the refused saves again, now.</summary>
        public static void WritePending()
        {
            foreach (KeyValuePair<string, string> p in new List<KeyValuePair<string, string>>(s_Pending))
            {
                // The account was deleted in the meantime: nothing to save any more.
                if (!Directory.Exists(Path.GetDirectoryName(p.Key))) { s_Pending.Remove(p.Key); continue; }
                try { Replace(p.Key, p.Value, 1); s_Pending.Remove(p.Key); Log(p.Key + " saved after all"); }
                catch (Exception e) { Log(p.Key + " still cannot be saved: " + e.Message); }
            }
            s_LastRetry = Environment.TickCount;
        }

        /// <summary>The first of these files that cannot be opened to read and save, null if all can (a missing file is fine).</summary>
        public static string FirstLocked(IEnumerable<string> paths)
        {
            foreach (string path in paths)
            {
                if (!File.Exists(path)) continue;
                try { Retry(() => { using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { } }); }
                catch (Exception e) { Log(path + " cannot be opened: " + e.Message); return path; }
            }
            return null;
        }

        /// <summary>What Load would find, changing nothing. valid: whether a line can be read.</summary>
        public static State Inspect(string path, Func<string, bool> valid)
        {
            string bak = path + ".bak";
            bool any;
            try
            {
                if (File.Exists(path)) { if (Read(path, valid, out any)) return State.Ok; }
                else if (File.Exists(path + ".tmp") || !File.Exists(bak)) return State.Ok;   // finished by Load, or a new save
                if (!File.Exists(bak)) return State.Damaged;
                Read(bak, valid, out any);
                return any ? State.Restorable : State.Damaged;
            }
            catch (SaveLockedException) { return State.Locked; }
        }

        /// <summary>When the version kept in the backup was saved.</summary>
        public static DateTime BackupDate(string path) { return File.GetLastWriteTime(path + ".bak"); }

        /// <summary>
        /// Gives each line to take, which keeps the record and returns true, or returns false (or throws) if it cannot be
        /// read. When the file is damaged or missing, the lines of its backup are given after its own: take must then
        /// keep the record it already has. Throws SaveLockedException if the file is locked; it is not written until loaded.
        /// </summary>
        public static State Load(string path, Func<string, bool> take)
        {
            s_NotLoaded.Add(path);
            string refused;
            if (s_Pending.TryGetValue(path, out refused))
            {
                // Newer than the file: saved first.
                try { Replace(path, refused, Tries); s_Pending.Remove(path); }
                catch (Exception e) { throw new SaveLockedException(path, e.Message); }
            }
            s_Damaged.Remove(path);
            string bak = path + ".bak", tmp = path + ".tmp";
            // Stopped between the two last steps of Write: the new version is whole, only its name is missing.
            if (!File.Exists(path) && File.Exists(tmp))
            {
                try { Retry(() => File.Move(tmp, path)); }
                catch (Exception e) { throw new SaveLockedException(tmp, e.Message); }
            }

            State state = State.Ok;
            bool exists = File.Exists(path), any;
            if (exists && Read(path, take, out any))
            {
                if (any)
                    try { File.Copy(path, bak, true); } catch (Exception e) { Log("backup of " + path + ": " + e.Message); }
            }
            else if (exists || File.Exists(bak))
            {
                any = false;
                if (File.Exists(bak)) Read(bak, take, out any);
                state = any ? State.Restorable : State.Damaged;
                if (exists) s_Damaged.Add(path);
                Log(path + (exists ? " is damaged" : " is missing") + (any ? ": completed from its backup" : ", without a usable backup"));
            }
            s_NotLoaded.Remove(path);
            return state;
        }

        /// <summary>Replaces the file. If that cannot be done safely, tells the player, keeps the text to try again (Tick) and throws, leaving the file as it was.</summary>
        public static void Write(string path, string text)
        {
            if (s_NotLoaded.Contains(path)) throw new SaveLockedException(path, "not loaded, so not saved either");
            if (text.Length == 0) text = EmptyMark + "\n";
            try
            {
                Replace(path, text, Tries);
                s_Pending.Remove(path);
            }
            catch (Exception)
            {
                Notices.Show(Loc.Get("save_failed", Path.GetFileName(path)));
                s_Pending[path] = text;
                s_LastRetry = Environment.TickCount;
                throw;
            }
        }

        private static void Replace(string path, string text, int tries)
        {
            if (s_Damaged.Contains(path))
            {
                if (File.Exists(path))
                {
                    string aside = path + ".damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    Retry(() => File.Move(path, aside), tries);
                    Log(path + " kept as " + aside);
                }
                s_Damaged.Remove(path);
            }
            string tmp = path + ".tmp";
            byte[] data = new UTF8Encoding(false).GetBytes(text);
            Retry(() =>
            {
                using (FileStream f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                    f.Write(data, 0, data.Length);
            }, tries);
            Retry(() => { if (File.Exists(path)) File.Delete(path); }, tries);
            Retry(() => File.Move(tmp, path), tries);
        }

        private static void Retry(Action action, int tries = Tries)
        {
            for (int i = 1; ; i++)
            {
                try { action(); return; }
                catch (Exception) { if (i >= tries) throw; }
                Thread.Sleep(WaitMs);
            }
        }

        /// <summary>True if the whole file was read. any: at least one record was kept. Throws SaveLockedException.</summary>
        private static bool Read(string path, Func<string, bool> take, out bool any)
        {
            any = false;
            string[] lines = null;
            try { Retry(() => { lines = File.ReadAllLines(path); }); }
            catch (Exception e) { throw new SaveLockedException(path, e.Message); }
            bool whole = true, text = false;
            foreach (string line in lines)
            {
                if (line.Trim().Length == 0) continue;
                text = true;
                if (line[0] == '#') continue;
                bool ok;
                try { ok = take(line); } catch { ok = false; }
                if (ok) any = true;
                else { whole = false; Log(Path.GetFileName(path) + ": unreadable line: " + line); }
            }
            return whole && text;
        }

        private static void Log(string s) { UnityEngine.Debug.LogError("[HexRevival] [Saves] " + s); }
    }
}
