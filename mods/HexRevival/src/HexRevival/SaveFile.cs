using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace HexRevival
{
    /// <summary>
    /// A save file of one record per line that is never lost to a failed read (RomoSJR, 2026-12-23: campaigns gone at
    /// login). A file that could not be read used to count as empty, and the next save wrote over it. Now:
    /// - the last version that was read whole is kept as "name.bak", and fills in for what cannot be read;
    /// - a file that could not be read whole is renamed "name.damaged-date" before a new one takes its place. If it cannot
    ///   be renamed (locked), nothing is written;
    /// - a new version is written to "name.tmp" first, so a crash while saving leaves a whole file.
    /// </summary>
    public static class SaveFile
    {
        public enum Result { Ok, Restored, Damaged }

        private const int Tries = 5, WaitMs = 50;   // a file held for a moment by another program (antivirus, cloud backup)
        private const string EmptyMark = "# empty";   // written when there is no record: a file without any text is a damaged one

        private static readonly HashSet<string> s_Damaged = new HashSet<string>();

        /// <summary>
        /// Gives each line to take, which keeps the record and returns true, or returns false (or throws) if it cannot be
        /// read. When the file is damaged or missing, the lines of its backup are given after its own: take must then
        /// keep the record it already has. Restored: the backup was used. Damaged: something was unreadable and there is no backup.
        /// </summary>
        public static Result Load(string path, Func<string, bool> take)
        {
            s_Damaged.Remove(path);
            string bak = path + ".bak", tmp = path + ".tmp";
            // Stopped between the two last steps of Write: the new version is whole, only its name is missing.
            if (!File.Exists(path) && File.Exists(tmp))
                try { File.Move(tmp, path); } catch (Exception e) { Log("rename " + tmp + ": " + e.Message); }

            bool exists = File.Exists(path), any;
            if (!exists && !File.Exists(bak)) return Result.Ok;   // a new save
            if (exists && Read(path, take, out any))
            {
                if (any)
                    try { File.Copy(path, bak, true); } catch (Exception e) { Log("backup of " + path + ": " + e.Message); }
                return Result.Ok;
            }
            // Without any text and without a backup, there is nothing to bring back (or to keep aside): a new save too.
            if (exists && !File.Exists(bak) && new FileInfo(path).Length == 0) return Result.Ok;
            if (exists) s_Damaged.Add(path);
            if (File.Exists(bak))
            {
                Read(bak, take, out any);
                Log(path + (exists ? " could not be read whole" : " is missing") + ": completed from its backup");
                if (any) return Result.Restored;
            }
            Log(path + " could not be read whole, and has no usable backup");
            return Result.Damaged;
        }

        /// <summary>Replaces the file. Throws, leaving the file as it was, if that cannot be done safely.</summary>
        public static void Write(string path, string text)
        {
            if (text.Length == 0) text = EmptyMark + "\n";
            if (s_Damaged.Contains(path))
            {
                if (File.Exists(path))
                {
                    string aside = path + ".damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Move(path, aside);
                    Log(path + " kept as " + aside);
                }
                s_Damaged.Remove(path);
            }
            string tmp = path + ".tmp";
            byte[] data = new UTF8Encoding(false).GetBytes(text);
            using (FileStream f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                f.Write(data, 0, data.Length);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        /// <summary>True if the whole file was read. any: at least one record was kept.</summary>
        private static bool Read(string path, Func<string, bool> take, out bool any)
        {
            any = false;
            string[] lines = null;
            for (int i = 1; lines == null; i++)
            {
                try { lines = File.ReadAllLines(path); }
                catch (Exception e)
                {
                    if (i == Tries) { Log("read " + path + ": " + e.Message); return false; }
                    Thread.Sleep(WaitMs);
                }
            }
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
