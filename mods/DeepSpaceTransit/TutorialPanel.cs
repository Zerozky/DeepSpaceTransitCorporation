using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private int openedDay;
    private bool offerOnOpen;
    private Tutorial practice;
    private bool InLesson => practice != null;
    private RectTransform lessonOverlay;
    private readonly Dictionary<Lesson, Image> lessonTargets = new();

    private void OpenCompany()
    {
        if (offerOnOpen)
        {
            offerOnOpen = false;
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
        practice.Resume();
        var step = practice.Step;
        mapOffset = (FocusMap(Tutorial.Home) + FocusMap(Tutorial.Mine)) * .5f;
        if (step >= Lesson.BuildHome)
        {
            page = Page.Map;
            station = step >= Lesson.BuildMine ? Tutorial.Mine : Tutorial.Home;
            stationDetail = StationDetail.Estate;
        }
        else if (step != Lesson.Fleet) page = Page.Fleet;
        Draw();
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

    private void ClearLessonControls()
    {
        lessonTargets.Clear();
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

            // In board coordinates with y growing down. This also covers
            // controls nested in CaptureRegion and scaled map content.
            var rect = target.rectTransform;
            var min = board.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            var max = board.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
            float left = Mathf.Max(2, min.x - board.rect.xMin - 4);
            float right = Mathf.Min(Width - 2, max.x - board.rect.xMin + 4);
            float top = Mathf.Max(2, board.rect.yMax - max.y - 4);
            float bottom = Mathf.Min(Height - 2, board.rect.yMax - min.y + 4);
            float w = right - left, h = bottom - top;
            Shade(0, 0, Width, top);
            Shade(0, bottom, Width, Height - bottom);
            Shade(0, top, left, h);
            Shade(right, top, Width - right, h);
            Box(left, top, w, 2, Gold);
            Box(left, bottom - 2, w, 2, Gold);
            Box(left, top, 2, h, Gold);
            Box(right - 2, top, 2, h, Gold);

            var hit = Box(left, top, w, h, Ink);
            hit.color = Color.clear;
            Link(hit, () =>
            {
                if (session != practice || step != session.Step || target == null) return;
                target.GetComponent<Button>().onClick.Invoke();
                session.Next(step);
                ShowLesson();
            });
            int x = left >= 460 ? 22 : Width - 454;
            int y = Math.Clamp((int)((top + bottom) * .5f) - 67, 74, Height - 163);
            if (x < right && x + 432 > left) y = bottom < Height / 2 ? 304 : 60;
            if (step is Lesson.PayShips or Lesson.ConfirmLine or Lesson.ConfirmExtension or Lesson.BackFromTrack)
                y = 94;
            if (step == Lesson.BackFromStation) { x = 506; y = 170; }
            DrawCue(step, x, y);
        }
        finally { board = root; }
    }

    private void Shade(float x, float y, float w, float h)
    {
        // Keep the figures legible when the lesson asks the player to compare
        // a quote or read facility effects. Only the gold frame accepts input.
        bool reading = practice.Step is Lesson.PayShips or Lesson.ConfirmClasses or Lesson.ConfirmLine
            or Lesson.ConfirmExtension or Lesson.CancelUpgrade or Lesson.BackFromTrack or Lesson.BackFromStation
            or Lesson.ConfirmHome or Lesson.ConfirmHousing or Lesson.ConfirmMine or Lesson.ConfirmRefinery;
        var mask = Box(x, y, w, h, Ink);
        mask.color = new Color(.01f, .035f, .085f, reading ? .32f : .72f);
        mask.raycastTarget = true;
    }

    private void DrawCue(Lesson step, int x, int y)
    {
        const int width = 432;
        int chapter = Tutorial.Chapter(step);
        Surface(x, y, width, 143, 0x21415E);
        Box(x + 2, y + 10, 3, 123, Gold);
        Label(x + 19, y + 9, 276, 32, $"{Tr("免费演练")}   {chapter}/8    {Tutorial.Topic(chapter)}", Gold, 17);
        Button(x + 301, y + 10, 116, 28, step == Lesson.Fleet ? Tr("跳过教程") : Tr("退出演练"), LeavePractice, Grid, White, 14);
        for (int i = 0; i < 8; i++) Box(x + 19 + i * 50, y + 48, 46, 3, i < chapter ? Teal : Planned);
        Label(x + 19, y + 57, 397, 74, Tutorial.Tip(step), White, 17);
    }

    private void DrawPracticeSummary(Tutorial session)
    {
        Shade(0, 0, Width, Height);
        bool result = session.Step == Lesson.Results;
        Surface(145, 50, 670, 385, 0x173454);
        Label(173, 68, 614, 41, $"{Tr("免费演练")}   8/8    {Tutorial.Topic(8)}", Gold, 23);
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
                    : Fmt($"岗位  {before.Jobs:N0} → {after.Jobs:N0}"), White, 17);
                Label(x + 15, 257, 270, 30, Fmt($"出租 {plot.Occupancy}%   日净租 +{ledger.Land.DistrictRent(id)}"), Teal, 16);
            }
            Outcome(Tutorial.Home, 173, Tr("新希望 · 住宅"));
            Outcome(Tutorial.Mine, 488, Tr("赤岩 · 精炼厂"));
            int paid = 0;
            foreach (var report in ledger.History.Days) paid += report.Paid;
            Label(173, 312, 614, 37, Fmt($"七晚合计入账 +{paid:N0} 点"), Teal, 20);
            Button(576, 368, 211, 42, Tr("返回公司"), LeavePractice, Teal, Ink, 17);
        }
        else
        {
            Picture(TransitArt.Building(Use.Housing), 230, 172, 125);
            Picture(TransitArt.Building(Use.Refinery), 605, 172, 125);
            Box(370, 243, 216, 3, Blue);
            Picture(TransitArt.ShipStart, 406, 199, 74);
            Label(173, 308, 614, 37, Tr("新希望 · 住宅") + "     /     " + Tr("赤岩 · 精炼厂"), Teal, 18, TextAlignmentOptions.Midline);
            Button(576, 368, 211, 42, Tr("模拟一周"), () =>
            {
                if (practice != session || session.Step != Lesson.Settle) return;
                session.SimulateWeek();
                Draw();
                ShowLesson();
            }, Teal, Ink, 17);
            Button(655, 74, 132, 28, Tr("退出演练"), LeavePractice, Grid, White, 14);
        }
        Label(173, 368, 389, 42, Tr("练习金与资产不会带回公司。"), Dim, 15);
    }
}
