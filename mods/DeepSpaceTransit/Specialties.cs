namespace DeepSpaceTransit;

// Stable station IDs, never the translated names or evolving city focus.
internal sealed class Specialty
{
    internal const int FirstSprite = 31;
    internal readonly int Index, Purpose, Bonus;
    private readonly string name, landmark;
    internal string Name => Tr(name);
    internal string Landmark => Tr(landmark);
    internal readonly Use Project;
    internal readonly Improvement Upgrade;

    private Specialty(Use project, string name, string landmark, string facility, string effect,
        int cost, int purpose, int bonus)
    {
        Index = (int)project - (int)Use.Refinery;
        Project = project;
        this.name = name;
        this.landmark = landmark;
        Upgrade = new Improvement(Facility.Special, facility, effect, cost, 2);
        Purpose = purpose;
        Bonus = bonus;
    }

    private static readonly Specialty Mining = new(Use.Refinery, "矿业基地", "赤晶矿带",
        "矿区通勤专线", "到站通勤 +30%，精炼厂招租 +15", 180, 0, 30);
    private static readonly Specialty Trade = new(Use.Arcade, "商贸中心", "金环行星",
        "商圈连廊", "到站购物 +35%，商贸双塔招租 +15", 230, 1, 35);
    private static readonly Specialty Tourism = new(Use.Resort, "观光胜地", "流光星云",
        "星云观光港", "到站旅游 +45%，星景酒店招租 +15", 210, 2, 45);
    private static readonly Specialty Research = new(Use.Lab, "科研基地", "引力双星",
        "科学园专线", "到站通勤 +25%，实验室招租 +15", 195, 0, 25);

    internal static Specialty At(int station) => station switch
    {
        7 or 51 or 52 or 54 or 57 or 69 => Mining,
        3 or 14 or 34 or 35 or 41 => Trade,
        6 or 19 or 39 or 45 or 49 or 68 => Tourism,
        5 or 21 or 24 or 29 or 46 => Research,
        _ => null
    };

    internal static bool Available(int station, Use use) =>
        use > Use.Land && (use <= Use.Shop || At(station)?.Project == use);
}
