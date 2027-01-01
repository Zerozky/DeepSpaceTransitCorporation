global using static DeepSpaceTransit.Words;
using System;
using System.Collections.Generic;
using System.IO;

namespace DeepSpaceTransit;

// Language is presentation state. Saved names, station IDs, parsing and the
// deterministic economy must not depend on the active Unity locale.
internal static class Words
{
    internal static readonly string[] Codes = { "zh", "en", "ja", "ko", "fr", "de", "es", "ptBR", "it", "ru", "pl" };
    private static readonly string[] Files =
        { "Places.tsv", "Controls.tsv", "Messages.tsv", "Formats.tsv", "Station.tsv", "Estate.tsv", "Tutorial.tsv", "Metrics.tsv" };
    private static Dictionary<string, string> active;
    private static int language;
    internal static bool Chinese => language == 0;
    internal static bool UsesStationSuffix => language == 0 || language == 2 || language == 3;

    internal static int Language(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return 1;
        string tag = code.Trim().Replace('_', '-').Split('-')[0].ToLowerInvariant();
        if (tag == "pt" || tag == "ptbr") return 7;
        int index = Array.IndexOf(Codes, tag);
        return index < 0 ? 1 : index;
    }

    internal static Dictionary<string, string> Load(int index)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Files)
        {
            using var stream = typeof(Words).Assembly.GetManifestResourceStream(file);
            if (stream == null) throw new InvalidDataException(file);
            using var reader = new StreamReader(stream);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                var columns = line.Split('\t');
                if (columns.Length != Codes.Length || string.IsNullOrWhiteSpace(columns[index]))
                    throw new InvalidDataException(file + " · " + columns[0]);
                result.Add(columns[0].Replace("\\n", "\n"), columns[index].Replace("\\n", "\n").Replace("\\s", " "));
            }
        }
        return result;
    }

    internal static bool Select(string code)
    {
        int index = Language(code);
        if (language == index) return false;
        active = index == 0 ? null : Load(index);
        language = index;
        return true;
    }

    internal static string Tr(string key) =>
        active != null && !string.IsNullOrEmpty(key) && active.TryGetValue(key, out string value) ? value : key;

    internal static string Phrase(string first, string second) =>
        Chinese ? first + second : first + " · " + second;

    internal static string Fmt(FormattableString text) =>
        string.Format(Tr(text.Format), text.GetArguments());

    internal static string LineName(string stored)
    {
        if (Chinese || stored == null || !stored.StartsWith("星际 ", StringComparison.Ordinal) ||
            !stored.EndsWith(" 线", StringComparison.Ordinal) || stored.Length < 7) return stored;
        string number = stored.Substring(3, stored.Length - 5);
        foreach (char c in number) if (c < '0' || c > '9') return stored;
        return Fmt($"星际 {number} 线");
    }

    internal sealed class Names
    {
        private readonly string[] keys;
        internal Names(string[] keys) => this.keys = keys;
        internal string this[int index] => Tr(keys[index]);
        internal int Length => keys.Length;
    }
}
