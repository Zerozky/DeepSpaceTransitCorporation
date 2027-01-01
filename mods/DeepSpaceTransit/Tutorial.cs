using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// The player follows the regular controls. Only an activated control advances
// the lesson, and only this detached company can receive a practice order.
internal enum Lesson
{
    Fleet, NewLine, Origin, Destination, ReviewLine, ConfirmLine,
    Ships, AddShip, ReserveLocal, PayShips,
    EditStops, Extend, ReviewExtension, ConfirmExtension,
    Advanced, Classes, Express, SkipStop, ConfirmClasses,
    WholeLine, CancelUpgrade, Map, Track, PreviewTrack, BackFromTrack, Home, PreviewStation, BackFromStation,
    HomeLand, BuyHome, ConfirmHome, BuildHome, ConfirmHousing,
    Mine, MineLand, BuyMine, ConfirmMine, BuildMine, ConfirmRefinery,
    Settle, Results
}

internal sealed class Tutorial
{
    internal const int Day = 1, Nights = 7, Home = 0, Mine = 7;
    internal Forecast View { get; private set; } = new(Ledger.Decode(Day, null), Day);
    internal int Balance { get; private set; } = 1000;
    // A transaction always works on a copy. Consecutive navigation steps
    // share their immutable company, without retaining UI objects or forecasts.
    private readonly List<(Ledger state, int balance)> steps = new();
    internal Tutorial() => steps.Add((View.State, Balance));
    internal Lesson Step => (Lesson)(steps.Count - 1);
    internal int CurrentDay => Step == Lesson.Results ? Day + Nights : Day;

    internal void Next(Lesson expected)
    {
        if (expected != Step || Step >= Lesson.Results) throw Ledger.Invalid();
        steps.Add((View.State, Balance));
    }

    internal void Previous(Lesson expected)
    {
        if (expected != Step || Step == Lesson.Fleet) throw Ledger.Invalid();
        var previous = steps[steps.Count - 2];
        if (previous.state != View.State) View = new Forecast(previous.state, Day);
        Balance = previous.balance;
        steps.RemoveAt(steps.Count - 1);
    }

    private void Spend(Ledger copy, int cost)
    {
        if (cost < 0 || cost > Balance) throw Ledger.Invalid();
        View = new Forecast(copy, Day);
        Balance -= cost;
    }

    internal void Invest(Investment order)
    {
        if (order.Source != View.State || order.Day != Day) throw Ledger.Invalid();
        var copy = View.State.CopyForPlan();
        order.Apply(copy, false);
        Spend(copy, order.Cost);
    }

    internal void Buy(int id, int price)
    {
        var copy = View.State.CopyForPlan();
        if (!copy.Acquire(id, price)) throw Ledger.Invalid();
        Spend(copy, price);
    }

    internal void Develop(int id, Use use)
    {
        var copy = View.State.CopyForPlan();
        int cost = copy.StartProject(id, use);
        Spend(copy, cost);
    }

    // No game clock, sleep event or account. Reopening the results cannot
    // settle the real company or advance the sample a second time.
    internal void SimulateWeek()
    {
        if (Step != Lesson.Settle) throw Ledger.Invalid();
        var copy = View.State.CopyForPlan();
        int cash = Balance;
        for (int day = Day; day < Day + Nights; day++)
            cash += DailySimulation.Advance(copy, day).Paid;
        View = new Forecast(copy, Day + Nights);
        Balance = cash;
        Next(Lesson.Settle);
    }

    internal static int Chapter(Lesson step) => step switch
    {
        < Lesson.Ships => 1, < Lesson.EditStops => 2, < Lesson.Advanced => 3,
        < Lesson.WholeLine => 4, < Lesson.HomeLand => 5, < Lesson.Mine => 6,
        < Lesson.Settle => 7, _ => 8
    };

    internal static string Topic(int chapter) => chapter switch
    {
        1 => Tr("开通第一条航线"), 2 => Tr("调整配船"), 3 => Tr("调整停站"), 4 => Tr("安排快慢车"),
        5 => Tr("车站与航道"), 6 => Tr("住宅与人口"), 7 => Tr("专精地产"), _ => Tr("一周后")
    };

    internal static string Tip(Lesson step) => step switch
    {
        Lesson.Fleet => Tr("点金框里的「船队调度」开始。青框标出重要信息，无需点击。演练不花当铺的钱。"),
        Lesson.NewLine => Tr("在「线路调度」新建线路。先选两个站，再给线路配船。"),
        Lesson.Origin => Tr("点新希望作为起点。这里是住宅社区，居民需要去工业区上班。"),
        Lesson.Destination => Tr("点天狼星作为终点，把居民送到工作地。"),
        Lesson.ReviewLine => Tr("预览费用。新建航道包含两端的简易站，配船另计。"),
        Lesson.ConfirmLine => Tr("确认铺线。现在还没有船，所以送达人数是零。"),
        Lesson.Ships => Tr("点「配备飞船」进入调整配船。已经有船的线路会显示「调整配船」。"),
        Lesson.AddShip => Tr("点小型接驳船旁的加号。先调闲置船，缺船才花钱采购。"),
        Lesson.ReserveLocal => Tr("再加一艘。稍后让一艘跑急行，留一艘普通船接中途乘客。"),
        Lesson.PayShips => Tr("比较左下角的送达和入账，确认购买。两艘船先跑普通全程。"),
        Lesson.EditStops => Tr("点「调整停站」延长现有线路，沿途的旧航道可以继续用。"),
        Lesson.Extend => Tr("点赤岩，将线路从天狼星延长到采矿站。"),
        Lesson.ReviewExtension => Tr("看看新增航道和扩站各花多少。中途站需要更多席位。"),
        Lesson.ConfirmExtension => Tr("确认延长。全程船会自动跑到新终点。"),
        Lesson.Advanced => Tr("打开「更多设置」，这里还能查看运营分析和安排区间往返。"),
        Lesson.Classes => Tr("进入「安排快慢车」。船数、停站、票价可以一起预览。"),
        Lesson.Express => Tr("点急行全程的加号，把一艘普通船调为急行。"),
        Lesson.SkipStop => Tr("点天狼星的急行停靠格，改为通过。另一艘普通船仍然站站停。"),
        Lesson.ConfirmClasses => Tr("核对送达和入账，再确认调整。跳站提速也可能损失沿途客流。"),
        Lesson.WholeLine => Tr("点「整线升级」看报价。它能一起改善多段航道的班次和座位上限。"),
        Lesson.CancelUpgrade => Tr("这里只看报价。点取消，保留练习金用于买地。"),
        Lesson.Map => Tr("打开航线星图。点航段编号可以单独升级，点站台可以扩站。"),
        Lesson.Track => Tr("点新希望和天狼星之间的 01 号航段。"),
        Lesson.PreviewTrack => Tr("点「升级航道」查看这一段的费用和工期。"),
        Lesson.BackFromTrack => Tr("施工期间仍按原等级运营。点返回，先不开工。"),
        Lesson.Home => Tr("点新希望站台。车站吞吐不足时，即使船上有空位也会流失乘客。"),
        Lesson.PreviewStation => Tr("打开「扩站与设施」。扩站增加席位或吞吐，设施可以吸引客流。"),
        Lesson.BackFromStation => Tr("接驳巴士增加出发需求，专精站另有专属设施。点返回去看地产。"),
        Lesson.HomeLand => Tr("打开本站地产。新希望适合住宅，沿线的岗位能吸引居民。"),
        Lesson.BuyHome => Tr("买下选中的 A 地。空地没有租金，买好后还要选建筑。"),
        Lesson.ConfirmHome => Tr("确认购地。拓展到郊区时，也可以沿着通勤线路找住宅用地。"),
        Lesson.BuildHome => Tr("选择住宅。竣工后增加住房容量，通勤方便才更容易吸引人口。"),
        Lesson.ConfirmHousing => Tr("确认建设。竣工后可拆除重建并保留土地，转售则把建筑一起卖掉。"),
        Lesson.Mine => Tr("点赤岩采矿站。商圈适合办公和综合体，矿区有独特的产业机会。"),
        Lesson.MineLand => Tr("打开赤岩地产。金色专精项目要在对应站区建设。"),
        Lesson.BuyMine => Tr("购入赤岩的 A 地，准备建精炼厂。"),
        Lesson.ConfirmMine => Tr("确认购地。地产能带来租金，还能改变沿线的出行需求。"),
        Lesson.BuildMine => Tr("选精炼厂。租户带来工作岗位，矿区通勤专线还能帮助招租。"),
        Lesson.ConfirmRefinery => Tr("确认建设。精炼厂需要三个晚上竣工，施工期间没有租金。"),
        Lesson.Settle => Tr("模拟七次入睡，看看通车、住宅和精炼厂怎样一起影响沿线。"),
        Lesson.Results => Tr("演练完成。回到自己的公司后，从首航方案起步，入睡结算后到数据中心查账。"),
        _ => throw new ArgumentOutOfRangeException(nameof(step))
    };
}
