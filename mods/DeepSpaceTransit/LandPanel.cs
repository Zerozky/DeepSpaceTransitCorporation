using System;
using System.Collections;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private int parcel;
    private enum StationDetail { Overview, City, Estate }
    private StationDetail stationDetail;

    private void ResetStationDetail()
    {
        if (stationDetail == StationDetail.Estate) refreshBudget = null;
        stationDetail = StationDetail.Overview;
        parcel = 0;
    }

    private void RefreshStationDetail()
    {
        if (refreshSelection != null) refreshSelection();
        else Draw();
    }

    private void BackToStation()
    {
        ResetStationDetail();
        RefreshStationDetail();
    }

    private void OpenCityDetail(int id)
    {
        station = id;
        stationDetail = StationDetail.City;
        RefreshStationDetail();
    }

    private void OpenEstateDetail(int id)
    {
        station = id;
        stationDetail = StationDetail.Estate;
        parcel = 0;
        RefreshStationDetail();
    }

    private bool DrawStationDetail()
    {
        if (stationDetail == StationDetail.Overview) return false;
        if (stationDetail == StationDetail.City)
        {
            DrawCityDetails(station, RefreshStationDetail, true);
            return true;
        }
        Label(650, 55, 199, 28, Fmt($"{Network.Stations[station].Short} · 区位租金 {ledger.Land.RentRate(station)}%"), White, 16);
        IconButton(TransitGlyph.Back, 856, 55, 82, 28, Tr("返回车站"), BackToStation, Tile, Blue, 13);
        DrawParcels(true);
        DrawProperty(true);
        return true;
    }

    private const int DistrictColumns = 6, DistrictsPerPage = DistrictColumns * 3;

    private void SelectDistrict(int id, int plot = 0)
    {
        station = id;
        landPage = id / DistrictsPerPage;
        route = -1;
        parcel = plot;
        page = Page.Land;
        Draw();
    }

    private void DrawEstate(string notice)
    {
        var land = ledger.Land;
        var area = traffic.Areas[station];
        if (parcel >= Estate.Count(station)) parcel = 0;
        int owned = 0;
        Pager(506, 54, landPage, (Network.Stations.Length + DistrictsPerPage - 1) / DistrictsPerPage, p => { landPage = p; Draw(); });
        Label(506, 86, 124, 28, Fmt($"本站 {Estate.Count(station)} 宗地"), Gold, 15, TMPro.TextAlignmentOptions.Midline);
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            int id = i, local = 0;
            for (int j = 0; j < Estate.Count(i); j++)
                if (land.Plots[Estate.PlotId(i, j)].Owned) local++;
            owned += local;
            if (i / DistrictsPerPage != landPage) continue;
            string label = Network.Stations[i].Short + (local > 0 ? $"  {local}" : "");
            int x = 12 + i % DistrictColumns * 82, y = 50 + i % DistrictsPerPage / DistrictColumns * 24;
            Button(x, y, 79, 22, label, () => SelectDistrict(id),
                   i == station ? Blue : Tile, i == station ? Ink : local > 0 ? Teal : White, 13);
            if (Specialty.At(i) != null) Box(x, y + 1, 3, 20, Gold);
        }
        LabeledValue(15, 123, 98, Tr("地价"), $"{land.LandPrice(station)}", Gold);
        LabeledValue(121, 123, 123, Tr("人口"), $"{area.Population:N0}", Residents);
        LabeledValue(252, 123, 123, Tr("岗位"), $"{area.Jobs:N0}", Seats);
        LabeledValue(383, 123, 98, Tr("繁荣"), $"{area.Prosperity}", White);
        LabeledValue(489, 123, 132, Tr("地产净租"), Signed(land.DistrictRent(station)), Rent);
        DrawParcels(false);
        Label(14, 386, 610, 26, Fmt($"全公司   持有 {owned} 块    今晚净租 +{traffic.Rent:N0}    累计净租 +{land.TotalRent:N0}"), Rent);
        Label(14, 414, 610, 24, notice.Length > 0 ? notice : Fmt($"区位租金 {land.RentRate(station)}% / 上限 {Estate.MaxRentRate(station)}%"), notice.Length > 0 ? Gold : Dim, 15);
        DrawProperty(false);
        IconButton(TransitGlyph.Network, 654, 388, 280, 36, Tr("查看本站航线"), () =>
        {
            Locate(station);
        });
    }

    private void DrawParcels(bool compact)
    {
        int left = compact ? 649 : 10, top = compact ? 89 : 155;
        int width = compact ? 58 : 124, height = compact ? 41 : 76;
        var land = ledger.Land;
        int rate = land.RentRate(station);
        Box(left, top, width * 5, height * 3, Ink);
        // The tracks are underneath the parcels. Only reserved cells show them.
        int cx = left + width * 5 / 2, cy = top + height * 3 / 2;
        for (int d = -3; d <= 3; d += 6)
        {
            Box(cx + d - 1, top, 2, height * 3, Planned);
            Box(left, cy + d - 1, width * 5, 2, Planned);
        }
        Glow(cx, cy, width * 1.4f, height, 0x236775);
        StationScene(TransitArt.Station(station, traffic.Areas[station].Level), cx, cy + (compact ? 18 : 26),
            width, compact ? 39 : 59);
        if (!compact)
            Label(cx - width / 2, cy + 20, width, 18, Network.Stations[station].StopName, Blue, 14, TMPro.TextAlignmentOptions.Midline);
        for (int j = 0; j < Estate.Count(station); j++)
        {
            int slot = j, id = Estate.PlotId(station, j), cell = Estate.Cell(station, j);
            int x = left + cell % 5 * width, y = top + cell / 5 * height;
            var plot = land.Plots[id];
            int tint = plot.Remaining > 0 ? Gold : plot.Owned ? Teal : Dim;
            var tile = Box(x + 1, y + 1, width - 2, height - 2, j == parcel ? 0x205278 : Panel);
            Link(tile, () =>
            {
                parcel = slot;
                if (compact) RefreshStationDetail();
                else Draw();
            });
            if (j == parcel) Box(x + 2, y + height - 3, width - 4, 2, Blue);
            int size = compact ? 39 : 74;
            bool vacant = plot.Use == Use.Land;
            if (vacant) size = compact ? 50 : 82;
            int center = x + (compact ? 31 : 38);
            int bottom = y + height - (vacant ? (compact ? 6 : 13) : 1);
            if (!Picture(TransitArt.Property(plot), center - size / 2, bottom - size, size))
                Glyph(plot.Remaining > 0 ? TransitGlyph.Crane : PropertyGlyph(plot.Use),
                      center - 12, y + height / 2 - 12, 24, tint);
            Label(x + 4, y + 1, 14, 17, ((char)('A' + j)).ToString(), tint, 13);
            if (compact) continue;
            string name = plot.Use switch
            {
                Use.Mall => Tr("综合体"), Use.Shop => Tr("商铺"), Use.Office => Tr("办公"), _ => plot.Project.Name
            };
            string status = plot.Remaining > 0 ? Fmt($"余{plot.Remaining}晚") : !plot.Owned ? Fmt($"售{land.Value(id)}") :
                plot.Complete ? Fmt($"租+{plot.Project.NetAt(plot.Occupancy, rate)}") : Tr("自有");
            void Note(int dy, string text, int color) =>
                Label(x + 70, y + dy, 53, 19, text, color, 13, TMPro.TextAlignmentOptions.Midline);
            Note(8, name, White);
            Note(28, status, plot.Owned && plot.Complete ? Rent : plot.Owned ? tint : Gold);
            Note(48, plot.Complete ? $"{plot.Occupancy}%" : plot.Remaining > 0 ? Tr("施工中") : plot.Owned ? Tr("可开发") : Tr("可购入"), Dim);
        }
    }

    private delegate void ReviewProperty(string text, Action transaction, Use? project = null, Demolition clear = null, OpeningForecast? opening = null);

    private void DrawProperty(bool compact)
    {
        // The selected parcel owns the quote, even in the full estate view.
        // Replacing this region drops the quote and its confirmation together.
        string order = "";
        Action accept = null, refreshOffer = null;
        Use? target = null;
        Demolition demolition = null;
        OpeningForecast? preview = null;
        refreshBudget = null;
        void Review(string text, Action transaction, Use? project, Demolition clear, OpeningForecast? opening)
        {
            order = text;
            accept = transaction;
            target = project;
            demolition = clear;
            preview = opening;
            refreshBudget = accept == null && !target.HasValue ? null : () => Draw(notice: Tr("余额已变化，请重新确认交易。"));
            refreshOffer();
        }
        refreshOffer = CaptureRegion(() => RenderProperty(compact, order, accept, target, demolition, preview, Review));
    }

    private void RenderProperty(bool compact, string order, Action accept, Use? target, Demolition clearing, OpeningForecast? preview, ReviewProperty review)
    {
        int selected = Estate.PlotId(station, parcel);
        bool teach = compact && parcel == 0 && (station == Tutorial.Home || station == Tutorial.Mine);
        var land = ledger.Land;
        var p = land.Plots[selected];
        int rate = land.RentRate(station);
        int price = land.Value(selected), sale = land.Sale(selected);
        if (!compact)
        {
            Label(654, 54, 280, 26, Network.Stations[station].Name, White, 18);
            Glow(794, 142, 290, 160, 0x17435E);
            int size = p.Use == Use.Land ? 206 : p.Remaining > 0 || p.Use == Use.Office || p.Use == Use.Hotel ? 118 : 139;
            if (!Picture(TransitArt.Property(p), 794 - size / 2, 188 - size, size))
                Skyline(760, 114, p, p.Remaining > 0 ? Gold : p.Owned ? Teal : Dim);
            if (p.Complete) Glyph(TransitGlyph.Spark, 855, 96, 16, Gold);
        }
        int top = compact ? 214 : 188;
        if (accept == null)
        {
            var guidance = Box(650, top, 287, 22, Grid);
            Label(654, top, 280, 22, Estate.Guidance(station), Specialty.At(station) == null ? Teal : Gold, 13);
            if (teach) TeachNote(station == Tutorial.Home ? Lesson.BuildHome : Lesson.BuildMine, guidance);
            Label(654, top + 22, 284, 23, Fmt($"{(char)('A' + parcel)}  {p.Project.Name}    {(p.Owned ? Tr("自有") : Tr("待售"))}    地价 {land.LandPrice(station)}"), White, 15);
        }
        int y = top + 45;
        if (target.HasValue && accept == null)
        {
            Label(654, y, 280, 35, order, White);
            var pending = Label(654, y + 39, 280, 42, Tr("正在估算竣工后的客流与租金…"), Teal, 15);
            Button(838, y + 110, 96, 36, Tr("取消"), () => review("", null));
            StartCoroutine(EstimateProject(view, selected, target.Value, order, review, pending.gameObject));
            return;
        }
        if (accept != null)
        {
            int quotedCash = balance;
            bool demolition = clearing != null;
            var details = Box(650, top, 287, 151, Grid);
            PropertyReceipt(top, order, p, rate, price, sale, target, clearing, preview);
            var confirm = Button(654, y + 110, 176, 36, demolition ? Tr("确认拆除") : Tr("确认交易"), () =>
            {
                if (balance != quotedCash || !InLesson && PlayerStore.Instance.GetCash() != quotedCash)
                {
                    Draw(notice: Tr("余额已变化，请重新确认交易。"));
                    return;
                }
                Act(accept);
            }, demolition ? Coral : Gold, Ink);
            if (teach && target.HasValue)
            {
                bool home = station == Tutorial.Home;
                var step = target == Use.Land ? (home ? Lesson.ConfirmHome : Lesson.ConfirmMine) :
                    (home ? Lesson.ConfirmHousing : Lesson.ConfirmRefinery);
                TeachTarget(step, confirm.background);
                TeachNote(step, details);
            }
            Button(838, y + 110, 96, 36, Tr("取消"), () => review("", null));
            return;
        }
        if (p.Complete)
        {
            LabeledValue(654, y, 127, Tr("出租率"), p.Occupancy + "%", Rent);
            LabeledValue(799, y, 134, Tr("估值"), $"{price:N0}", Gold);
            Box(654, y + 31, 280, 5, Tile);
            Box(654, y + 31, p.Occupancy * 2.8f, 5, Rent);
            int net = p.Project.NetAt(p.Occupancy, rate);
            int gross = p.Project.GrossAt(p.Occupancy, rate);
            LabeledValue(654, y + 37, 127, Tr("租金"), Signed(gross), Rent, 23);
            LabeledValue(799, y + 37, 134, Tr("维护"), Signed(-p.Project.MaintenanceAt(gross)), Cost, 23);
            LabeledValue(654, y + 60, 279, Tr("本栋净租"), Signed(net), Rent, 24);
            if (p.Use == Use.Housing)
            {
                var area = traffic.Areas[station];
                int without = land.Region.Towns[station].HousingCapacity(station, area.Supply[(int)Use.Housing] - 1);
                Label(654, y + 84, 280, 22,
                    Fmt($"住房 +{area.Housing - without:N0}    全站近七晚人口 {Signed(land.Region.Trend(station).population)}"), Residents, 14);
            }
            else Label(654, y + 84, 280, 22, Effect(p.Use, p.Occupancy), Seats, 14);
        }
        else if (p.Remaining > 0)
        {
            Label(654, y, 280, 30, Fmt($"施工中    剩余 {p.Remaining} 晚"), Gold, 18);
            Label(654, y + 34, 280, 28, Fmt($"现区位满租净额 +{p.Project.NetAt(100, rate)} / 日"), Rent);
            Label(654, y + 66, 280, 26, Tr("施工期间无租金，不能转售。"), Dim);
        }
        else if (p.Owned)
        {
            // Longer Latin and Cyrillic names need two lines alongside the icon.
            bool grid = !Words.Chinese;
            int step = grid ? 94 : Specialty.At(station) == null ? 57 : 47;
            int shown = 0;
            for (int i = 1; i < Estate.Catalog.Length; i++)
            {
                var use = (Use)i;
                if (!Specialty.Available(station, use)) continue;
                var project = Estate.Catalog[i];
                string name = Fmt($"{project.Name}    {project.Cost} 点    {project.Nights} 晚");
                int px = 654 + (grid ? shown % 3 : shown) * step, w = step - 3;
                int py = grid ? y + shown / 3 * 53 : y;
                shown++;
                bool suited = Estate.Recommended(station, use);
                int tint = use > Use.Shop ? Gold : suited ? Teal : White;
                var tile = Box(px, py, w, grid ? 49 : 102, use > Use.Shop ? 0x53442A : suited ? 0x175250 : Tile);
                if (suited)
                {
                    int ribbon = grid ? 14 : 17;
                    Box(px, py, w, ribbon, tint);
                    Label(px + 1, py, w - 2, ribbon, Tr("推荐"), Ink, grid ? 11 : 13, TMPro.TextAlignmentOptions.Midline);
                }
                Link(tile, () =>
                {
                    if (InLesson)
                    {
                        // The fixed two-link exercise fits in one click.
                        OpeningForecast opening;
                        while (!view.TryOpening(selected, use, out opening)) { }
                        ReviewProject(selected, use, name, opening, review);
                    }
                    else review(name, null, use);
                });
                if (teach && use == (station == Tutorial.Home ? Use.Housing : Use.Refinery))
                    TeachTarget(station == Tutorial.Home ? Lesson.BuildHome : Lesson.BuildMine, tile);
                int thumb = grid ? 31 : suited ? 36 : w;
                int iconX = grid ? px : px + (w - thumb) / 2;
                int iconY = py + (grid ? suited ? 16 : 9 : 53 - thumb);
                if (!Picture(TransitArt.Building(use), iconX, iconY, thumb))
                    Glyph(PropertyGlyph(use), iconX + (thumb - 30) / 2, iconY + (thumb - 30) / 2, 30, Blue);
                string caption = use == Use.Mall ? Tr("综合体") : use == Use.Shop ? Tr("商铺") : project.Name;
                int tx = grid ? px + 31 : px;
                int tw = grid ? w - 33 : w;
                int nameTop = grid ? suited ? 14 : 1 : 54;
                Label(tx, py + nameTop, tw, grid ? 33 - nameTop : 21, caption, tint,
                    grid || use > Use.Shop ? 11 : 13, TMPro.TextAlignmentOptions.Midline);
                Label(tx, py + (grid ? 33 : 75), tw, grid ? 16 : 21, Fmt($"{project.Cost}点"), Gold, 13, TMPro.TextAlignmentOptions.Midline);
            }
        }
        else
        {
            Label(654, y + 6, 280, 30, Tr("购地后可建设    工期 1 至 3 晚"), White, 15);
            if (Specialty.At(station) is Specialty spec)
                Label(654, y + 41, 280, 54, spec.Upgrade.Name + "\n" + spec.Upgrade.Effect, Gold, 14);
            else if (Estate.CommercialCenter(station))
                Label(654, y + 41, 280, 54, Tr("商圈住宅较难出租，优先建办公楼和综合体。\n可沿通勤线路到郊区建住宅。"), Dim, 14);
            else
                Label(654, y + 41, 280, 54, Tr("郊区地价低，宜沿线建住宅。\n通勤顺畅才易迁入，客流增长还需运力。"), Dim, 14);
        }
        bool canClear = p.Complete && p.Owned && !InLesson;
        int width = compact || canClear ? 163 : 280;
        if (compact)
            Button(canClear ? 654 : 824, y + (canClear ? 150 : 110), canClear ? 280 : 110, canClear ? 26 : 36,
                Tr("查看全部地产"), () => SelectDistrict(station, parcel), Tile, Blue, 14);
        if (!p.Owned)
        {
            var buy = Button(654, y + 110, width, 36, compact ? Fmt($"购入  {price:N0} 点") : Fmt($"购入  /  {price} 信用点"),
                () => review(Phrase(Tr("购入"), p.Project.Name), () => BuyPlot(selected, price), Use.Land), Gold, Ink);
            if (teach && !p.Complete) TeachTarget(station == Tutorial.Home ? Lesson.BuyHome : Lesson.BuyMine, buy.background);
        }
        else if (p.Remaining == 0 && !InLesson)
            Button(654, y + 110, width, 36, compact || canClear ? Fmt($"转售  +{sale:N0} 点") : Fmt($"转售  /  到手 {sale} 信用点"),
                () => review(Phrase(Tr("转售"), p.Project.Name), () => Ledger.Sell(selected, sale)), Gold, Ink);
        if (canClear)
            Button(824, y + 110, 110, 36, Tr("拆除"), () =>
            {
                Demolition proposal;
                try { proposal = new Demolition(ledger, day, selected); }
                catch (InvalidOperationException ex) { Draw(notice: ex.Message); return; }
                review(Phrase(Tr("拆除"), p.Project.Name), () => Ledger.Demolish(proposal), clear: proposal);
            }, Grid, Coral, 15);
    }

    private IEnumerator EstimateProject(Forecast source, int id, Use use, string title, ReviewProperty review,
                                        UnityEngine.GameObject pending)
    {
        // Cancelling or replacing the selection destroys the pending label.
        // A stale calculation can never reinstate its confirmation button.
        yield return null;
        while (window != null && view == source && pending != null && pending.activeInHierarchy)
        {
            try
            {
                if (source.TryOpening(id, use, out var opening))
                {
                    ReviewProject(id, use, title, opening, review);
                    yield break;
                }
            }
            catch (Exception ex) { log.Warning(ex.Message); Draw(notice: ex.Message); yield break; }
            yield return null;
        }
    }

    private void ReviewProject(int id, Use use, string title, OpeningForecast opening, ReviewProperty review) =>
        review(title, () => DevelopPlot(id, use), use, opening: opening);

    private void PropertyReceipt(int top, string title, Plot plot, int rate, int price, int sale,
        Use? target, Demolition clearing, OpeningForecast? forecast)
    {
        void Pair(int row, string label, string amount, int tone, string other, string value, int color)
        {
            int y = top + row;
            LabeledValue(657, y, 128, label, amount, tone);
            Box(794, y + 5, 1, 16, Tile);
            LabeledValue(803, y, 127, other, value, color);
        }

        if (forecast is OpeningForecast opening)
        {
            Label(657, top, 274, 28, title, Gold, 16);
            Pair(29, Tr("首日出租"), opening.Occupancy + "%", Rent, Tr("本栋净租"), Signed(opening.NetRent), Rent);
            bool home = target == Use.Housing;
            int jobs = District.Contribution(target.Value, opening.Occupancy).jobs;
            Pair(55, home ? Tr("住房容量") : Tr("岗位"), Signed(home ? opening.Housing : jobs), home ? Residents : Seats,
                Tr("人口"), Signed(opening.Residents), opening.Residents == 0 ? Dim : Residents);
            Box(657, top + 85, 273, 1, Tile);
            Label(657, top + 89, 273, 25, Tr("首日较空地"), White, 14);
            Pair(116, Tr("全网送达"), Signed(opening.Trips), opening.Trips == 0 ? Dim : Riders,
                Tr("入账"), Signed(opening.Payout), opening.Payout == 0 ? Dim : Income);
            return;
        }

        bool buy = target == Use.Land;
        int amount = clearing != null ? -clearing.Cost : buy ? -price : sale;
        long left = (long)balance + amount;
        Label(657, top + 1, 270, 29, title, White, 16);
        LabeledValue(657, top + 31, 273, clearing != null ? Tr("拆除费") : buy ? Tr("购入") : Tr("转售") + " 85%",
            Signed(amount), Gold);
        int net = plot.Project.NetAt(plot.Occupancy, rate);
        Pair(58, Tr("交易后余额"), $"{left:N0}", left < 0 ? Coral : Gold,
            Tr("本栋净租"), Signed(buy ? net : -net), net == 0 ? Dim : Rent);
        Box(657, top + 87, 273, 1, Tile);
        if (clearing != null)
        {
            if (plot.Use == Use.Housing)
                Pair(88, Tr("住房容量"), Signed(-clearing.CapacityLoss), Residents, Tr("迁出"), $"{clearing.Displaced:N0}", Coral);
            else
                Label(657, top + 88, 273, 26, Tr("失去以下贡献") + "  " + Effect(plot.Use, plot.Occupancy), Cost, 13);
            Label(657, top + 114, 273, 34, Tr("保留土地，可重建。建造费不退。"), Dim, 13);
        }
        else
            Label(657, top + 91, 273, 54, buy ? Estate.Guidance(station) : Tr("转售后土地和建筑一并交给买家。"), Dim, 14);
    }

    private static string Effect(Use use, int occ)
    {
        var value = District.Contribution(use, occ);
        return use switch
        {
            Use.Shop or Use.Mall or Use.Arcade or Use.Lab => Fmt($"岗位 +{value.jobs:N0}    繁荣 +{value.prosperity}"),
            Use.Hotel or Use.Resort => Fmt($"岗位 +{value.jobs:N0}    旅游吸引力 +{value.visitors}"),
            _ => Fmt($"岗位 +{value.jobs:N0}")
        };
    }

    // Modular pixel silhouettes, drawn in the same coordinates as the map.
    private void Skyline(int x, int y, Plot plot, int color)
    {
        Box(x, y + 55, 68, 4, color);
        if (plot.Remaining > 0)
        {
            Box(x + 14, y + 6, 5, 49, Gold);
            Box(x + 4, y + 6, 58, 5, Gold);
            Box(x + 48, y + 11, 2, 22, Gold);
            Box(x + 40, y + 33, 18, 9, Planned);
        }
        else if (!plot.Complete)
        {
            for (int i = 0; i < 3; i++)
            {
                int left = x + 5 + 21 * i, top = y + (i == 1 ? 15 : 26);
                Box(left + 6, top + 10, 4, y + 45 - top, Planned);
                Box(left, top, 16, 18, 0x459B89);
                Box(left, top, 7, 7, Teal);
            }
        }
        else
        {
            void Tower(int left, int width, int rows)
            {
                int height = 8 + 10 * rows;
                Box(x + left, y + 55 - height, width, height, color);
                for (int row = 0; row < rows; row++)
                    Box(x + left + 4, y + 43 - row * 10, width - 8, 5, Ink);
            }
            if (plot.Use == Use.Housing) { Tower(4, 26, 3); Tower(34, 28, 2); }
            if (plot.Use == Use.Office) { Tower(7, 30, 4); Tower(39, 22, 2); Box(x + 15, y, 4, 8, Blue); }
            if (plot.Use == Use.Shop) Tower(7, 52, 1);
            if (plot.Use == Use.Mall) { Tower(3, 62, 2); Box(x + 9, y + 19, 50, 8, Gold); }
            if (plot.Use == Use.Hotel) { Tower(15, 38, 4); Box(x + 6, y + 44, 56, 6, Gold); }
        }
    }
}
