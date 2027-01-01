using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private int openedDay;
    private Tutorial practice;
    private bool InLesson => practice != null;
    private RectTransform lessonOverlay;
    private readonly Dictionary<Lesson, Image> lessonTargets = new();
    private readonly Dictionary<Lesson, (Graphic first, Graphic last)> lessonNotes = new();

    private void OpenCompany()
    {
        if (!InLesson)
        {
            try { if (GameAccount.OfferTutorial()) practice = new Tutorial(); }
            catch (Exception e) { log.Warning(e.Message); }
        }
        if (InLesson) OpenPractice();
        else Draw();
    }

    private void StartTutorial()
    {
        practice = new Tutorial();
        OpenPractice();
    }

    private void ResetNavigation()
    {
        ResetStationDetail();
        ResetFleetSelection();
        fleetLine = fleetShip = fleetKind = 0;
        fleetPage = FleetPage.Routes;
        draft = null;
        station = 0;
        route = -1;
        arrivalPeer = -1;
        layer = Layer.Network;
        mapZoom = LocalZoom;
        mapOffset = FocusMap(2);
        page = Page.Guide;
        returnPage = null;
        view = null;
    }

    private void OpenPractice()
    {
        ResetNavigation();
        var step = practice.Step;
        mapOffset = (FocusMap(Tutorial.Home) + FocusMap(Tutorial.Mine)) * .5f;
        if (step >= Lesson.Track)
        {
            page = Page.Map;
            if (step is Lesson.PreviewTrack or Lesson.BackFromTrack or Lesson.Home) route = 0;
            if (step >= Lesson.MineLand) station = Tutorial.Mine;
            if (step is >= Lesson.BuyHome and <= Lesson.Mine or >= Lesson.BuyMine)
                stationDetail = StationDetail.Estate;
        }
        else if (step != Lesson.Fleet) page = Page.Fleet;

        // Rebuild transient editors against the restored company. Reuse the
        // regular preview controls, never a payment or settlement callback.
        var state = practice.View.State;
        if (step is >= Lesson.Origin and <= Lesson.ConfirmLine)
        {
            draft = Itinerary.NewLine(state.Fleet);
            if (step >= Lesson.Destination) LinePlanning.Extend(draft, Tutorial.Home);
            if (step >= Lesson.ReviewLine) LinePlanning.Extend(draft, 1);
        }
        if (step is >= Lesson.Extend and <= Lesson.ConfirmExtension)
        {
            draft = state.Fleet.Routes[0].Copy();
            if (step >= Lesson.ReviewExtension) LinePlanning.Extend(draft, Tutorial.Mine);
        }
        if (step is Lesson.ConfirmLine or Lesson.ConfirmExtension)
            Draw(proposal: Investment.OpenItinerary(state, Tutorial.Day, draft));
        else if (step is Lesson.BackFromTrack or Lesson.BackFromStation) Draw(-1);
        else Draw();

        void Preview(Lesson control)
        {
            if (lessonTargets.TryGetValue(control, out var target) && target != null && target.gameObject.activeInHierarchy)
                target.GetComponent<Button>().onClick.Invoke();
        }
        if (step is >= Lesson.AddShip and <= Lesson.PayShips)
        {
            Preview(Lesson.Ships);
            if (step >= Lesson.ReserveLocal) Preview(Lesson.AddShip);
            if (step == Lesson.PayShips) Preview(Lesson.ReserveLocal);
        }
        if (step is >= Lesson.Classes and <= Lesson.ConfirmClasses)
        {
            Preview(Lesson.Advanced);
            if (step >= Lesson.Express) Preview(Lesson.Classes);
            if (step >= Lesson.SkipStop) Preview(Lesson.Express);
            if (step == Lesson.ConfirmClasses) Preview(Lesson.SkipStop);
        }
        if (step == Lesson.CancelUpgrade) Preview(Lesson.WholeLine);
        if (step == Lesson.ConfirmHome) Preview(Lesson.BuyHome);
        if (step == Lesson.ConfirmHousing) Preview(Lesson.BuildHome);
        if (step == Lesson.ConfirmMine) Preview(Lesson.BuyMine);
        if (step == Lesson.ConfirmRefinery) Preview(Lesson.BuildMine);
        ShowLesson();
    }

    private void LeavePractice()
    {
        if (!InLesson) return;
        practice = null;
        ResetNavigation();
        try { if (GameAccount.OfferTutorial()) GameAccount.DismissTutorial(); }
        catch (Exception e) { log.Warning(e.Message); }
        Draw();
    }

    private void ApplyOrder(Investment order)
    {
        if (InLesson) practice.Invest(order);
        else Ledger.Invest(order);
    }

    private void BuyPlot(int id, int price)
    {
        if (InLesson) practice.Buy(id, price);
        else Ledger.Buy(id, price);
    }

    private void DevelopPlot(int id, Use use)
    {
        if (InLesson) practice.Develop(id, use);
        else Ledger.Develop(id, use);
    }

    // Store the actual control, never screen coordinates or translated names.
    // Map transforms and the compact land grid depend on the current layout.
    private void TeachTarget(Lesson step, Image control)
    {
        if (InLesson) lessonTargets[step] = control;
    }

    private void TeachNote(Lesson step, Graphic first, Graphic last = null)
    {
        if (InLesson) lessonNotes[step] = (first, last ?? first);
    }

    private void ClearLessonControls()
    {
        lessonTargets.Clear();
        lessonNotes.Clear();
        lessonOverlay = null;
    }

    private void ShowLesson()
    {
        if (lessonOverlay != null)
        {
            lessonOverlay.gameObject.SetActive(false);
            Destroy(lessonOverlay.gameObject);
        }
        var root = board;
        board = lessonOverlay = Place("Tutorial", 0, 0, Width, Height);
        try
        {
            var session = practice;
            var step = session.Step;
            if (step >= Lesson.Settle) { DrawPracticeSummary(session); return; }
            if (!lessonTargets.TryGetValue(step, out var target) || target == null || !target.gameObject.activeInHierarchy)
            {
                log.Warning("Tutorial: " + step);
                Shade(0, 0, Width, Height);
                Button(267, 200, 200, 44, Tr("重新开始"), StartTutorial, Teal, Ink);
                Button(493, 200, 200, 44, Tr("退出演练"), LeavePractice);
                return;
            }

            var action = LessonBounds(target, target, 4, 3);
            float left = action.xMin, right = action.xMax, top = action.yMin, bottom = action.yMax;
            Rect? reading = null;
            if (lessonNotes.TryGetValue(step, out var note) && note.first != null && note.last != null &&
                note.first.gameObject.activeInHierarchy && note.last.gameObject.activeInHierarchy)
                reading = LessonBounds(note.first, note.last, 6, 0);
            Shade(0, 0, Width, top, reading);
            Shade(0, bottom, Width, Height - bottom, reading);
            Shade(0, top, left, action.height, reading);
            Shade(right, top, Width - right, action.height, reading);
            if (reading.HasValue) LessonFrame(reading.Value, readOnly: true);
            LessonFrame(action, readOnly: false);

            var overlay = lessonOverlay;
            var hit = Box(left, top, action.width, action.height, Ink);
            hit.color = Color.clear;
            Link(hit, () =>
            {
                if (overlay != lessonOverlay || session != practice || step != session.Step || target == null) return;
                target.GetComponent<Button>().onClick.Invoke();
                session.Next(step);
                ShowLesson();
            });
            int x = left >= 460 ? 22 : Width - 454;
            int y = Math.Clamp((int)((top + bottom) * .5f) - 67, 74, Height - 163);
            if (x < right && x + 432 > left) y = bottom < Height / 2 ? 304 : 60;
            if (step is Lesson.PayShips or Lesson.BackFromTrack) y = 94;
            if (step is Lesson.ConfirmLine or Lesson.ConfirmExtension) y = 242;
            if (step == Lesson.BackFromStation) { x = 506; y = 170; }
            DrawCue(step, x, y);
        }
        finally { board = root; }
    }

    // Transform the actual first and last controls, including nested map scale.
    // All overlay coordinates are measured downwards from the board's top left.
    private Rect LessonBounds(Graphic first, Graphic last, float padX, float padY)
    {
        var a = first.rectTransform;
        var b = last.rectTransform;
        var start = board.InverseTransformPoint(a.TransformPoint(new Vector2(a.rect.xMin, a.rect.yMax)));
        var end = board.InverseTransformPoint(b.TransformPoint(new Vector2(b.rect.xMax, b.rect.yMin)));
        float left = Mathf.Max(2, start.x - board.rect.xMin - padX);
        float top = Mathf.Max(2, board.rect.yMax - start.y - padY);
        float right = Mathf.Min(Width - 2, end.x - board.rect.xMin + padX);
        float bottom = Mathf.Min(Height - 2, board.rect.yMax - end.y + padY);
        return new Rect(left, top, right - left, bottom - top);
    }

    private void LessonFrame(Rect area, bool readOnly)
    {
        int color = readOnly ? Riders : Gold;
        Box(area.xMin, area.yMin, area.width, 2, color);
        Box(area.xMin, area.yMax - 2, area.width, 2, color);
        Box(area.xMin, area.yMin, 2, area.height, color);
        Box(area.xMax - 2, area.yMin, 2, area.height, color);
        if (!readOnly) return;
        // The read-only cutout must also block map drag, wheel and click.
        var shield = Box(area.xMin, area.yMin, area.width, area.height, color);
        shield.color = Color.clear;
        shield.raycastTarget = true;
    }

    private void Shade(float x, float y, float w, float h, Rect? reading = null)
    {
        if (w <= 0 || h <= 0) return;
        if (reading is Rect note)
        {
            float l = Mathf.Max(x, note.xMin), r = Mathf.Min(x + w, note.xMax);
            float t = Mathf.Max(y, note.yMin), b = Mathf.Min(y + h, note.yMax);
            if (l < r && t < b)
            {
                Shade(x, y, w, t - y);
                Shade(x, b, w, y + h - b);
                Shade(x, t, l - x, b - t);
                Shade(r, t, x + w - r, b - t);
                return;
            }
        }
        var mask = Box(x, y, w, h, Ink);
        mask.color = new Color(.01f, .035f, .085f, .68f);
        mask.raycastTarget = true;
    }

    private void PreviousButton(int x, int y, int width)
    {
        var session = practice;
        var step = session.Step;
        var overlay = lessonOverlay;
        Button(x, y, width, 28, Tr("上一步"), () =>
        {
            if (overlay != lessonOverlay || practice != session || session.Step != step) return;
            session.Previous(step);
            OpenPractice();
        }, Tile, Blue, 14);
    }

    private void DrawCue(Lesson step, int x, int y)
    {
        const int width = 432;
        int chapter = Tutorial.Chapter(step);
        Surface(x, y, width, 143, 0x21415E);
        Box(x + 2, y + 10, 3, 123, Gold);
        bool first = step == Lesson.Fleet;
        string title = $"{chapter}/8   {Tutorial.Topic(chapter)}";
        Label(x + 19, y + 9, first ? 292 : 215, 32, first ? Tr("免费演练") + "   " + title : title, Gold, 17);
        if (!first) PreviousButton(x + 239, y + 10, 80);
        Button(x + 326, y + 10, 91, 28, first ? Tr("跳过教程") : Tr("退出演练"), LeavePractice, Grid, White, 14);
        for (int i = 0; i < 8; i++) Box(x + 19 + i * 50, y + 48, 46, 3, i < chapter ? Teal : Planned);
        Label(x + 19, y + 57, 397, 74, Tutorial.Tip(step), White, 17);
    }

    private void DrawPracticeSummary(Tutorial session)
    {
        Shade(0, 0, Width, Height);
        bool result = session.Step == Lesson.Results;
        Surface(145, 50, 670, 385, 0x173454);
        Label(173, 68, 352, 41, $"{Tr("免费演练")}   8/8    {Tutorial.Topic(8)}", Gold, 23);
        PreviousButton(result ? 667 : 526, 74, 120);
        Label(173, 113, 614, 50, Tutorial.Tip(session.Step), White, 17);
        if (result)
        {
            void Outcome(int id, int x, string title)
            {
                var plot = ledger.Land.Plots[Estate.PlotId(id, 0)];
                var before = Network.Stations[id];
                var after = traffic.Areas[id];
                Surface(x, 181, 299, 119, Grid);
                Label(x + 15, 188, 270, 32, title, Gold, 17);
                Label(x + 15, 224, 270, 30, id == Tutorial.Home
                    ? Fmt($"人口  {before.Population:N0} → {after.Population:N0}")
                    : Fmt($"岗位  {before.Jobs:N0} → {after.Jobs:N0}"), id == Tutorial.Home ? Residents : Seats, 17);
                Label(x + 15, 257, 270, 30, Fmt($"出租 {plot.Occupancy}%   日净租 +{ledger.Land.DistrictRent(id)}"), Rent, 16);
            }
            Outcome(Tutorial.Home, 173, Tr("新希望 · 住宅"));
            Outcome(Tutorial.Mine, 488, Tr("赤岩 · 精炼厂"));
            int paid = 0;
            foreach (var report in ledger.History.Days) paid += report.Paid;
            Label(173, 312, 614, 37, Fmt($"七晚合计入账 +{paid:N0} 点"), Income, 20);
            Button(576, 368, 211, 42, Tr("返回公司"), LeavePractice, Teal, Ink, 17);
        }
        else
        {
            Picture(TransitArt.Building(Use.Housing), 230, 172, 125);
            Picture(TransitArt.Building(Use.Refinery), 605, 172, 125);
            Box(370, 243, 216, 3, Blue);
            Picture(TransitArt.ShipStart, 406, 199, 74);
            Label(173, 308, 614, 37, Tr("新希望 · 住宅") + "     /     " + Tr("赤岩 · 精炼厂"), Teal, 18, TextAlignmentOptions.Midline);
            var overlay = lessonOverlay;
            Button(576, 368, 211, 42, Tr("模拟一周"), () =>
            {
                if (overlay != lessonOverlay || practice != session || session.Step != Lesson.Settle) return;
                session.SimulateWeek();
                Draw();
                ShowLesson();
            }, Teal, Ink, 17);
            Button(655, 74, 132, 28, Tr("退出演练"), LeavePractice, Grid, White, 14);
        }
        Label(173, 368, 389, 42, Tr("练习金与资产不会带回公司。"), Dim, 15);
    }
}
