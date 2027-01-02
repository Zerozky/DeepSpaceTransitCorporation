using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckCompanyReset(Action sleep, Action save, Action restore, Action<Action, string> refuse)
    {
        const int day = 58;
        Forecast Preview() => Forecast.Read(null, GameAccount.Day);
        int Cash() => PlayerStore.Instance.GetCash();
        string Raw() => GameAccount.Current.Read();

        Reset(day, Ledger.Decode(day, null).Land.Value(0));
        var empty = Preview();
        refuse(() => GameAccount.Current.ResetCompany(empty), "no reset for an unstarted company");
        Ledger.Buy(0, empty.State.Land.Value(0));
        var onlyLand = Preview();
        Check(onlyLand.HasRecord && onlyLand.State.CanStartService && Cash() == 0,
            "a land-only business can reset before its first night, even with no cash");
        GameAccount.Current.ResetCompany(onlyLand);
        save();
        restore();
        Check(Raw() == null && GameAccount.OfferTutorial() && Cash() == 0 && GameAccount.Day == day,
            "ES3 round trip after removing the only key preserves a missing tutorial preference");

        foreach (bool classic in new[] { true, false })
        {
            Reset(day, 4000);
            GameAccount.OnLoaded();
            var account = GameAccount.Current;
            GameAccount.DismissTutorial();
            ModHelper.SetModData("other_mod", Ledger.Key, "other company");
            ModHelper.SetModData(Ledger.ModId, "unrelated", "keep");
            var untouched = PlayerStore.Instance.ModData().OrderBy(p => p.Key).ToArray();
            if (classic) ModHelper.SetModData(Ledger.ModId, Ledger.Key, LegacyTracks.Empty);
            Ledger.Invest(Investment.FirstService(Ledger.Load(day), day));
            var changed = Preview();
            Ledger.Upgrade(0, 1);
            Ledger.Buy(0, Ledger.Load(day).Land.Value(0));
            Ledger.Develop(0, Use.Housing);
            refuse(() => account.ResetCompany(changed), "a changed order invalidates a reset");
            sleep();
            var company = Raw();
            int balance = Cash();
            var previous = Preview();
            Check(previous.State.Land.Region.Classic == classic && previous.State.History.Latest.Day == day &&
                previous.State.Fleet.Ships.Count == 1 && previous.State.Land.Plots[0].Owned &&
                Raw() == company && Cash() == balance, $"reviewing a reset is read-only, classic={classic}");
            StoreStation.Instance.dayCounter++;
            refuse(() => account.ResetCompany(previous), "a new day invalidates a reset");
            save();
            var sameBytes = Preview();
            restore();
            GameAccount.OnLoaded();
            refuse(() => account.ResetCompany(sameBytes), "a reload with identical data invalidates a reset");
            refuse(() => GameAccount.Current.ResetCompany(new Tutorial().View), "practice cannot reset a live company");
            var confirmed = Preview();
            ModHelper.AddCredit(11, false);
            balance += 11;
            GameAccount.Current.ResetCompany(confirmed);
            var fresh = Forecast.Read(confirmed, day + 1);
            Check(!fresh.HasRecord && fresh.State.Encode() == Ledger.Decode(day + 1, null).Encode() &&
                fresh.State.Land.Snapshot()[0].Population == Network.Stations[0].Population &&
                !fresh.State.Land.Region.Classic && fresh.Today.Payout == 0 && Cash() == balance &&
                GameAccount.Day == day + 1 && PlayerStore.Instance.ModData().OrderBy(p => p.Key).SequenceEqual(untouched),
                $"reset removes only this company's key and starts on the current market, classic={classic}");
            refuse(() => GameAccount.Current.ResetCompany(confirmed), "no second reset from the same confirmation");
            sleep();
            sleep();
            Check(Raw() == null && Cash() == balance, "empty company has no overnight payout, rent or new records");
            restore();
            GameAccount.OnLoaded();
            Check(Raw() == company && Cash() == balance - 11 && GameAccount.Day == day + 1,
                "reset never overwrites the saved ES3 snapshot");
            GameAccount.Current.ResetCompany(Preview());
            save();
            restore();
            GameAccount.OnLoaded();
            Check(Raw() == null && Cash() == balance - 11 && GameAccount.Day == day + 1 &&
                PlayerStore.Instance.ModData().OrderBy(p => p.Key).SequenceEqual(untouched) && !GameAccount.OfferTutorial(),
                "saving the reset keeps the date, shop balance, other mod and tutorial preference");
            var restart = Investment.FirstService(Ledger.Load(day + 1), day + 1);
            Ledger.Invest(restart);
            refuse(() => GameAccount.Current.ResetCompany(confirmed), "a stale reset cannot erase the rebuilt line");
            sleep();
            save();
            restore();
            sleep();
            Check(Raw().StartsWith(Ledger.GrowthVersion + "|") && Cash() == balance - 11 - restart.Cost + restart.Result.Payout &&
                Ledger.Load(day + 1).History.Days.Single().Day == day + 1,
                $"first service after reset charges and pays once across ES3 reload, classic={classic}");
        }
    }
}
