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
        Label(14, 122, 610, 28, Fmt($"地价 {land.LandPrice(station)}    人口 {area.Population:N0}    岗位 {area.Jobs:N0}    繁荣 {area.Prosperity}    本区日净租 +{land.DistrictRent(station):N0}"), White, 15);
        DrawParcels(false);
        Label(14, 386, 610, 26, Fmt($"全公司   持有 {owned} 块    今晚净租 +{traffic.Rent:N0}    累计净租 +{land.TotalRent:N0}"), Teal);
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
            Note(28, status, tint);
            Note(48, plot.Complete ? $"{plot.Occupancy}%" : plot.Remaining > 0 ? Tr("施工中") : plot.Owned ? Tr("可开发") : Tr("可购入"), Dim);
        }
    }

    private delegate void ReviewProperty(string text, Action transaction, Use? project = null, bool clear = false);

    private void DrawProperty(bool compact)
    {
        // The selected parcel owns the quote, even in the full estate view.
        // Replacing this region drops the quote and its confirmation together.
        string order = "";
        Action accept = null, refreshOffer = null;
        Use? target = null;
        bool demolition = false;
        refreshBudget = null;
        void Review(string text, Action transaction, Use? project, bool clear)
        {
            order = text;
            accept = transaction;
            target = project;
            demolition = clear;
            refreshBudget = accept == null && !target.HasValue ? null : () => Draw(notice: Tr("余额已变化，请重新确认交易。"));
            refreshOffer();
        }
        refreshOffer = CaptureRegion(() => RenderProperty(compact, order, accept, target, demolition, Review));
    }

    private void RenderProperty(bool compact, string order, Action accept, Use? target, bool demolition, ReviewProperty review)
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
        var guidance = Box(650, top, 287, 22, Grid);
        Label(654, top, 280, 22, Estate.Guidance(station), Specialty.At(station) == null ? Teal : Gold, 13);
        if (teach) TeachNote(station == Tutorial.Home ? Lesson.BuildHome : Lesson.BuildMine, guidance);
        Label(654, top + 22, 284, 23, Fmt($"{(char)('A' + parcel)}  {p.Project.Name}    {(p.Owned ? Tr("自有") : Tr("待售"))}    地价 {land.LandPrice(station)}"), White, 15);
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
            var details = Label(654, y, 280, 106, order, demolition ? Coral : White, 13);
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
            Label(654, y, 280, 26, Fmt($"出租率 {p.Occupancy}%    估值 {price} 信用点"), Blue);
            Box(654, y + 31, 280, 5, Tile);
            Box(654, y + 31, p.Occupancy * 2.8f, 5, Teal);
            int net = p.Project.NetAt(p.Occupancy, rate);
            int bonus = net - p.Project.NetAt(p.Occupancy, Estate.BaseRentRate);
            Label(654, y + 38, 280, 24, Fmt($"租金 {p.Project.GrossAt(p.Occupancy, rate)}    维护 {p.Project.Upkeep}    日净租 +{net}"), Teal);
            Label(654, y + 62, 280, 22, Fmt($"区位额外日净租 +{bonus}    上限 {Estate.MaxRentRate(station)}%"), Gold, 15);
            if (p.Use == Use.Housing)
            {
                var area = traffic.Areas[station];
                int without = land.Region.Towns[station].HousingCapacity(station, area.Supply[(int)Use.Housing] - 1);
                Label(654, y + 84, 280, 22,
                    Fmt($"住房 +{area.Housing - without:N0}    全站近七晚人口 {Signed(land.Region.Trend(station).population)}"), Blue, 14);
            }
            else Label(654, y + 84, 280, 22, Effect(p.Use, p.Occupancy), Blue, 14);
        }
        else if (p.Remaining > 0)
        {
            Label(654, y, 280, 30, Fmt($"施工中    剩余 {p.Remaining} 晚"), Gold, 18);
            Label(654, y + 34, 280, 28, Fmt($"现区位满租净额 +{p.Project.NetAt(100, rate)} / 日"));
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
            Label(654, y, 280, 24, Tr("购地后可建设    工期 1 至 3 晚"), Blue, 15);
            if (Specialty.At(station) is Specialty spec)
                Label(654, y + 24, 280, 34, spec.Upgrade.Name + "\n" + spec.Upgrade.Effect, Gold, 13);
            else
                Label(654, y + 24, 280, 23, Tr("同类越多，越难招租。民间项目也会竞争。"), Dim, 13);
            bool commercial = Estate.CommercialCenter(station);
            Label(654, y + 59, 280, 46, commercial ? Tr("商圈住宅较难出租，优先建办公楼和综合体。\n可沿通勤线路到郊区建住宅。")
                : Tr("郊区地价低，宜沿线建住宅。\n通勤顺畅才易迁入，客流增长还需运力。"), commercial ? Gold : Teal, 13);
        }
        bool canClear = p.Complete && p.Owned && !InLesson;
        int width = compact || canClear ? 163 : 280;
        if (compact)
            Button(canClear ? 654 : 824, y + (canClear ? 150 : 110), canClear ? 280 : 110, canClear ? 26 : 36,
                Tr("查看全部地产"), () => SelectDistrict(station, parcel), Tile, Blue, 14);
        if (!p.Owned)
        {
            var buy = Button(654, y + 110, width, 36, compact ? Fmt($"购入  {price:N0} 点") : Fmt($"购入  /  {price} 信用点"),
                () => review(Fmt($"购入{p.Project.Name}，扣除 {price} 信用点\n交易后余额 {balance - price:N0}"),
                    () => BuyPlot(selected, price), Use.Land), Teal, Ink);
            if (teach && !p.Complete) TeachTarget(station == Tutorial.Home ? Lesson.BuyHome : Lesson.BuyMine, buy.background);
        }
        else if (p.Remaining == 0 && !InLesson)
            Button(654, y + 110, width, 36, compact || canClear ? Fmt($"转售  +{sale:N0} 点") : Fmt($"转售  /  到手 {sale} 信用点"),
                () => review(Fmt($"按估值的 85% 转售，入账 {sale} 点\n原有建筑保留，租金归新业主。"),
                    () => Ledger.Sell(selected, sale)), Gold, Ink);
        if (canClear)
            Button(824, y + 110, 110, 36, Tr("拆除"), () =>
            {
                Demolition proposal;
                try { proposal = new Demolition(ledger, day, selected); }
                catch (InvalidOperationException ex) { Draw(notice: ex.Message); return; }
                int lost = p.Project.NetAt(p.Occupancy, rate);
                string impact = p.Use == Use.Housing
                    ? Fmt($"住房容量减少 {proposal.CapacityLoss:N0}，迁出 {proposal.Displaced:N0} 人")
                    : Fmt($"失去以下贡献\n{Effect(p.Use, p.Occupancy)}");
                review(Fmt($"拆除{p.Project.Name}，扣 {proposal.Cost} 点。建造费不退。\n保留土地，可重建。日净租减少 {lost}。") +
                    "\n" + impact, () => Ledger.Demolish(proposal), clear: true);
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

    private void ReviewProject(int id, Use use, string title, OpeningForecast opening, ReviewProperty review)
    {
        int rate = ledger.Land.RentRate(Estate.StationOf(id));
        var project = Estate.Catalog[(int)use];
        string benefit = use == Use.Housing ? "\n" + Fmt($"住房容量 +{opening.Housing:N0}") : Tr("\n满租  ") + Effect(use, 100);
        review(title + benefit +
            Fmt($"\n满租日净 +{project.NetAt(100, rate)}    区位租金 {rate}%") +
            Fmt($"\n首日预计出租 {opening.Occupancy}%  本栋净租 +{opening.NetRent}") +
            Fmt($"\n较空地  本站人口 {Signed(opening.Residents)}\n全网送达 {Signed(opening.Trips)}  公司入账 {Signed(opening.Payout)}"),
            () => DevelopPlot(id, use), use);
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
