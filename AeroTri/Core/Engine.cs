using System.Globalization;

namespace AeroTri.Core;

public sealed record ZonePace(double Lo, double Hi, string Unit);

public sealed record ZoneTarget(int Zone, int HrLo, int HrHi, string Rpe, (int Lo, int Hi)? Power, ZonePace? Pace)
{
    public string RpeShort => Rpe.Split(' ')[0];
}

public sealed class BuildContext
{
    public double VolScale { get; init; } = 1;
    public bool Deload { get; init; }
    public bool Baseline { get; init; }
    public int? Minutes { get; init; }
}

public sealed record WeekStats(string WeekStart, string Label, Dictionary<string, double> Sport, double[] Zones, int Count)
{
    public double TotalMinutes => Sport.Values.Sum();
}

public sealed record Fatigue(int Hard, double Min7, int PrevAvg, bool Spike, bool Warn);

/// <summary>Тренировочный движок: зоны, генератор тренировок, недельный план, адаптация нагрузки.</summary>
public static class Engine
{
    /* ---------- справочники ---------- */
    public static readonly string[] BaseSports = ["swim", "bike", "run"];

    public static string SportName(string key) => key switch
    {
        "swim" => "Плавание", "bike" => "Велоспорт", "run" => "Бег", "brick" => "Кирпич: вело + бег", _ => key,
    };

    public static string SportIcon(string key) => key switch
    {
        "swim" => "🏊", "bike" => "🚴", "run" => "🏃", "brick" => "🔁", _ => "•",
    };

    public static readonly (string Key, string Name)[] Levels = [("beginner", "Начинающий"), ("intermediate", "Любитель"), ("advanced", "Опытный")];
    public static readonly (string Key, string Name)[] Goals = [("base", "Базовая выносливость"), ("vo2", "Рост VO2max"), ("race", "Подготовка к старту")];
    public static readonly (string Key, string Name)[] Types =
        [("endurance", "Аэробная (Z2)"), ("recovery", "Восстановительная"), ("tempo", "Темповая"), ("threshold", "Пороговая"), ("vo2", "Интервалы VO2max")];
    public static readonly (string Key, string Name)[] Feedback = [("easy", "Легко"), ("normal", "Нормально"), ("hard", "Тяжело")];

    private static readonly (string Name, string Rpe)[] Zones =
    [
        ("Восстановление", "2 из 10 — очень легко"),
        ("Аэробная база", "3–4 из 10 — можно говорить фразами"),
        ("Темп", "5–6 из 10 — ритмично, речь рублена"),
        ("Порог", "7 из 10 — тяжело, но ровно"),
        ("VO2max", "8–9 из 10 — очень тяжело"),
    ];

    public static string ZoneName(int z) => Zones[z - 1].Name;
    public static string ZoneRpe(int z) => Zones[z - 1].Rpe;
    public static string GoalName(string key) => Goals.FirstOrDefault(g => g.Key == key).Name ?? key;
    public static string FeedbackName(string? key) => Feedback.FirstOrDefault(f => f.Key == key).Name ?? "";

    private static int LvlIdx(Profile p) => p.Level switch { "beginner" => 0, "advanced" => 2, _ => 1 };

    // Округление «половина вверх», чтобы результаты совпадали с веб-версией.
    public static int Round(double x) => (int)Math.Floor(x + 0.5);
    private static int Round5(double m) => Round(m / 5) * 5;

    public static string NewId() => Guid.NewGuid().ToString("N")[..10];

    /* ---------- форматирование ---------- */
    public static string Decimal1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');

    public static string FmtClock(double sec)
    {
        var s = Round(sec);
        return $"{s / 60}:{s % 60:00}";
    }

    public static string FmtDur(double sec)
    {
        var m = Round(sec / 60);
        if (m < 60) return m + " мин";
        var h = m / 60;
        var r = m % 60;
        return h + " ч" + (r > 0 ? $" {r:00} мин" : "");
    }

    public static string FmtHours(double sec) => Decimal1(sec / 3600) + " ч";

    /// <summary>Разбирает «м:сс» (или число минут) в секунды.</summary>
    public static int? ParseClock(string? str)
    {
        if (string.IsNullOrWhiteSpace(str)) return null;
        str = str.Trim().Replace(',', '.');
        var parts = str.Split(':', '.');
        if (parts.Length == 2 && parts[1].Length == 2 && int.TryParse(parts[0], out var m) && int.TryParse(parts[1], out var s))
            return m * 60 + s;
        return double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? Round(f * 60) : null;
    }

    /* ---------- пульс и зоны ---------- */
    public static double HrMax(Profile p) => p.HrMax is > 0 ? p.HrMax.Value : p.Age is > 0 ? Round(208 - 0.7 * p.Age.Value) : 185;
    public static double HrRest(Profile p) => p.HrRest is > 0 ? p.HrRest.Value : 60;

    // Пульс — по резерву ЧСС (Карвонен); мощность — % от FTP; темп — % от порогового темпа.
    private static readonly (double, double)[] HrPct = [(0.5, 0.6), (0.6, 0.7), (0.7, 0.8), (0.8, 0.9), (0.9, 1.0)];
    private static readonly (double, double)[] PwPct = [(0.45, 0.55), (0.56, 0.75), (0.76, 0.9), (0.91, 1.05), (1.06, 1.2)];
    private static readonly (double, double)[] RunPacePct = [(1.29, 1.45), (1.14, 1.29), (1.06, 1.14), (0.99, 1.06), (0.9, 0.99)];
    private static readonly (double, double)[] SwimPacePct = [(1.18, 1.35), (1.08, 1.18), (1.03, 1.08), (0.98, 1.03), (0.9, 0.98)];
    public const int SwimHrOffset = -8; // в воде пульс ниже на ~8 уд/мин

    public static ZoneTarget Targets(Profile p, string sport, int z)
    {
        var i = z - 1;
        var max = HrMax(p);
        var rest = HrRest(p);
        var off = sport == "swim" ? SwimHrOffset : 0;
        var hrLo = Round(rest + HrPct[i].Item1 * (max - rest) + off);
        var hrHi = Round(rest + HrPct[i].Item2 * (max - rest) + off);

        (int, int)? power = null;
        if (sport == "bike" && p.Ftp is > 0)
            power = (Round(p.Ftp.Value * PwPct[i].Item1), Round(p.Ftp.Value * PwPct[i].Item2));

        ZonePace? pace = null;
        if (sport == "run" && p.RunPace is > 0)
            pace = Pace(p.RunPace.Value, RunPacePct[i], "/км");
        if (sport == "swim" && p.SwimCss is > 0)
            pace = Pace(p.SwimCss.Value, SwimPacePct[i], "/100 м");

        return new ZoneTarget(z, hrLo, hrHi, ZoneRpe(z), power, pace);

        static ZonePace Pace(double baseSec, (double, double) pct, string unit)
        {
            var a = baseSec * pct.Item1;
            var b = baseSec * pct.Item2;
            return new ZonePace(Math.Min(a, b), Math.Max(a, b), unit);
        }
    }

    /// <summary>Оценка дистанции по длительности и темпу зоны (для плавания и бега).</summary>
    public static string? Distance(Profile p, string sport, int z, int sec)
    {
        var t = Targets(p, sport, z);
        if (t.Pace is null) return null;
        var mid = (t.Pace.Lo + t.Pace.Hi) / 2;
        if (sport == "swim")
        {
            var m = Round(sec / mid * 100 / 25) * 25;
            return m >= 50 ? $"≈ {m} м" : null;
        }
        var km = sec / mid;
        return km >= 0.2 ? $"≈ {Decimal1(km)} км" : null;
    }

    /// <summary>Оценка VO2max по формуле Уса: 15,3 × ЧССмакс / ЧССпокоя.</summary>
    public static int EstimateVo2(double hrMax, double hrRest) => Round(15.3 * hrMax / hrRest);

    /* ---------- структура тренировки ---------- */
    private sealed record IntervalSet(int Reps, int Work, int Rest, int Sets = 1, int SetRest = 0);

    private static Block Steady(string sport, string name, double sec, int zone, string? note) =>
        new() { Kind = "steady", Sport = sport, Name = name, Sec = Round(sec), Zone = zone, Note = note };

    private static Block Interval(string sport, string name, IntervalSet set, int workZone, int restZone, string? note = null) => new()
    {
        Kind = "interval", Sport = sport, Name = name, Note = note,
        Sets = set.Sets, Reps = set.Reps, WorkSec = set.Work, RestSec = set.Rest, SetRestSec = set.SetRest,
        WorkZone = workZone, RestZone = restZone,
    };

    public static int[] ZoneSeconds(IEnumerable<Block> blocks)
    {
        var z = new int[5];
        foreach (var b in blocks)
        {
            if (!b.IsInterval) { z[b.Zone - 1] += b.Sec; continue; }
            z[b.WorkZone - 1] += b.Sets * b.Reps * b.WorkSec;
            z[b.RestZone - 1] += b.Sets * (b.Reps - 1) * b.RestSec;
            z[0] += (b.Sets - 1) * b.SetRestSec;
        }
        return z;
    }

    /* Прогрессии интервальных сессий. Уровень растёт при отметке «легко». */
    private static readonly Dictionary<string, IntervalSet[]> Sets = new()
    {
        ["vo2"] =
        [
            new(8, 30, 30, 2, 240), // 2×(8×30/30 с)
            new(5, 120, 120),
            new(5, 180, 180),       // 5×3
            new(4, 240, 180),       // 4×4
            new(5, 240, 180),
            new(6, 240, 180),
        ],
        ["tempo"] = [new(2, 600, 300), new(2, 900, 300), new(3, 720, 240), new(3, 900, 300), new(2, 1500, 300)],
        ["threshold"] = [new(3, 360, 180), new(3, 480, 240), new(3, 600, 300), new(4, 600, 300), new(2, 1200, 300)],
    };

    private static int WorkZone(string type) => type switch { "vo2" => 5, "threshold" => 4, _ => 3 };
    private static string IntervalName(string type) => type switch { "vo2" => "Интервалы VO2max", "threshold" => "Пороговые интервалы", _ => "Темповые блоки" };
    private static int MaxLevel(string type) => Sets[type].Length - 1;

    private static string SetLabel(IntervalSet set) => set.Sets > 1
        ? $"{set.Sets}×({set.Reps}×{set.Work}/{set.Rest} с)"
        : $"{set.Reps}×" + (set.Work % 60 == 0 ? $"{set.Work / 60} мин" : $"{set.Work} с");

    public static string LevelLabel(string type, int level) => SetLabel(Sets[type][Math.Clamp(level, 0, MaxLevel(type))]);

    // В воде работа и паузы короче — иначе блоки по 15 минут неудобны.
    private static IntervalSet SwimSet(string type, IntervalSet set)
    {
        if (set.Sets > 1) return set;
        if (type == "vo2") return new IntervalSet(set.Reps, Math.Min(set.Work, 240), Math.Min(set.Rest, 120));
        var work = Math.Clamp(Round(set.Work * 0.5 / 30) * 30, 120, 300);
        var reps = Math.Max(3, Round(set.Reps * set.Work * 0.6 / work));
        return new IntervalSet(reps, work, 45);
    }

    private static int Warm(string sport) => sport == "swim" ? 14 : 15;
    private static int Cool(string sport) => sport == "swim" ? 8 : 10;
    private static int BaseMin(string sport, int lvl) => sport switch
    {
        "bike" => new[] { 60, 90, 120 }[lvl],
        "run" => new[] { 40, 55, 70 }[lvl],
        _ => new[] { 30, 40, 50 }[lvl],
    };
    private static double LongMult(string sport) => sport switch { "bike" => 1.6, "run" => 1.4, _ => 1.2 };
    private static int Floor(string sport) => sport switch { "bike" => 40, "run" => 25, _ => 20 };
    private static int MaxMin(string sport) => sport switch { "bike" => 300, "run" => 150, _ => 75 };

    private static string WarmNote(string sport) => sport switch
    {
        "bike" => "Лёгкая передача, каденс 90+. Последние минуты — чуть плотнее.",
        "run" => "Начните с очень лёгкой трусцы, пульс должен расти постепенно.",
        _ => "Свободным стилем + 4×50 м упражнений на технику (например, ловля воды, кулачки).",
    };

    private static string CoolNote(string sport) => sport switch
    {
        "bike" => "Лёгкое кручение, дайте пульсу опуститься.",
        "run" => "Трусца и ходьба, затем 5 минут растяжки.",
        _ => "Плавно, любым стилем, 100–200 м.",
    };

    private static List<Block> HardWarmup(string sport)
    {
        var w = Warm(sport) * 60;
        return
        [
            Steady(sport, "Разминка", w - 300 - 210, 1, WarmNote(sport)),
            Steady(sport, "Прогрессия", 300, 2, "Постепенно доведите пульс до зоны Z2."),
            Interval(sport, "Подводящие ускорения", new IntervalSet(3, 30, 60), 4, 1, "Короткие ускорения «подтягивают» дыхание перед основной частью."),
        ];
    }

    /* ---------- адаптация ---------- */
    public static SportAdapt EnsureAdapt(AppState state, string sport)
    {
        if (state.Adapt.TryGetValue(sport, out var a)) return a;
        var l = LvlIdx(state.Profile!);
        return state.Adapt[sport] = new SportAdapt { Factor = 1, Vo2 = l + 1, Tempo = l, Threshold = l };
    }

    /* ---------- описания и советы ---------- */
    private static (string Effect, string[] Tips) Info(string type) => type switch
    {
        "endurance" => (
            "Развивает аэробную базу: больше капилляров и митохондрий, лучше окисление жиров, выше экономичность. Основной «кирпичик» выносливости — ценность в объёме, а не в скорости.",
            ["Держите пульс строго в Z2 — лучше медленнее, чем быстрее.", "Дыхание ровное, вы можете говорить фразами.", "Пейте и ешьте по плану, если сессия дольше 90 минут."]),
        "recovery" => (
            "Активное восстановление: улучшает кровоток и самочувствие без накопления усталости. Не засчитывайте скорость — это «разгрузка».",
            ["Не поднимайтесь выше Z1, даже если хочется.", "Подходит для дня после тяжёлой работы или длинной сессии."]),
        "tempo" => (
            "Повышает устойчивость к утомлению в зоне Z3, развивает «рабочую» выносливость и экономичность на гоночной интенсивности для длинных стартов.",
            ["Усилие ровное — первые минуты блока не должны быть быстрее последних.", "В паузах дайте пульсу упасть до Z1.", "Если на последнем повторе пульс выходит выше Z3 — снижайте интенсивность, а не длительность."]),
        "threshold" => (
            "Сдвигает вверх пороговую мощность/темп: вы дольше держите высокую скорость без накопления лактата. Хорошо работает перед стартом на 1–3 часа.",
            ["Работа «тяжело, но контролируемо» — разговаривать нельзя, но дыхание ритмичное.", "Пауза — лёгкое движение, а не остановка."]),
        "vo2" => (
            "Прямой стимул для VO2max: растёт ударный объём сердца и максимальная аэробная мощность. Интервалы 3–4 минуты удерживают пульс близко к максимуму максимально долго.",
            [
                "Не стартуйте слишком резко: первая минута — ровное усилие, пульс выйдет на цель ко 2-й минуте.",
                "Пульс отстаёт от нагрузки на 60–90 с — ориентируйтесь на мощность/темп, пульс используйте как контроль.",
                "В паузе снижайте усилие до Z1 и пейте воду.",
                "Если последний повтор «разваливается» — завершите сессию, это нормально.",
            ]),
        _ => (
            "Тренирует переход вело → бег: привыкание к «ватным» ногам, смена ритма, экономичный бег на фоне усталости — ключевой навык триатлета.",
            ["Сразу после слезания с велосипеда: короткий шаг, частота около 170–180 шагов/мин.", "Первые 3–5 минут бега не гонитесь за темпом — ощущения нормализуются.", "Отработайте питание и смену обуви как на старте."]),
    };

    /* ---------- построение тренировки ---------- */
    private static int EnduranceMinutes(Profile p, string sport, string role, BuildContext ctx, SportAdapt ad)
    {
        if (ctx.Minutes is { } fixedMinutes) return fixedMinutes;
        double m = BaseMin(sport, LvlIdx(p));
        if (role == "L") m *= LongMult(sport);
        if (role == "R") m *= 0.6;
        m *= ctx.VolScale;
        if (!ctx.Baseline) m *= ad.Factor * (ctx.Deload ? 0.75 : 1);
        var floor = Floor(sport) * (role == "R" ? 0.6 : 1);
        return Round5(Math.Clamp(m, floor, MaxMin(sport)));
    }

    private static Workout Finish(Workout w)
    {
        w.TotalSec = w.Blocks.Sum(b => b.TotalSec);
        w.ZoneSec = ZoneSeconds(w.Blocks);
        w.SportSec = w.Blocks.GroupBy(b => b.Sport).ToDictionary(g => g.Key, g => g.Sum(b => b.TotalSec));
        return w;
    }

    public static Workout BuildWorkout(AppState state, Session spec, BuildContext? ctx = null)
    {
        ctx ??= new BuildContext();
        var p = state.Profile!;
        if (spec.Sport == "brick" || spec.Type == "brick") return BuildBrick(state, ctx);

        var sport = spec.Sport;
        var ad = EnsureAdapt(state, sport);
        var type = spec.Type;
        var shift = spec.Shift;
        if (ctx.Deload && !ctx.Baseline)
        {
            if (type is "vo2" or "threshold") { type = "tempo"; shift = -1; }
            else if (type == "tempo") shift = -1;
        }

        var info = Info(type);
        var w = new Workout { Sport = sport, Type = type, Deload = ctx.Deload && !ctx.Baseline, Effect = info.Effect, Tips = [.. info.Tips] };

        if (type is "endurance" or "recovery")
        {
            var role = type == "recovery" ? "R" : spec.Role == "L" ? "L" : "E";
            var total = EnduranceMinutes(p, sport, role, ctx, ad) * 60;
            if (type == "recovery")
            {
                w.Title = "Восстановительная — " + SportName(sport).ToLowerInvariant();
                w.Blocks.Add(Steady(sport, "Лёгкая активность", total, 1, "Разговорный темп, пульс не выше Z1. Никакой борьбы за скорость."));
            }
            else
            {
                w.Title = (role == "L" ? "Длительная аэробная — " : "Аэробная — ") + SportName(sport).ToLowerInvariant();
                w.Blocks.Add(Steady(sport, "Разминка", 300, 1, WarmNote(sport)));
                w.Blocks.Add(Steady(sport, "Аэробная работа", total - 600, 2,
                    sport == "swim" ? "Отрезки 200–400 м с отдыхом 15–20 с или непрерывно, следите за техникой." : "Ровное усилие, пульс в Z2."));
                w.Blocks.Add(Steady(sport, "Заминка", 300, 1, CoolNote(sport)));
            }
            return Finish(w);
        }

        // интервальные типы
        var lvl = Math.Clamp(ad.GetLevel(type) + shift, 0, MaxLevel(type));
        IntervalSet Adapted(IntervalSet s) => sport == "swim" ? SwimSet(type, s) : s;
        var warm = HardWarmup(sport);
        var cool = Steady(sport, "Заминка", Cool(sport) * 60, 1, CoolNote(sport));
        var leftover = 0;
        if (ctx.Minutes is { } minutes)
        {
            var avail = minutes * 60 - warm.Sum(b => b.TotalSec) - cool.TotalSec;
            var pick = 0;
            for (var l = lvl; l >= 0; l--)
            {
                if (Interval(sport, "", Adapted(Sets[type][l]), WorkZone(type), 1).TotalSec <= avail) { pick = l; break; }
            }
            lvl = pick;
            leftover = avail - Interval(sport, "", Adapted(Sets[type][lvl]), WorkZone(type), 1).TotalSec;
        }
        var set = Adapted(Sets[type][lvl]);
        var restNote = sport switch { "bike" => "Лёгкое кручение.", "run" => "Трусца или ходьба.", _ => "Лёгкое плавание или отдых у бортика." };
        w.Title = type switch { "vo2" => "VO2max ", "threshold" => "Порог ", _ => "Темп " } + SetLabel(set);
        w.Blocks.AddRange(warm);
        w.Blocks.Add(Interval(sport, IntervalName(type), set, WorkZone(type), 1, restNote));
        if (leftover >= 600) w.Blocks.Add(Steady(sport, "Аэробный добор", leftover, 2, "Ровно в Z2 до заминки."));
        w.Blocks.Add(cool);
        w.Level = new LevelInfo { Type = type, Index = lvl, Max = MaxLevel(type) };
        return Finish(w);
    }

    private static Workout BuildBrick(AppState state, BuildContext ctx)
    {
        var l = LvlIdx(state.Profile!);
        var adB = EnsureAdapt(state, "bike");
        var adR = EnsureAdapt(state, "run");
        var fb = ctx.Baseline ? 1 : adB.Factor * (ctx.Deload ? 0.75 : 1);
        var fr = ctx.Baseline ? 1 : adR.Factor * (ctx.Deload ? 0.75 : 1);
        var vs = ctx.VolScale;
        var bikeMin = ctx.Minutes is { } bm ? Round(bm * 0.7) : Round5(new[] { 40, 55, 75 }[l] * fb * vs);
        var runMin = ctx.Minutes is { } rm ? Math.Max(10, Round(rm * 0.3) - 5) : Round5(new[] { 15, 20, 30 }[l] * fr * vs);
        var bikeMain = bikeMin * 60 - 600;

        var info = Info("brick");
        var w = new Workout
        {
            Sport = "brick", Type = "brick", Deload = ctx.Deload && !ctx.Baseline,
            Title = $"Кирпич: вело {bikeMin} + бег {runMin + 5} мин",
            Effect = info.Effect, Tips = [.. info.Tips],
        };
        w.Blocks.Add(Steady("bike", "Вело: разминка", 600, 1, WarmNote("bike")));
        w.Blocks.Add(Steady("bike", "Вело: аэробная часть", Round(bikeMain * 0.6), 2, "Ровное усилие."));
        w.Blocks.Add(Steady("bike", "Вело: гоночный темп", Round(bikeMain * 0.4), 3, "Мощность стартового уровня, отработка питания."));
        w.Blocks.Add(Steady("run", "Бег с велосипеда", 300, 2, "Переход: короткий шаг, частота 170–180."));
        w.Blocks.Add(Steady("run", "Бег: гоночный темп", Math.Max(300, runMin * 60), 3, "Ровно, без ускорения в конце."));
        w.Blocks.Add(Steady("run", "Заминка", 300, 1, CoolNote("run")));
        return Finish(w);
    }

    /* ---------- обратная связь ---------- */
    public static string ApplyFeedback(AppState state, string sport, string type, string fb)
    {
        string[] sports = sport == "brick" ? ["bike", "run"] : [sport];
        var parts = new List<string>();
        foreach (var sp in sports)
        {
            var a = EnsureAdapt(state, sp);
            var before = a.Factor;
            var hasLevel = Sets.ContainsKey(type);
            var lvlBefore = hasLevel ? a.GetLevel(type) : 0;
            if (fb == "easy")
            {
                a.Factor = Math.Clamp(a.Factor * 1.06, 0.7, 1.25);
                if (hasLevel) a.SetLevel(type, Math.Min(MaxLevel(type), a.GetLevel(type) + 1));
                a.Ok[type] = 0;
            }
            else if (fb == "hard")
            {
                a.Factor = Math.Clamp(a.Factor * 0.9, 0.7, 1.25);
                if (hasLevel) a.SetLevel(type, Math.Max(0, a.GetLevel(type) - 1));
                a.Ok[type] = 0;
            }
            else
            {
                a.Factor = Math.Clamp(a.Factor * 1.02, 0.7, 1.25);
                a.Ok[type] = a.Ok.GetValueOrDefault(type) + 1;
                if (hasLevel && a.Ok[type] >= 2)
                {
                    a.SetLevel(type, Math.Min(MaxLevel(type), a.GetLevel(type) + 1));
                    a.Ok[type] = 0;
                }
            }
            var pct = Round((a.Factor / before - 1) * 100);
            var text = $"{SportName(sp)}: объём {(pct >= 0 ? "+" : "")}{pct}%";
            if (hasLevel && a.GetLevel(type) != lvlBefore)
                text += $", {IntervalName(type).ToLowerInvariant()} {LevelLabel(type, lvlBefore)} → {LevelLabel(type, a.GetLevel(type))}";
            parts.Add(text);
        }
        return string.Join("; ", parts);
    }

    /* ---------- недельный план ---------- */
    public static int WeekIndex(Profile p, string ws) => (int)Math.Floor(Dates.DiffDays(ws, p.StartWeek) / 7.0);
    public static bool IsDeload(int wi) => wi >= 0 && wi % 4 == 3;
    public static int SessionsPerWeek(double h) => h <= 3 ? 3 : h <= 5 ? 4 : h <= 7.5 ? 5 : h <= 10 ? 6 : 7;

    private static (int Day, string Role)[] Pattern(int n) => n switch
    {
        3 => [(1, "H1"), (3, "E"), (5, "L")],
        4 => [(1, "H1"), (3, "E"), (5, "L"), (6, "R")],
        5 => [(0, "R"), (1, "H1"), (3, "H2"), (5, "L"), (6, "E")],
        6 => [(0, "R"), (1, "H1"), (2, "E"), (3, "H2"), (5, "L"), (6, "E")],
        _ => [(0, "R"), (1, "H1"), (2, "E"), (3, "H2"), (4, "E"), (5, "L"), (6, "E")],
    };

    private static (string Type, string Role, int Shift, string? Sport) RoleSpec(Profile p, int n, string role, int wi)
    {
        var hasBikeRun = p.Sports.Contains("bike") && p.Sports.Contains("run");
        var experienced = LvlIdx(p) >= 1;
        switch (role)
        {
            case "L": return ("endurance", "L", 0, null);
            case "E": return ("endurance", "E", 0, null);
            case "R": return ("recovery", "R", 0, null);
            case "H1":
                if (p.Goal == "base") return ("tempo", role, 0, null);
                if (p.Goal == "vo2") return ("vo2", role, 0, null);
                return (wi % 2 == 0 ? "vo2" : "threshold", role, 0, null);
        }
        // H2
        if (p.Goal == "base") return ("endurance", "E", 0, null);
        if (p.Goal == "vo2") return n >= 6 && experienced ? ("vo2", role, -1, null) : ("tempo", role, 0, null);
        return hasBikeRun ? ("brick", role, 0, "brick") : (wi % 2 == 0 ? "threshold" : "tempo", role, 0, null);
    }

    public static List<Session> WeekSpecs(Profile p, int wi)
    {
        var n = SessionsPerWeek(p.Hours);
        var sports = BaseSports.Where(p.Sports.Contains).ToList();
        var longSport = sports.Contains("bike") ? "bike" : sports.Contains("run") ? "run" : "swim";
        var cycle = sports.Where(s => s != longSport).Append(longSport).ToList();
        var off = (wi % cycle.Count + cycle.Count) % cycle.Count;
        var k = 0;
        var result = new List<Session>();
        foreach (var (day, role) in Pattern(n))
        {
            var r = RoleSpec(p, n, role, wi);
            var sport = r.Sport ?? (role == "L" ? longSport : cycle[(off + k++) % cycle.Count]);
            result.Add(new Session { Day = day, Sport = sport, Type = r.Type, Role = r.Role, Shift = r.Shift });
        }
        return result;
    }

    public static WeekPlan EnsureWeek(AppState state, string ws)
    {
        var p = state.Profile!;
        var cur = Dates.WeekStart(Dates.Today());
        state.Plans.TryGetValue(ws, out var plan);
        if (plan is not null && (plan.Rev == p.Rev || Dates.Before(ws, cur))) return plan;
        if (plan is null && Dates.Before(ws, cur)) return new WeekPlan { Rev = p.Rev }; // прошлое без плана не сохраняем

        var kept = plan?.Sessions.Where(s => s.Status != "planned" || s.Role == "custom").ToList() ?? [];
        var busy = kept.Select(s => s.Day).ToHashSet();
        var specs = Dates.Before(ws, p.StartWeek) ? [] : WeekSpecs(p, WeekIndex(p, ws));
        var fromDay = ws == cur ? Dates.DayIndex(Dates.Today()) : 0; // прошедшие дни текущей недели не планируем
        var fresh = specs.Where(s => s.Day >= fromDay && !busy.Contains(s.Day)).ToList();
        foreach (var s in fresh) s.Id = NewId();

        plan = new WeekPlan { Rev = p.Rev, Sessions = kept.Concat(fresh).OrderBy(s => s.Day).ToList() };
        state.Plans[ws] = plan;
        return plan;
    }

    /// <summary>Масштаб объёма: подгоняем аэробные сессии под доступные часы в неделю.</summary>
    public static double WeekScale(AppState state, string ws)
    {
        var p = state.Profile!;
        if (Dates.Before(ws, p.StartWeek)) return 1;
        double fixedSec = 0, flex = 0;
        foreach (var s in WeekSpecs(p, WeekIndex(p, ws)))
        {
            var w = BuildWorkout(state, s, new BuildContext { Baseline = true });
            if (w.Type is "endurance" or "recovery") flex += w.TotalSec;
            else fixedSec += w.TotalSec;
        }
        return flex == 0 ? 1 : Math.Clamp((p.Hours * 3600 - fixedSec) / flex, 0.5, 1.5);
    }

    public static Workout WorkoutFor(AppState state, string ws, Session session, double scale)
    {
        if (session.Status == "done" && session.Snapshot is not null) return session.Snapshot;
        var ctx = session.Role == "custom"
            ? new BuildContext { Minutes = session.Minutes }
            : new BuildContext { VolScale = scale, Deload = IsDeload(WeekIndex(state.Profile!, ws)) };
        return BuildWorkout(state, session, ctx);
    }

    /* ---------- отметка выполнения ---------- */
    public static string Complete(AppState state, string ws, Session session, string fb)
    {
        var w = WorkoutFor(state, ws, session, WeekScale(state, ws));
        string[] sports = w.Sport == "brick" ? ["bike", "run"] : [w.Sport];
        session.AdaptPrev = sports.ToDictionary(s => s, s => EnsureAdapt(state, s).Clone());

        var date = Dates.AddDays(ws, session.Day);
        var today = Dates.Today();
        var entry = MakeLogEntry(w, Dates.Before(today, date) ? today : date, fb);
        state.Log.Add(entry);

        session.Status = "done";
        session.Snapshot = w;
        session.LogId = entry.Id;
        session.Feedback = fb;
        return ApplyFeedback(state, w.Sport, w.Type, fb);
    }

    public static void Undo(AppState state, Session session)
    {
        if (session.LogId is not null) state.Log.RemoveAll(l => l.Id == session.LogId);
        if (session.AdaptPrev is not null)
            foreach (var (sport, adapt) in session.AdaptPrev) state.Adapt[sport] = adapt;
        Reopen(session);
    }

    public static void RemoveLog(AppState state, string id)
    {
        foreach (var s in state.Plans.Values.SelectMany(p => p.Sessions).Where(s => s.LogId == id)) Reopen(s);
        state.Log.RemoveAll(l => l.Id == id);
    }

    private static void Reopen(Session s)
    {
        s.Status = "planned";
        s.Snapshot = null;
        s.LogId = null;
        s.Feedback = null;
        s.AdaptPrev = null;
    }

    /* ---------- журнал и статистика ---------- */
    public static LogEntry MakeLogEntry(Workout w, string date, string fb) => new()
    {
        Id = NewId(), Date = date, Sport = w.Sport, Type = w.Type, Title = w.Title,
        Minutes = Round(w.TotalSec / 60.0),
        ZoneMin = w.ZoneSec.Select(s => s / 60.0).ToArray(),
        SportMin = w.SportSec.ToDictionary(kv => kv.Key, kv => kv.Value / 60.0),
        Feedback = fb, Source = "plan",
    };

    private static bool InRange(string date, string from, string to) => !Dates.Before(date, from) && !Dates.Before(to, date);

    public static List<WeekStats> WeeklyStats(AppState state, int n)
    {
        var cur = Dates.WeekStart(Dates.Today());
        var result = new List<WeekStats>();
        for (var i = n - 1; i >= 0; i--)
        {
            var ws = Dates.AddDays(cur, -7 * i);
            var we = Dates.AddDays(ws, 6);
            var sport = BaseSports.ToDictionary(s => s, _ => 0.0);
            var zones = new double[5];
            var count = 0;
            foreach (var l in state.Log.Where(l => InRange(l.Date, ws, we)))
            {
                count++;
                foreach (var (k, v) in l.SportMin) if (sport.ContainsKey(k)) sport[k] += v;
                for (var z = 0; z < Math.Min(5, l.ZoneMin.Length); z++) zones[z] += l.ZoneMin[z];
            }
            result.Add(new WeekStats(ws, Dates.Short(ws), sport, zones, count));
        }
        return result;
    }

    /// <summary>Признаки накопленной усталости по журналу.</summary>
    public static Fatigue CheckFatigue(AppState state)
    {
        var today = Dates.Today();
        var from7 = Dates.AddDays(today, -6);
        var last = state.Log.Where(l => !Dates.Before(l.Date, from7)).ToList();
        var hard = last.Count(l => l.Feedback == "hard");
        var min7 = last.Sum(l => l.Minutes);
        double prev = 0;
        for (var i = 1; i <= 3; i++)
        {
            var a = Dates.AddDays(today, -6 - 7 * i);
            var b = Dates.AddDays(today, -7 * i);
            prev += state.Log.Where(l => InRange(l.Date, a, b)).Sum(l => l.Minutes);
        }
        prev /= 3;
        var spike = prev > 0 && min7 > prev * 1.3;
        return new Fatigue(hard, min7, Round(prev), spike, hard >= 2 || (hard >= 1 && spike));
    }

    /* ---------- демо-данные ---------- */
    public static void SeedDemo(AppState state)
    {
        var cur = Dates.WeekStart(Dates.Today());
        state.Profile = new Profile
        {
            Sports = ["swim", "bike", "run"], Level = "intermediate", Hours = 8, Goal = "race",
            Age = 34, HrRest = 52, HrMax = 188, Ftp = 235, RunPace = 295, SwimCss = 102, Vo2Max = 52,
            Rev = 1, StartWeek = Dates.AddDays(cur, -56),
        };
        state.Adapt = [];
        state.Plans = [];
        state.Log = [];

        long seed = 7;
        double Rnd() { seed = (seed * 9301 + 49297) % 233280; return seed / 233280.0; }

        for (var i = 8; i >= 1; i--)
        {
            var ws = Dates.AddDays(cur, -7 * i);
            var wi = WeekIndex(state.Profile, ws);
            var specs = WeekSpecs(state.Profile, wi);
            foreach (var s in specs) s.Id = NewId();
            var scale = WeekScale(state, ws);
            foreach (var s in specs)
            {
                if (Rnd() < 0.12) { s.Status = "skipped"; continue; }
                var w = BuildWorkout(state, s, new BuildContext { VolScale = scale, Deload = IsDeload(wi) });
                var r = Rnd();
                var fb = r < 0.18 ? "easy" : r < 0.85 ? "normal" : "hard";
                var entry = MakeLogEntry(w, Dates.AddDays(ws, s.Day), fb);
                s.Snapshot = w;
                s.Status = "done";
                s.LogId = entry.Id;
                s.Feedback = fb;
                state.Log.Add(entry);
                ApplyFeedback(state, w.Sport, w.Type, fb);
            }
            state.Plans[ws] = new WeekPlan { Rev = 1, Sessions = specs };
        }
    }
}
