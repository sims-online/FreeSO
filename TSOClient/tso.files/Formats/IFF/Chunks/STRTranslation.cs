using System;
using System.Collections.Generic;
using System.IO;

namespace FSO.Files.Formats.IFF.Chunks
{
    /// <summary>
    /// sims-online: client-side translation of game object strings (pie menu interactions, action names,
    /// dialog/event messages). TSO only shipped English, so the English text is looked up in a dictionary
    /// file and replaced as the chunk is loaded. Only display strings are touched: TTAs, CTSS (catalog name and
    /// description), and STR# 301
    /// (dialog strings) and 302 (action names); other STR# chunks may be used by object logic.
    /// </summary>
    public static class STRTranslation
    {
        public static bool Active => Table != null;
        private static Dictionary<string, string> Table;

        /// <summary>
        /// Loads a dictionary: one entry per line, "english\ttranslation", with \n for line breaks.
        /// Lines starting with # are comments.
        /// </summary>
        public static void Load(string path)
        {
            if (!File.Exists(path)) return;
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in File.ReadAllLines(path))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var tab = line.IndexOf('\t');
                if (tab <= 0 || tab == line.Length - 1) continue;
                table[Unescape(line.Substring(0, tab))] = Unescape(line.Substring(tab + 1));
            }
            Table = table;
        }

        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') == -1) return s;
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    var n = s[++i];
                    sb.Append(n == 'n' ? "\r\n" : n == 't' ? "\t" : n.ToString());
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static string Normalize(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

        /// <summary>
        /// sims-online: translates one display string read outside the chunk hook. Wall and floor catalog text
        /// (build.iff and the walls/floors archives) sits in STR# chunks next to prices that are parsed as
        /// numbers, so those chunks aren't translated whole; the providers translate names and descriptions.
        /// </summary>
        public static string Translate(string s)
        {
            if (Table == null || s == null) return s;
            if (!Table.TryGetValue(Normalize(s), out var tr)) return s;
            if (s.IndexOf("\r\n", StringComparison.Ordinal) == -1)
            {
                if (s.IndexOf('\n') != -1) tr = tr.Replace("\r\n", "\n");
                else if (s.IndexOf('\r') != -1) tr = tr.Replace("\r\n", "\r");
            }
            return tr;
        }

        public static void Apply(STR chunk)
        {
            if (!(chunk is TTAs || chunk is CTSS || (chunk.GetType() == typeof(STR) && (chunk.ChunkID == 301 || chunk.ChunkID == 302)))) return;
            var set = chunk.LanguageSets[0];
            if (set?.Strings == null) return;
            foreach (var item in set.Strings)
            {
                if (item?.Value == null) continue;
                if (Table.TryGetValue(Normalize(item.Value), out var tr))
                {
                    // keep the line break style the original string used
                    var v = item.Value;
                    if (v.IndexOf("\r\n", StringComparison.Ordinal) == -1)
                    {
                        if (v.IndexOf('\n') != -1) tr = tr.Replace("\r\n", "\n");
                        else if (v.IndexOf('\r') != -1) tr = tr.Replace("\r\n", "\r");
                    }
                    item.Value = tr;
                }
            }
        }
    }
}
