using System;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private int parcel;

    private void SelectDistrict(int id)
    {
        station = id;
        landPage = id / 8;
        mapOffset = FocusMap(id);
        route = -1;
        parcel = 0;
        page = Page.Land;
        Draw();
    }

    private void DrawEstate(string order, Action accept)
    {
        var land = ledger.Land;
        var area = traffic.Areas[station];
        int owned = 0;
        Pager(506, 54, landPage, (Network.Stations.Length + 7) / 8, p => { landPage = p; Draw(); });
        Button(506, 86, 124, 28, parcel < 4 ? "查看 E–H 区" : "查看 A–D 区",
            () => { parcel = parcel < 4 ? 4 : 0; Draw(); }, Tile, Gold, 15);
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            int id = i, local = 0;
            for (int j = 0; j < Estate.PerStation; j++)
                if (land.Plots[i * Estate.PerStation + j].Owned) local++;
            owned += local;
            if (i / 8 != landPage) continue;
            string label = Network.Stations[i].Short + (local > 0 ? $"  {local}" : "");
            Button(12 + i % 4 * 123, 50 + i % 8 / 4 * 35, 118, 30, label, () => SelectDistrict(id),
                   i == station ? Blue : Tile, i == station ? Ink : local > 0 ? Teal : White);
        }
        Label(14, 122, 610, 28, $"地价 {land.LandPrice(station)}   指数 {land.Index[station]}    人口 {area.Population:N0}    岗位 {area.Jobs:N0}    繁荣 {area.Prosperity}", White);
        Box(10, 155, 618, 228, Grid);
        Box(316, 155, 6, 228, Planned);
        Box(10, 266, 618, 6, Planned);
        Box(310, 260, 18, 18, Blue);
        Box(315, 265, 8, 8, Ink);
        for (int j = 0; j < Estate.PerStation; j++)
        {
            if (j / 4 != parcel / 4) continue;
            int slot = j, id = station * Estate.PerStation + j;
            var plot = land.Plots[id];
            int x = 18 + (j % 2) * 312, y = 162 + (j % 4 / 2) * 118;
            int tint = plot.Remaining > 0 ? Gold : plot.Owned ? Teal : Dim;
            Box(x, y, 290, 96, j == parcel ? Blue : Grid);
            Button(x + 2, y + 2, 286, 92, "", () => { parcel = slot; Draw(); }, j == parcel ? Tile : Panel);
            Skyline(x + 16, y + 18, plot, tint);
            Label(x + 100, y + 9, 180, 26, $"{(char)('A' + j)} 区    {plot.Project.Name}", White, 18);
            string title = !plot.Owned ? $"待售    {land.Value(id)} 点" :
                plot.Remaining > 0 ? $"施工    剩 {plot.Remaining} 晚" : $"自有    估值 {land.Value(id)}";
            Label(x + 100, y + 36, 180, 24, title, tint, 15);
            string info = plot.Complete ? $"出租 {plot.Occupancy}%    净租 +{plot.Rent}" :
                plot.Remaining > 0 ? "竣工次日起租" : plot.Owned ? "可选择开发项目" : "可提前购地";
            Label(x + 100, y + 61, 180, 24, info, Dim, 14);
        }
        Label(14, 386, 610, 26, $"全公司   持有 {owned} 块    上次净租 +{land.LastRent}    累计净租 +{land.TotalRent:N0}", Teal);
        Label(14, 414, 610, 24, Network.Stations[station].Hub ? "枢纽商圈  /  办公楼、商业综合体、酒店需求旺，同类竞争弱。" : "郊区社区  /  住宅、社区商铺需求旺，同类竞争弱。", Dim, 15);

        int selected = station * Estate.PerStation + parcel;
        var p = land.Plots[selected];
        int price = land.Value(selected), sale = land.Sale(selected);
        Label(654, 60, 280, 32, $"{Network.Stations[station].Name}    {(char)('A' + parcel)} 区", White, 20);
        Label(654, 96, 280, 26, $"{p.Project.Name}    {(p.Owned ? "自有" : "待售")}    地价 {land.LandPrice(station)}", Gold);
        Box(654, 130, 280, 1, Planned);
        if (accept != null)
        {
            Label(654, 146, 280, 74, order, White);
            Button(654, 236, 176, 38, "确认交易", () => Act(accept), Gold, Ink);
            Button(838, 236, 96, 38, "取消", () => Draw());
            return;
        }
        if (p.Complete)
        {
            Label(654, 143, 280, 26, $"出租率 {p.Occupancy}%    空置 {100 - p.Occupancy}%", Blue);
            Box(654, 176, 280, 6, Tile);
            Box(654, 176, p.Occupancy * 2.8f, 6, Teal);
            Label(654, 194, 280, 26, $"租金 {p.Gross}    维护 {p.Project.Upkeep}    净租 +{p.Rent}");
            Label(654, 224, 280, 26, Effect(p.Use, p.Occupancy), Dim);
            Label(654, 254, 280, 26, $"含楼估值 {price} 信用点", Dim);
        }
        else if (p.Remaining > 0)
        {
            Label(654, 150, 280, 30, $"施工中    剩余 {p.Remaining} 晚", Gold, 18);
            Label(654, 190, 280, 28, $"满租净额 +{p.Project.Rent - p.Project.Upkeep} / 日");
            Label(654, 225, 280, 26, "施工期间无租金，不能转售。", Dim);
        }
        else if (p.Owned)
        {
            for (int i = 1; i < Estate.Catalog.Length; i++)
            {
                var use = (Use)i;
                var project = Estate.Catalog[i];
                string name = $"{project.Name}    {project.Cost} 点    {project.Nights} 晚";
                Button(654, 136 + 35 * (i - 1), 280, 31, name,
                    () => Draw(order: name + "\n满租  " + Effect(use, 100) + $"\n日租 {project.Rent}    维护 {project.Upkeep}",
                               accept: () => Ledger.Develop(selected, use)));
            }
        }
        else
        {
            Label(654, 146, 280, 28, "购地后可建设    工期 1 至 3 晚", Blue);
            Label(654, 184, 280, 26, "住宅吸引迁入，办公楼增加岗位。", Dim, 15);
            Label(654, 212, 280, 26, "商铺服务社区，综合体提供大量岗位。", Dim, 15);
        }
        if (!p.Owned)
            Button(654, 316, 280, 36, $"购入  /  {price} 信用点",
                () => Draw(order: $"购入{p.Project.Name}，扣除 {price} 信用点\n交易后余额 {balance - price:N0}",
                           accept: () => Ledger.Buy(selected, price)), Teal, Ink);
        else if (p.Remaining == 0)
            Button(654, 316, 280, 36, $"转售  /  到手 {sale} 信用点",
                () => Draw(order: $"按估值的 85% 转售，入账 {sale} 点\n原有建筑保留，租金归新业主。",
                           accept: () => Ledger.Sell(selected, sale)), Gold, Ink);
        Button(654, 388, 280, 36, "查看本站航线", () => SelectStation(station));
    }

    private static string Effect(Use use, int occ) => use switch
    {
        Use.Housing => $"住房容量 +3,200   出租 {occ}%",
        Use.Office => $"岗位 +{42 * occ:N0}",
        Use.Shop => $"岗位 +{6 * occ:N0}    繁荣 +{occ / 7}",
        Use.Mall => $"岗位 +{32 * occ:N0}    繁荣 +{occ / 3}",
        _ => $"岗位 +{8 * occ:N0}    旅游吸引力 +{occ}"
    };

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
