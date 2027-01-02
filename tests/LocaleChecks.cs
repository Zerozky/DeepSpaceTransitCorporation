using System;
using System.Linq;
using System.Text.RegularExpressions;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckLocales()
    {
        const int day = 2;
        Reset(day, 5000);
        var ledger = Ledger.Decode(day, null);
        var original = Itinerary.NewLine(ledger.Fleet);
        original.Path = new[] { 1, 0, 2, 3 };
        Investment.OpenItinerary(ledger, day, original).Apply(ledger, false);
        Investment.Purchase(ledger, day, 0, 1, 0).Apply(ledger, false);
        Investment.Configure(ledger, day, new Itinerary { Name = "医院-Mün07", Path = new[] { 1, 0 } }).Apply(ledger, false);
        var forecast = new Traffic(ledger, day);
        string record = ledger.Encode();
        Check(Words.Language("ZH_hans") == 0 && Words.Language("pt-BR") == 7 &&
              Words.Language("ptBR") == 7 && Words.Language("ja-JP") == 2 && Words.Language("other") == 1,
              "Unity locale variants map to supported languages with English fallback");
        var keys = Words.Load(0).Keys;
        var fields = new Regex(@"\{\d+[^}]*\}");
        string Signature(string text) =>
            string.Join(";", fields.Matches(text).Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal));
        var args = Enumerable.Range(0, 24).Select(x => (object)(x + 101)).ToArray();
        var han = new Regex(@"[\u3400-\u9fff]");
        foreach (string code in Words.Codes.Skip(1).Append("zh"))
        {
            if (!Words.Select(code) || Words.Select(code)) throw new Exception("locale transition " + code);
            foreach (string key in keys)
            {
                var value = Words.Tr(key);
                if (string.IsNullOrWhiteSpace(value) || Signature(key) != Signature(value) ||
                    (code != "zh" && code != "ja" && han.IsMatch(value)) || (code == "zh" && value != key))
                    throw new Exception("invalid translation " + code + " · " + key + " · " + value);
                _ = string.Format(value, args);
            }
            var loaded = Ledger.Decode(day, record);
            var plan = new Traffic(loaded, day);
            var lessonText = Enum.GetValues<Lesson>().Select(s => Tutorial.Tip(s) + Tutorial.Topic(Tutorial.Chapter(s)));
            Check(keys.Count >= 1098 && keys.Contains("重置运输公司") && keys.Contains("确认重置") &&
                  keys.Contains("仅影响当前存档，无法撤销。请先备份存档。") && keys.Contains("沿线有岗位，建住宅可加快迁入") &&
                  keys.Contains("下个民间项目需 {0:N0} 名居民") &&
                  lessonText.All(s => code is "zh" or "ja" || !han.IsMatch(s)) &&
                  (code == "zh" || Words.Tr("上一步") != "上一步" && Words.Tr("推荐") != "推荐") &&
                  loaded.Fleet.Route(1).Name.Contains("01") &&
                  (code == "zh" || loaded.Fleet.Route(1).Name != original.StoredName) &&
                  loaded.Fleet.Route(2).Name == "医院-Mün07" && loaded.Encode() == record &&
                  ledger.Encode() == record && plan.Payout == forecast.Payout && plan.Trips == forecast.Trips &&
                  Network.Stations.Select(s => s.Short).Distinct().Count() == Network.Stations.Length &&
                  Network.Stations.All(s => code == "zh" || code == "ja" || !han.IsMatch(s.Name + s.Industry + Words.Tr(s.Zone))) &&
                  Fleet.Classes[1] == Words.Tr("急行") && Network.Stations[0].Short == Words.Tr("新希望") &&
                  MapLayout.Landmarks.All(scene => scene.Size == 0 || !string.IsNullOrWhiteSpace(scene.Name) &&
                      (code == "zh" ? keys.Contains(scene.Name) : code == "ja" || !han.IsMatch(scene.Name))) &&
                  Specialty.At(7).Name == Words.Tr("矿业基地"),
                  code + " · all " + keys.Count + " strings, formats, live names, fares and save identity");
        }
    }
}
