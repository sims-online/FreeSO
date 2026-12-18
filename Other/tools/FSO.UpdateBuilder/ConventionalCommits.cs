using LibGit2Sharp;
using System.Text;
using System.Text.RegularExpressions;

namespace FSO.UpdateBuilder
{
    internal enum ConventionalCommitsBump
    {
        Patch = 0,
        Minor,
        Major
    }

    internal static class ConventionalCommits
    {
        private static Regex ConventionalCommitsRegex = new Regex("^(build|chore|ci|docs|feat|fix|perf|refactor|revert|style|test){1}(\\([\\w\\-\\.]+\\))?(!)?: (([\\w .,!&/~()-])+)([\\s\\S]*)");

        private static bool SkipType(string type)
        {
            switch (type)
            {
                case "build":
                case "chore":
                case "ci":
                case "docs":
                case "style":
                case "test":
                    return true;
            }

            return false;
        }

        private static ConventionalCommitsBump TypeBump(string type, string breaking)
        {
            ConventionalCommitsBump bump = type switch
            {
                "feat" => ConventionalCommitsBump.Minor,
                _ => ConventionalCommitsBump.Patch
            };

            if (breaking == "!")
            {
                bump += 1;
            }

            return bump;
        }

        public static void TestParse(string msg)
        {
            var results = ConventionalCommitsRegex.Match(msg);
        }

        // sims-online: player-facing changelog lines come from commit trailers
        //   Changelog-ru: <one line for players, Russian>
        //   Changelog-en: <one line for players, English>
        //   Changelog: skip            (internal change, leave it out)
        // A commit without them contributes its subject line to both languages.
        private static readonly Regex PlayerLineRegex = new Regex(@"^Changelog(-(ru|en))?:\s*(.+)$", RegexOptions.IgnoreCase);

        public static bool AddToChangelog(StringBuilder changelogRu, StringBuilder changelogEn, ref ConventionalCommitsBump bump, Commit commit)
        {
            var results = ConventionalCommitsRegex.Match(commit.Message);

            var lines = commit.Message.Replace("\r", "").Split('\n');

            if (results.Success)
            {
                var type = results.Groups[1].Value;
                var breaking = results.Groups[3].Value;

                if (SkipType(type))
                {
                    return false;
                }

                ConventionalCommitsBump newBump = TypeBump(type, breaking);

                if (newBump > bump)
                {
                    bump = newBump;
                }
            }
            else
            {
                // Not a conventional commit. Doesn't really do anything special.
                // If it's similar to a merge commit, ignore it.

                if (lines[0].StartsWith("Merge branch "))
                {
                    return false;
                }
            }

            var ru = new List<string>();
            var en = new List<string>();

            // Only the trailer block (the last paragraph) counts, so a description that
            // talks about these trailers isn't taken for one.
            int end = lines.Length;
            while (end > 1 && lines[end - 1].Trim().Length == 0) end--;
            int start = end;
            while (start > 1 && lines[start - 1].Trim().Length != 0) start--;
            // start == 1 would mean the "paragraph" is glued to the subject: no trailer block.
            var trailerBlock = start >= 2 ? lines.Skip(start).Take(end - start) : Enumerable.Empty<string>();

            foreach (var rawLine in trailerBlock)
            {
                var m = PlayerLineRegex.Match(rawLine.Trim());
                if (!m.Success) continue;

                var lang = m.Groups[2].Value.ToLowerInvariant();
                var text = m.Groups[3].Value.Trim();

                if (lang == "" && text.Equals("skip", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (lang == "ru") ru.Add(text);
                else if (lang == "en") en.Add(text);
                else { ru.Add(text); en.Add(text); }
            }

            if (ru.Count == 0 && en.Count == 0)
            {
                ru.Add(lines[0].Trim());
                en.Add(lines[0].Trim());
            }
            else if (ru.Count == 0) ru.AddRange(en);
            else if (en.Count == 0) en.AddRange(ru);

            foreach (var line in ru) changelogRu.AppendLine($"- {line}");
            foreach (var line in en) changelogEn.AppendLine($"- {line}");

            return true;
        }
    }
}
