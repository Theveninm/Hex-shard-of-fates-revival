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
        public SaveLockedException(string path, string why) : base(path + " cannot be opened: " + why) { }
    }

    /// <summary>
    /// The account's text files (one record per line), never lost to a failed read (RomoSJR, 2026-12-23: campaigns gone at
    /// login). A file that could not be read used to count as empty, and the next save wrote over it. Now they are all read
    /// before the login (AccountMenu, Saves.SpecsOf), and:
    /// - locked (another program holds it): the account is not opened, the player is told (michel, 2026-12-23: never play on
    ///   from older data);
    /// - damaged: the player is asked first. The last version read whole, kept as "name.bak", fills in for what cannot be
    ///   read, and the damaged file is renamed "name.damaged-date" before a new one takes its place;
    /// - a new version is written to "name.tmp" first, so a crash while saving leaves a whole file;
    /// - a save refused while playing is kept as "name.pending", and tried again (Tick, at exit, when the account is opened).
    /// </summary>
    public static class SaveFile
    {
        /// <summary>Restorable: damaged or missing, with a usable backup. Damaged: without one.</summary>
        public enum State { Ok, Locked, Restorable, Damaged }

        /// <summary>How a file is read.</summary>
        public class Spec
        {
            public string Path;
            /// <summary>Whether a line can be read.</summary>
            public Func<string, bool> Valid;
            /// <summary>
            /// Damaged: the lines that can be read, then the backup's (the reader keeps the first of two records with the same
            /// id). Otherwise the backup alone: its lines go together, or a record missing from the newer file may be gone on purpose.
            /// </summary>
            public bool Merge;
            /// <summary>Older versions wrote it without any text when it held nothing: that alone is not damage.</summary>
            public bool MayBeEmpty;
        }

        private const int Tries = 5, WaitMs = 50;   // a file held for a moment by another program (antivirus, cloud backup)
        private const string EmptyMark = "# empty";   // written when there is no record: a file without any text is a damaged one
        private const string EndMark = "# end";       // last line of a .pending file: it was written whole

        /// <summary>The files opened since the login, as last read or written.</summary>
        private static readonly Dictionary<string, List<string>> s_Lines = new Dictionary<string, List<string>>();
        private static readonly HashSet<string> s_Damaged = new HashSet<string>();
        private static readonly HashSet<string> s_NotLoaded = new HashSet<string>();   // locked when it was to be loaded
        // Saves that were refused (locked file), with the text to write.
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
                // The account's folder was removed in the meantime: nothing to save any more.
                if (!Directory.Exists(Path.GetDirectoryName(p.Key))) { s_Pending.Remove(p.Key); continue; }
                try { Replace(p.Key, p.Value, 1); Saved(p.Key); Log(p.Key + " saved after all"); }
                catch (Exception e) { Log(p.Key + " still cannot be saved: " + e.Message); }
            }
            s_LastRetry = Environment.TickCount;
        }

        /// <summary>Forgets what is known of a folder's files (account deleted, simulation started again).</summary>
        public static void Forget(string dir)
        {
            foreach (string path in new List<string>(s_Lines.Keys)) if (Path.GetDirectoryName(path) == dir) s_Lines.Remove(path);
            foreach (string path in new List<string>(s_Pending.Keys)) if (Path.GetDirectoryName(path) == dir) s_Pending.Remove(path);
            s_Damaged.RemoveWhere(path => Path.GetDirectoryName(path) == dir);
            s_NotLoaded.RemoveWhere(path => Path.GetDirectoryName(path) == dir);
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

        /// <summary>Whether there is something to read: the file, or what is left of it.</summary>
        public static bool Exists(string path)
        {
            return s_Lines.ContainsKey(path) ? s_Lines[path].Count > 0 || File.Exists(path)
                : File.Exists(path) || File.Exists(path + ".bak") || File.Exists(path + ".tmp") || File.Exists(path + ".pending");
        }

        /// <summary>
        /// Puts a save that could not take its place (refused, or the game stopped at the last step) there: it is newer than
        /// the file. Throws SaveLockedException if it still cannot.
        /// </summary>
        public static void Recover(string path)
        {
            string tmp = path + ".tmp", pending = path + ".pending", text = null;
            try
            {
                // Stopped between the two last steps of Replace: the new version is whole, only its name is missing.
                if (!File.Exists(path) && File.Exists(tmp)) Retry(() => File.Move(tmp, path));
                if (!s_Pending.TryGetValue(path, out text) && File.Exists(pending))
                {
                    string kept = null;
                    Retry(() => { kept = File.ReadAllText(pending); });
                    bool newer = !File.Exists(path) || File.GetLastWriteTimeUtc(pending) >= File.GetLastWriteTimeUtc(path);
                    if (newer && kept.EndsWith("\n" + EndMark + "\n")) text = kept.Substring(0, kept.Length - EndMark.Length - 1);
                }
                if (text == null) return;
                Replace(path, text, Tries);
                Saved(path);
                Log(path + ": the last save, refused at the time, is in place");
            }
            catch (Exception e) { throw new SaveLockedException(path, e.Message); }
        }

        /// <summary>What Open would find, changing nothing.</summary>
        public static State Inspect(Spec spec)
        {
            List<string> lines, old;
            try { return Read(spec, out lines, out old); }
            catch (SaveLockedException) { return State.Locked; }
        }

        /// <summary>When the version kept in the backup was saved.</summary>
        public static DateTime BackupDate(string path) { return File.GetLastWriteTime(path + ".bak"); }

        /// <summary>
        /// Reads the file from the disk; Lines gives what was read. When it is damaged or missing, its backup is used (see
        /// Spec.Merge). Throws SaveLockedException if the file is locked: it is then not written either until it is opened.
        /// </summary>
        public static State Open(Spec spec)
        {
            string path = spec.Path;
            s_Lines.Remove(path);
            s_Damaged.Remove(path);
            s_NotLoaded.Add(path);
            Recover(path);
            List<string> lines, old;
            State state = Read(spec, out lines, out old);
            if (state == State.Ok)
            {
                if (lines.Count > 0)
                    try { File.Copy(path, path + ".bak", true); } catch (Exception e) { Log("backup of " + path + ": " + e.Message); }
            }
            else
            {
                if (File.Exists(path)) s_Damaged.Add(path);
                Log(path + (File.Exists(path) ? " is damaged" : " is missing") + (state == State.Restorable ? ": its backup is used" : ", without a usable backup"));
                if (spec.Merge) lines.AddRange(old);
                else if (old.Count > 0) lines = old;
            }
            s_Lines[path] = lines;
            s_NotLoaded.Remove(path);
            return state;
        }

        /// <summary>The file's readable lines, as last read or written (Open is called if it was not yet).</summary>
        public static List<string> Lines(Spec spec)
        {
            if (!s_Lines.ContainsKey(spec.Path)) Open(spec);
            return new List<string>(s_Lines[spec.Path]);
        }

        public static void WriteLines(string path, List<string> lines)
        {
            Write(path, lines.Count == 0 ? "" : string.Join("\n", lines.ToArray()) + "\n");
        }

        /// <summary>Replaces the file. If that cannot be done safely, tells the player, keeps the text to try again (Tick, Recover) and throws, leaving the file as it was.</summary>
        public static void Write(string path, string text)
        {
            if (s_NotLoaded.Contains(path)) throw new SaveLockedException(path, "not loaded, so not saved either");
            s_Lines[path] = Records(text.Split('\n'));
            if (text.Length == 0) text = EmptyMark + "\n";
            try
            {
                Replace(path, text, Tries);
                Saved(path);
            }
            catch (Exception)
            {
                Notices.Show(Loc.Get("save_failed", Path.GetFileName(path)));
                s_Pending[path] = text;
                s_LastRetry = Environment.TickCount;
                // On the disk too, in case the file is still locked when the game exits.
                try { WriteText(path + ".pending", text + EndMark + "\n"); } catch (Exception e) { Log(path + ".pending: " + e.Message); }
                throw;
            }
        }

        private static void Saved(string path)
        {
            s_Pending.Remove(path);
            try { if (File.Exists(path + ".pending")) File.Delete(path + ".pending"); } catch (Exception e) { Log(path + ".pending: " + e.Message); }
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
            Retry(() => WriteText(tmp, text), tries);
            Retry(() => { if (File.Exists(path)) File.Delete(path); }, tries);
            Retry(() => File.Move(tmp, path), tries);
        }

        private static void WriteText(string path, string text)
        {
            byte[] data = new UTF8Encoding(false).GetBytes(text);
            using (FileStream f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                f.Write(data, 0, data.Length);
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

        /// <summary>lines: what can be read of the file. old: the same of its backup, read only if the file is not whole.</summary>
        private static State Read(Spec spec, out List<string> lines, out List<string> old)
        {
            string path = spec.Path, bak = path + ".bak";
            lines = new List<string>();
            old = new List<string>();
            bool exists = File.Exists(path), backup = File.Exists(bak);
            if (!exists && !backup) return State.Ok;   // a new save
            if (exists)
            {
                if (ReadOne(spec, path, lines)) return State.Ok;
                if (spec.MayBeEmpty && !backup && new FileInfo(path).Length == 0) return State.Ok;
            }
            if (backup) ReadOne(spec, bak, old);
            return old.Count > 0 ? State.Restorable : State.Damaged;
        }

        /// <summary>Adds the readable lines; true if that is the whole file. Throws SaveLockedException.</summary>
        private static bool ReadOne(Spec spec, string path, List<string> lines)
        {
            string[] all = null;
            try { Retry(() => { all = File.ReadAllLines(path); }); }
            catch (Exception e) { throw new SaveLockedException(path, e.Message); }
            bool whole = true, text = false;
            foreach (string line in all)
            {
                if (line.Trim().Length == 0) continue;
                text = true;
                if (line[0] == '#') continue;
                bool ok;
                try { ok = line.IndexOf('\0') < 0 && spec.Valid(line); } catch { ok = false; }
                if (ok) lines.Add(line);
                else { whole = false; Log(Path.GetFileName(path) + ": unreadable line: " + line); }
            }
            return whole && text;
        }

        private static List<string> Records(string[] lines)
        {
            List<string> res = new List<string>();
            foreach (string line in lines) if (line.Trim().Length > 0 && line[0] != '#') res.Add(line);
            return res;
        }

        private static void Log(string s) { UnityEngine.Debug.LogError("[HexRevival] [Saves] " + s); }
    }
}
