using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckTutorial(Action sleep, Action save, Action restore)
    {
        Reset(94, 1);
        Check(GameAccount.OfferTutorial() && GameAccount.Current.Read() == null,
            "the first visit offers free practice even with one real credit");
        var lesson = new Tutorial();
        void GoTo(Lesson step)
        {
            while (lesson.Step < step) lesson.Next(lesson.Step);
            if (lesson.Step != step) throw new Exception("tutorial order");
        }
        void Reject(Action action)
        {
            string before = lesson.View.State.Encode();
            int cash = lesson.Balance;
            var step = lesson.Step;
            try { action(); }
            catch (InvalidOperationException) when (before == lesson.View.State.Encode() && cash == lesson.Balance && step == lesson.Step) { return; }
            throw new Exception("stale lesson command changed the exercise");
        }
        Reject(() => lesson.Previous(Lesson.Fleet));
        var expected = new (string record, int cash)[(int)Lesson.Results + 1];
        void Remember(Lesson step)
        {
            expected[(int)step] = (lesson.View.State.Encode(), lesson.Balance);
        }
        Remember(Lesson.Fleet);
        const int day = Tutorial.Day;
        var line = Itinerary.NewLine(lesson.View.State.Fleet);
        LinePlanning.Extend(line, Tutorial.Home);
        LinePlanning.Extend(line, 1);
        var start = Investment.OpenItinerary(lesson.View.State, day, line);
        GoTo(Lesson.ConfirmLine);
        lesson.Invest(start);
        lesson.Next(Lesson.ConfirmLine);
        Remember(Lesson.Ships);
        Reject(() => lesson.Invest(start));
        Reject(() => lesson.Next(Lesson.ConfirmLine));
        var ships = new QuickRoster(lesson.View.State, day, 1);
        ships.Move(0, 1);
        GoTo(Lesson.ReserveLocal);
        lesson.Previous(Lesson.ReserveLocal);
        Reject(() => lesson.Previous(Lesson.ReserveLocal));
        Check(lesson.Step == Lesson.AddShip && lesson.Balance == 900 && lesson.View.State.Fleet.Ships.Count == 0,
            "undo one draft step and reject a duplicate event without reversing the previous track payment");
        ships = new QuickRoster(lesson.View.State, day, 1);
        ships.Move(0, 1);
        ships.Move(0, 1);
        GoTo(Lesson.PayShips);
        lesson.Invest(ships.Order);
        lesson.Next(Lesson.PayShips);
        Remember(Lesson.EditStops);
        lesson.Previous(Lesson.EditStops);
        Check(lesson.Step == Lesson.PayShips && lesson.Balance == 900 && lesson.View.State.Fleet.Ships.Count == 0,
            "back from edit stops returns to the ship quote with funds and fleet restored");
        lesson.Invest(ships.Order);
        lesson.Next(Lesson.PayShips);
        Check(expected[(int)Lesson.EditStops] == (lesson.View.State.Encode(), lesson.Balance),
            "confirming again buys the same two ships once");
        var extended = lesson.View.State.Fleet.Route(1).Copy();
        LinePlanning.Extend(extended, Tutorial.Mine);
        GoTo(Lesson.ConfirmExtension);
        lesson.Invest(Investment.OpenItinerary(lesson.View.State, day, extended));
        Remember(Lesson.Advanced);
        var schedule = new ClassRoster(lesson.View.State, day, 1);
        schedule.Move(0, 1, 1);
        schedule.Route.ToggleCall(1, 1);
        GoTo(Lesson.ConfirmClasses);
        lesson.Invest(schedule.Quote());
        Remember(Lesson.WholeLine);
        var state = lesson.View.State;
        Check(state.Fleet.Route(1).Path.SequenceEqual(new[] { 0, 1, 7 }) &&
              state.Fleet.Ships.Select(s => s.Class).Order().SequenceEqual(new[] { 0, 1 }) &&
              !state.Fleet.Route(1).Calls(1, 1) && state.Fleet.Route(1).Calls(1, 0) &&
              Investment.UpgradeLine(state, day, 1, 2).TrackCount == 2 &&
              lesson.View.Options(false, 0).Count == 1 && lesson.View.Options(true, 0).Count > 1,
            "two ships serve three stops, one skips Sirius, all three upgrade previews work");
        foreach (bool home in new[] { true, false })
        {
            int id = Estate.PlotId(home ? Tutorial.Home : Tutorial.Mine, 0);
            GoTo(home ? Lesson.ConfirmHome : Lesson.ConfirmMine);
            int price = lesson.View.State.Land.Value(id);
            lesson.Buy(id, price);
            Remember(home ? Lesson.BuildHome : Lesson.BuildMine);
            Reject(() => lesson.Buy(id, price));
            GoTo(home ? Lesson.ConfirmHousing : Lesson.ConfirmRefinery);
            lesson.Develop(id, home ? Use.Housing : Use.Refinery);
            Remember(home ? Lesson.Mine : Lesson.Settle);
        }
        GoTo(Lesson.Settle);
        int left = lesson.Balance;
        lesson.SimulateWeek();
        Reject(lesson.SimulateWeek);
        var final = lesson.View.State;
        int income = final.History.Days.Sum(d => d.Paid);
        var areas = lesson.View.Today.Areas;
        Check(left == 290 && lesson.Step == Lesson.Results && lesson.Balance == left + income &&
              final.History.Days.Count == 7 && areas[0].Population > Network.Stations[0].Population &&
              areas[7].Jobs > Network.Stations[7].Jobs && final.Land.DistrictRent(0) > 0 && final.Land.DistrictRent(7) > 0 &&
              Ledger.Decode(day + 7, final.Encode()).Encode() == final.Encode(),
            "practice pays from 1000 credits and shows real weekly development and rental results once");
        Console.WriteLine($"Tutorial week: population={areas[0].Population} jobs={areas[7].Jobs} paid={income}");
        Remember(Lesson.Results);
        lesson.Previous(Lesson.Results);
        Check(lesson.Step == Lesson.Settle && lesson.CurrentDay == day && lesson.Balance == left &&
              lesson.View.State.History.Days.Count == 0 && lesson.View.State.Encode() == expected[(int)Lesson.Settle].record,
            "week rewind discards all seven reports, income and development");
        lesson.SimulateWeek();
        Check(expected[(int)Lesson.Results] == (lesson.View.State.Encode(), lesson.Balance),
            "replaying a week reproduces the same ledger and practice funds");
        while (lesson.Step != Lesson.Fleet)
        {
            var startStep = lesson.Step;
            lesson.Previous(startStep);
            int index = (int)startStep - 1;
            while (expected[index].record == null) index--;
            if ((int)lesson.Step != (int)startStep - 1 || expected[index] != (lesson.View.State.Encode(), lesson.Balance))
                throw new Exception("undo mismatch after " + startStep);
        }
        Reject(() => lesson.Previous(Lesson.Fleet));
        Check(lesson.Balance == 1000 && !lesson.View.State.HasTracks && !lesson.View.State.Land.HasActivity,
            "all forty transitions rewind exactly to the original company");
        Check(GameAccount.Day == 94 && PlayerStore.Instance.GetCash() == 1 && GameAccount.Current.Read() == null &&
              GameAccount.OfferTutorial(), "practice never advances the game clock or writes a real company");
        GameAccount.DismissTutorial();
        save();
        Reset(1, 1000);
        Check(GameAccount.OfferTutorial(), "skipping the tutorial is per save");
        restore();
        sleep();
        Check(!GameAccount.OfferTutorial() && GameAccount.Current.Read() == null && PlayerStore.Instance.GetCash() == 1,
            "tutorial dismissal survives ES3 reload without creating a company or paying out on sleep");
        Reset(6, 1000);
        Ledger.Invest(Investment.FirstService(Ledger.Load(6), 6));
        string original = GameAccount.Current.Read();
        Check(GameAccount.OfferTutorial(), "an existing company without a tutorial flag enters practice on first open");
        var replay = new Tutorial();
        replay.Invest(Investment.FirstService(replay.View.State, day));
        GameAccount.DismissTutorial();
        save();
        Reset(1, 1);
        restore();
        Check(!GameAccount.OfferTutorial() && GameAccount.Current.Read() == original && PlayerStore.Instance.GetCash() == 820,
            "dismissal persists in an existing save without changing the company or its funds");
    }
}
