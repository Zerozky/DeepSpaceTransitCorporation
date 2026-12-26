using System;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private bool firstVisit;

    private void Navigate(Page target)
    {
        ResetStationDetail();
        draft = null;
        turns = null;
        adviceView = null;
        analysisOpen = false;
        reportOffset = 0;
        page = target;
        Draw();
    }

    private void QuoteFirstShip(int id)
    {
        ResetFleetSelection();
        page = Page.Fleet;
        fleetPage = FleetPage.Shop;
        fleetLine = id;
        fleetKind = 0;
        compareModels = false;
        BeginPurchase(0);
    }

    private int BusiestStop(Itinerary line)
    {
        int best = line.Path[0];
        foreach (int id in line.Path)
            if (traffic.Stops[id].Used > traffic.Stops[best].Used) best = id;
        return best;
    }

    private void DrawGuide()
    {
        var fleet = ledger.Fleet;
        var starter = Network.Routes[0];
        bool fresh = !Array.Exists(ledger.Lines, l => l.Built) && fleet.Routes.Count == 0;
        var waiting = fleet.Routes.Find(l => !l.Paused && !fleet.Ships.Exists(s => s.Line == l.Id));
        var active = fleet.Routes.Find(l => !l.Paused && fleet.Ships.Exists(s => s.Line == l.Id));
        var target = waiting ?? active;
        int district = active == null ? starter.A : BusiestStop(active);
        bool owned = Array.Exists(ledger.Land.Plots, p => p.Owned);
        int step = target == null ? 1 : waiting != null ? 2 : !owned ? 3 : 0;
        Button(755, 10, 139, 30, "进入航线星图", () => Navigate(Page.Map), Tile, Blue, 15);
        Label(22, 51, 580, 36, step == 0 ? "经营指南" : $"经营指南    建议先做第 {step} 步", White, 22);
        void Card(int number, TransitGlyph icon, string title, string detail, string action, Action open)
        {
            int y = 98 + (number - 1) * 114;
            bool next = number == step;
            Box(12, y, 612, 104, Panel);
            if (next) Box(12, y, 4, 104, Teal);
            Glow(100, y + 55, 176, 116, next ? 0x185560 : 0x193854);
            if (number == 1) StationScene(TransitArt.Station(2, 4), 100, y + 100, 168, 96);
            else if (number == 2)
            {
                if (!Picture(TransitArt.ShipStart, 0, y + 2, 100)) Glyph(icon, 70, y + 24, 56, Blue);
            }
            else if (!Picture(TransitArt.Building(Use.Housing), 41, y - 12, 118))
                Glyph(icon, 70, y + 24, 56, Blue);
            Label(190, y + 8, 254, 30, $"{number}    {title}", White, 19);
            Label(190, y + 39, 262, 60, detail, Dim, 14);
            if (open != null)
                Button(462, y + 32, 146, 40, action, open, next ? Teal : Tile, next ? Ink : Blue, 15);
        }
        Card(1, TransitGlyph.Build, "铺线路", fresh ?
            $"先连接{starter.Name}。可在星图上改站。\n核对右侧预算后再确认建设。" :
            $"已有 {fleet.Routes.Count} 条运营线路。\n选择相邻站点或让星图自动补齐路径。", fresh ? "试铺第一条线" : "查看运营线路", () =>
        {
            ResetFleetSelection();
            fleetPage = FleetPage.Routes;
            if (!fresh) { Navigate(Page.Fleet); return; }
            BeginItinerary();
            LinePlanning.Extend(draft, starter.A);
            LinePlanning.Extend(draft, starter.B);
            mapZoom = LocalZoom;
            mapOffset = FocusMap(starter.A);
            Draw();
        });
        Card(2, TransitGlyph.Purchase, "买飞船", target == null ?
            "先开通或恢复一条线路。\n配上第一艘普通船，就能沿途站站停。" :
            $"{target.Name}   ·   {(waiting == null ? "可增购" : "等待配船")}\n试算一艘小船，每天能多送多少人？",
            "试算一艘小船", target == null ? null : () => QuoteFirstShip(target.Id));
        Card(3, TransitGlyph.Develop, "开发地产", active == null ?
            "等有了稳定客流再买地。\n郊区适合住宅，枢纽适合商办和酒店。" :
            $"去{Network.Stations[district].Short}看看地块和适合的业态。\n持续运送乘客，城市发展会提高租金。",
            "查看沿线地块", active == null ? null : () => SelectDistrict(district));
        Box(638, 50, 312, 390, Panel);
        if (fresh)
        {
            int price = Fleet.Models[0].Price;
            Label(658, 73, 275, 34, "起步预算", Gold, 20);
            Label(658, 126, 275, 86, $"铺设一段航道      {starter.Cost} 点\n小型接驳船一艘    {price} 点", White);
            Label(658, 224, 275, 40, $"合计   {starter.Cost + price} 点", Teal, 23);
            Label(658, 283, 270, 130, "试铺和试算都不扣款。\n\n配好船后过夜结算，第二天在经营日报查看送达人数和收入。", Dim);
        }
        else
        {
            Label(658, 70, 270, 34, "今日全网预计", Gold, 20);
            Label(658, 119, 275, 48, $"送达   {(traffic.Dispatch ? traffic.Trips : 0):N0} 人", Teal, 22);
            Label(658, 172, 275, 62, $"入账   +{traffic.Payout:N0} 点\n其中地产净租   +{traffic.Rent:N0} 点", White);
            Label(658, 242, 270, 81, active == null ? "线路配船后，先看每天有多少人坐上了船。" :
                "客流集中在中间几站时，试试小交路。比较入账、送达人数和外围座位再决定。", Dim, 15);
            if (active != null)
                Button(657, 335, 272, 36, "查看运营分析", () =>
                {
                    ResetFleetSelection();
                    fleetLine = active.Id;
                    fleetPage = FleetPage.Routes;
                    page = Page.Fleet;
                    analysisOpen = true;
                    Draw();
                }, Tile, Blue);
            Button(657, 382, 272, 36, "查看经营日报", () => Navigate(Page.Report), Tile, Teal);
        }
        Label(18, 450, 917, 28, "可以随时从右上角打开指南。星图用滚轮缩放，按住空白处拖动，点击车站查看详情。", Dim, 14);
    }
}
