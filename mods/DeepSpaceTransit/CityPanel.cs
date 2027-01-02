using System;
using TMPro;
using UnityEngine;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private enum CitySort { People, Jobs, Trend, Prosperity }
    private CitySort citySort;
    private bool cityTable;
    private enum CityDetail { Analysis, Construction, Migration }
    private CityDetail cityDetail;

    private string Speciality(int id) => traffic.Areas[id].Focus switch
    {
        Use.Housing => Tr("通勤新城"), Use.Office => Tr("就业中心"), Use.Mall => Tr("商业中心"),
        Use.Hotel => Tr("旅游胜地"), _ => Specialty.At(id)?.Name ?? Network.Stations[id].Industry
    };

    private void DrawCities()
    {
        var region = ledger.Land.Region;
        var areas = traffic.Areas;
        int people = 0, jobs = 0, growth = 0, vitality = 0;
        int[] order = new int[areas.Length];
        for (int i = 0; i < areas.Length; i++)
        {
            order[i] = i;
            people += areas[i].Population;
            jobs += areas[i].Jobs;
            growth += region.Trend(i).population;
            vitality += areas[i].Prosperity;
        }
        bool history = region.Week.Count > 0;
        void Metric(int x, string name, string value, int color)
        {
            Surface(x, 52, 148, 58);
            Box(x, 52, 3, 58, color);
            Label(x + 12, 54, 134, 22, name, Dim, 14);
            Label(x + 12, 75, 134, 31, value, color, 21);
        }
        Metric(12, Tr("星系人口"), $"{people:N0}", Teal);
        Metric(167, Tr("就业岗位"), $"{jobs:N0}", Blue);
        Metric(322, Tr("近七日净增"), history ? Signed(growth) : "—", growth < 0 ? Coral : Teal);
        Metric(477, Tr("平均繁荣"), $"{(double)vitality / areas.Length:F1}", Gold);
        Action refreshDetails = null, refreshList = null;
        refreshDetails = CaptureRegion(() => DrawCityDetails(station, () => refreshDetails()));
        refreshList = CaptureRegion(() => DrawCityList(order, history, () => refreshList(), refreshDetails));
    }

    private const int CitiesPerPage = 12;

    private void DrawCityList(int[] order, bool history, Action refreshList, Action refreshDetails)
    {
        var region = ledger.Land.Region;
        var areas = traffic.Areas;
        int Value(int id) => citySort switch
        {
            CitySort.People => areas[id].Population, CitySort.Jobs => areas[id].Jobs,
            CitySort.Trend => region.Trend(id).population, _ => areas[id].Prosperity
        };
        Array.Sort(order, (a, b) => Value(a) == Value(b) ? a.CompareTo(b) : Value(b).CompareTo(Value(a)));
        void Sort(int x, int w, string name, CitySort mode) =>
            Button(x, 118, w, 26, name, () => { if (citySort != mode) { citySort = mode; cityPage = 0; refreshList(); } }, citySort == mode ? Teal : Tile,
                citySort == mode ? Ink : White, 14);
        Button(12, 118, 110, 26, cityTable ? Tr("切换到站景") : Tr("切换到表格"), () =>
        {
            cityTable = !cityTable;
            refreshList();
        }, Tile, Blue, 14);
        Sort(128, 92, Tr("人口"), CitySort.People);
        Sort(225, 92, Tr("岗位"), CitySort.Jobs);
        Sort(322, 88, Tr("七日净增"), CitySort.Trend);
        Sort(415, 67, Tr("繁荣"), CitySort.Prosperity);
        Label(500, 118, 125, 26, cityTable ? Tr("主导产业") : Tr("点站景看发展"), Dim, 14);
        Pager(500, 412, cityPage, (order.Length + CitiesPerPage - 1) / CitiesPerPage, p => { cityPage = p; refreshList(); });
        int start = cityPage * CitiesPerPage;
        for (int rank = start; rank < order.Length && rank < start + CitiesPerPage; rank++)
        {
            int id = order[rank], y = 146 + (rank - start) * 22;
            var area = areas[id];
            int delta = region.Trend(id).population;
            bool selected = id == station;
            void Select() { station = id; route = -1; refreshList(); refreshDetails(); }
            if (!cityTable)
            {
                int x = 12 + (rank - start) % 4 * 154;
                y = 148 + (rank - start) / 4 * 87;
                Link(Surface(x, y, 150, 83, selected ? 0x205278 : Panel), Select);
                if (selected) Glow(x + 75, y + 37, 156, 91, 0x418FB4);
                StationScene(TransitArt.Station(id, area.Level), x + 75, y + 60, 166, 57);
                Label(x + 5, y + 1, 32, 18, $"L{area.Level}", selected ? Gold : Blue, 12);
                Label(x + 9, y + 61, 67, 20, Network.Stations[id].Short, White, 14);
                string value = citySort == CitySort.Trend ? history ? Signed(delta) : "—" : Value(id).ToString("N0");
                Label(x + 68, y + 61, 73, 20, value, citySort == CitySort.Trend && delta < 0 ? Coral : Teal, 14,
                    TextAlignmentOptions.MidlineRight);
                continue;
            }
            Button(12, y, 613, 21, "", Select,
                selected ? Blue : rank % 2 == 0 ? Panel : Grid);
            int ink = selected ? Ink : White;
            Label(22, y, 98, 21, Network.Stations[id].Short + "  L" + area.Level, ink, 14);
            void Number(int x, int w, string value, int color) =>
                Label(x, y, w, 21, value, selected ? Ink : color, 14, TextAlignmentOptions.MidlineRight);
            Number(128, 80, $"{area.Population:N0}", Residents);
            Number(225, 80, $"{area.Jobs:N0}", Seats);
            Number(322, 76, history ? Signed(delta) : "—", delta != 0 ? Residents : Dim);
            Number(415, 53, area.Prosperity.ToString(), Gold);
            var glyph = DistrictGlyph(id, area.Focus);
            Glyph(glyph, 500, y + 4, 13, selected ? Ink : DistrictTint(glyph));
            Label(517, y, 101, 21, Speciality(id), selected ? Ink : Dim, 14);
        }
    }

    private void DrawCityDetails(int id, Action refreshDetails, bool embedded = false)
    {
        var region = ledger.Land.Region;
        var town = region.Towns[id];
        var area = traffic.Areas[id];
        var stationInfo = Network.Stations[id];
        var change = region.Trend(id);
        var score = new Outlook(traffic, id, ledger.Land.LandPrice(id), area);
        var stop = traffic.Stops[id];
        string state = ledger.Levels[id] == 0 ? Tr("新区待接通") : change.population < 0 ? Tr("人口流失") : change.population > 0 ? Tr("人口增长") :
            region.Week.Count == 0 ? Tr("待结算") : Tr("平稳");
        string title = $"{stationInfo.Short}   Lv.{area.Level}   {Cities.Titles[area.Level]}";
        var glyph = DistrictGlyph(id, area.Focus);
        Glyph(glyph, 652, 59, 22, DistrictTint(glyph));
        Label(682, 55, 256, 30, embedded ? title + "  ·  " + Speciality(id) : title, White, embedded ? 15 : 19);
        string baseIndustry = Specialty.At(id)?.Name ?? stationInfo.Industry;
        string industry = area.Focus == Use.Land ? baseIndustry : baseIndustry + " / " + Speciality(id);
        Label(652, 85, 286, 25, embedded ? Fmt($"人口 {area.Population:N0}   岗位 {area.Jobs:N0}   繁荣 {area.Prosperity}") :
            $"{Tr(stationInfo.Zone)} · {industry}   {state}", change.population < 0 ? Coral : Gold, 14);
        void Detail(int x, TransitGlyph icon, string name, CityDetail mode) =>
            IconButton(icon, x, 116, 90, 30, name, () => { if (cityDetail != mode) { cityDetail = mode; refreshDetails(); } },
                cityDetail == mode ? Teal : Tile, cityDetail == mode ? Ink : White);
        Detail(652, TransitGlyph.Riders, Tr("发展分析"), CityDetail.Analysis);
        Detail(748, TransitGlyph.Office, Tr("民间建设"), CityDetail.Construction);
        Detail(844, TransitGlyph.Population, Tr("人口趋势"), CityDetail.Migration);
        void Row(int y, string text, int color = White) => Label(652, y, 286, 24, text, color, 15);
        if (cityDetail == CityDetail.Migration) DrawMigration(id);
        else if (cityDetail == CityDetail.Construction)
        {
            Row(155, Fmt($"民间楼宇  {town.Buildings} / {town.BuildingLimit}    公司地块另计"), Blue);
            void Building(int x, Use use, string name, int count)
            {
                if (!Picture(TransitArt.Building(use), x, 177, 70))
                    Glyph(PropertyGlyph(use), x + 15, 197, 40, Blue);
                Label(x, 245, 70, 19, $"{name} {count}", count > 0 ? Teal : Dim, 13, TMPro.TextAlignmentOptions.Midline);
            }
            Building(652, Use.Housing, Tr("住宅"), town.Homes);
            Building(723, Use.Office, Tr("办公"), town.Offices);
            Building(794, Use.Mall, Tr("商场"), town.Shops);
            Building(865, Use.Hotel, Tr("酒店"), town.Hotels);
            Row(265, town.Remaining > 0 ? Fmt($"{Estate.Catalog[(int)town.Construction].Name}施工中    还需 {town.Remaining} 晚") :
                town.Buildings == town.BuildingLimit && town.Buildings < Cities.MaxBuildings ?
                    Fmt($"下个民间项目需 {(town.Buildings + 1) * City.ResidentsPerBuilding:N0} 名居民") :
                town.Buildings >= town.BuildingLimit ? Tr("民间建设已达到上限") :
                Fmt($"评估新项目还需 {7 - town.ServiceDays % 7} 个通航日"), Gold);
            Row(289, Fmt($"住房使用   {area.Population:N0} / {area.Housing:N0}"));
            Row(313, Fmt($"今日地价 {ledger.Land.LandPrice(id)}   城市系数 {town.Premium()}%"), Dim);
            Row(337, Fmt($"旅游吸引力 {area.Visitors}    商业繁荣 {area.Prosperity}"), Dim);
            Label(652, 362, 282, 24, Tr("民间项目不占地、不付租，同类建筑分流租户。"), Dim, 13);
        }
        else
        {
            bool history = region.Week.Count > 0;
            Row(154, history ? Fmt($"内部净迁 {Signed(change.moves)}    外部净增 {Signed(change.population - change.moves)}") : Tr("近七日暂无迁移记录"), Teal);
            Row(179, history ? Fmt($"岗位 {Signed(change.jobs)}    繁荣 {Signed(change.prosperity)}    近七日") : Tr("过夜后显示岗位和繁荣变化"), Dim);
            Box(652, 207, 282, 1, Planned);
            Row(213, score.Active ? Fmt($"今日出行满足率 {score.Completion}%   吸引力 {score.Score}") : Tr("今日无有效到发客流"), Blue);
            Row(239, score.Active ? Fmt($"通勤到站 {stop.Commuters}   购物 {stop.Shoppers}   游客 {stop.Tourists}") :
                town.ServiceDays == 0 ? Tr("首次通航前，民间建设尚未启动") : Fmt($"已连续 {town.Disconnected} 晚无到发客流"));
            string reason = ledger.Levels[id] == 0 ? Tr("建设航道，将新区接入运输网") :
                !region.Classic && !stationInfo.Hub && area.Supply[(int)Use.Housing] == 0 &&
                    traffic.Dispatch && stop.Active && stop.ReachableJobs >= City.CommuterMarket && (!score.Active || score.GrowthPercent == 100)
                    ? Tr("沿线有岗位，建住宅可加快迁入") :
                !score.Active ? (town.ServiceDays == 0 ? Tr("开通停靠服务后可吸引人口") :
                town.Disconnected < 3 ? Tr("停航缓冲期内，优先恢复停靠") : Tr("长期无服务，恢复停靠有助复兴")) :
                score.GrowthPercent < 100 ? Fmt($"拥堵限制迁入和新增岗位至 {score.GrowthPercent}%") :
                score.Target <= area.Population && score.Target == area.Housing ? Tr("住房已满，考虑开发住宅") :
                score.Target <= area.Population && score.Target == score.JobsLimit ? Tr("岗位不足，改善通勤或建设办公楼") :
                score.Target <= area.Population ? Tr("客流不足，增开班次") :
                score.Price >= 8 ? Tr("高地价降低了居住吸引力") :
                score.Access >= 20 ? Tr("沿线就业可达性有利于迁入") : Tr("扩大可达就业范围有助吸引居民");
            Row(266, reason, Gold);
            Row(292, Fmt($"住房余量 {area.Housing - area.Population:N0}   地价 {ledger.Land.LandPrice(id)}"), Dim);
            int next = area.Level + 1;
            Row(316, score.Active ? Fmt($"区位与快车潜力 +{score.Potential}   {(stop.Fast ? Tr("快车停靠") : Tr("普通服务"))}") : Tr("通航后可发挥区位潜力"), Blue);
            Row(340, next <= 6 ? Fmt($"下一级   {Cities.Titles[next]}") : Tr("已达到最高城市等级"), Teal);
            if (next <= 6) Row(364, Fmt($"人口 {Cities.People[next]}   岗位 {Cities.Employment[next]}   繁荣 {Cities.Wealth[next]}"), Dim);
        }
        if (embedded)
        {
            IconButton(TransitGlyph.Back, 652, 394, 137, 34, Tr("返回车站"), BackToStation);
            IconButton(TransitGlyph.Land, 798, 394, 137, 34, Tr("开发地产"), () => OpenEstateDetail(id), Tile, Teal);
        }
        else
        {
            IconButton(TransitGlyph.Network, 652, 394, 137, 34, Tr("查看星图"), () =>
            {
                layer = Layer.Cities;
                Locate(id);
            });
            IconButton(TransitGlyph.Land, 798, 394, 137, 34, Tr("开发地产"), () => SelectDistrict(id), Tile, Teal);
        }
    }

    private void DrawMigration(int id)
    {
        var week = ledger.Land.Region.Week;
        Label(652, 154, 282, 24, Tr("每日人口净增    /    最近七天"), Dim, 15);
        Box(652, 182, 282, 118, Grid);
        if (week.Count == 0)
            Label(652, 211, 282, 56, Tr("暂无记录\n首次过夜后开始绘制"), Dim, 15, TextAlignmentOptions.Midline);
        else
        {
            int maximum = 1;
            foreach (var sample in week) maximum = Math.Max(maximum, Math.Abs(sample.Population[id]));
            int last = week[week.Count - 1].Day;
            Box(658, 240, 270, 1, Planned);
            foreach (var sample in week)
            {
                int x = 662 + 38 * (6 - (last - sample.Day));
                int value = sample.Population[id];
                int height = Math.Max(1, Math.Abs(value) * 34 / maximum);
                int color = value < 0 ? Coral : value > 0 ? Teal : Dim;
                Box(x + 7, value >= 0 ? 240 - height : 241, 20, height, color);
                Label(x - 1, value >= 0 ? 218 - height : 241 + height, 36, 22, Signed(value), color, 12, TextAlignmentOptions.Midline);
            }
        }
        if (ledger.Settled(day)) Label(652, 316, 282, 28, Tr("本日已结算"), Dim);
        else
        {
            var next = TomorrowLand().Region.Week;
            var change = next[next.Count - 1];
            Label(652, 310, 282, 28, Fmt($"预计明日人口变化   {Signed(change.Population[id])}"), Residents);
            Label(652, 342, 282, 25, Fmt($"内部净迁 {Signed(change.Internal[id])}    外部净增 {Signed(change.Population[id] - change.Internal[id])}"), White, 15);
        }
    }

}
