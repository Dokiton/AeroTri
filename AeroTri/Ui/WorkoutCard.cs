using System.Windows;
using System.Windows.Controls;
using AeroTri.Core;

namespace AeroTri.Ui;

/// <summary>Карточка тренировки: метрики, профиль интенсивности, этапы, эффект и советы.</summary>
internal static class WorkoutCard
{
    private sealed record Segment(int Sec, int Zone, string Label);

    public static FrameworkElement Build(Workout w, Profile p, UIElement? actions)
    {
        var sportBrush = w.Sport is "swim" or "bike" or "run" ? char.ToUpper(w.Sport[0]) + w.Sport[1..] : "Text";
        var header = U.Wrap(10,
            U.Badge($"{Engine.SportIcon(w.Sport)} {Engine.SportName(w.Sport)}", sportBrush),
            U.Text(w.Title, 21, bold: true),
            w.Deload ? U.Badge("Разгрузочная неделя", "Warn") : null,
            w.Level is { } level ? U.Badge($"Уровень {level.Index + 1} из {level.Max + 1}") : null);

        var mainZone = Enumerable.Range(0, 5).OrderByDescending(i => w.ZoneSec[i]).First();
        var hard = w.ZoneSec[3] + w.ZoneSec[4];
        var metrics = U.Even(10,
            Stat("Длительность", Engine.FmtDur(w.TotalSec)),
            Stat("Основная зона", $"Z{mainZone + 1} · {Engine.Round(w.ZoneSec[mainZone] / 60.0)} мин"),
            Stat("Тяжёлая работа Z4–5", hard > 0 ? $"{Engine.Round(hard / 60.0)} мин" : "—"));

        var steps = U.Stack(8, w.Blocks.Select(b => (UIElement?)Step(p, b)).ToArray());
        var effect = U.Stack(4, U.H3("Тренировочный эффект"), U.Muted(w.Effect));
        var tips = U.Stack(4, [U.H3("Как выполнять"), .. w.Tips.Select(t => (UIElement?)U.Muted("•  " + t))]);

        return U.Card(U.Stack(14, header, metrics, IntensityProfile(w), ZoneStrip(w), steps, effect, tips, actions));
    }

    private static Border Stat(string label, string value) => U.Box(U.Stack(2, U.Muted(label, 12), U.Text(value, 20, bold: true)));

    private static IEnumerable<Segment> Segments(Workout w)
    {
        foreach (var b in w.Blocks)
        {
            if (!b.IsInterval) { yield return new Segment(b.Sec, b.Zone, b.Name); continue; }
            for (var s = 0; s < b.Sets; s++)
            {
                for (var r = 0; r < b.Reps; r++)
                {
                    yield return new Segment(b.WorkSec, b.WorkZone, b.Name + " · работа");
                    if (r < b.Reps - 1) yield return new Segment(b.RestSec, b.RestZone, "Отдых");
                }
                if (s < b.Sets - 1) yield return new Segment(b.SetRestSec, 1, "Отдых между сериями");
            }
        }
    }

    // Ширина столбца пропорциональна времени, высота — номеру зоны.
    private static Border IntensityProfile(Workout w)
    {
        const double height = 78;
        var grid = new Grid { Height = height };
        foreach (var segment in Segments(w))
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1, segment.Sec), GridUnitType.Star) });
            var bar = new Border
            {
                Height = height * (0.18 + segment.Zone * 0.16),
                VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(3, 3, 0, 0),
                Margin = new Thickness(0, 0, 1, 0),
                ToolTip = $"{segment.Label} · {Engine.FmtClock(segment.Sec)} · Z{segment.Zone}",
            }.Res(Border.BackgroundProperty, "Z" + segment.Zone);
            Grid.SetColumn(bar, grid.ColumnDefinitions.Count - 1);
            grid.Children.Add(bar);
        }
        return U.Box(grid, padding: 6);
    }

    private static StackPanel ZoneStrip(Workout w)
    {
        var bar = new Grid { Height = 8 };
        var legend = new WrapPanel();
        for (var i = 0; i < 5; i++)
        {
            var sec = w.ZoneSec[i];
            if (sec <= 0) continue;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sec, GridUnitType.Star) });
            var part = new Border { Margin = new Thickness(0, 0, 1, 0) }.Res(Border.BackgroundProperty, "Z" + (i + 1));
            Grid.SetColumn(part, bar.ColumnDefinitions.Count - 1);
            bar.Children.Add(part);
            if (sec >= 60)
                legend.Children.Add(U.Row(5,
                    new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center }.Res(Border.BackgroundProperty, "Z" + (i + 1)),
                    U.Muted($"Z{i + 1} {Engine.Round(sec / 60.0)} мин", 12)).Margin(0, 0, 14));
        }
        return U.Stack(6, bar, legend);
    }

    private static UIElement?[] Targets(Profile p, string sport, int zone)
    {
        var t = Engine.Targets(p, sport, zone);
        return
        [
            U.Metric("ЧСС", $"{t.HrLo}–{t.HrHi}", sport == "swim" ? "уд/мин (в воде ниже на ~8)" : "уд/мин"),
            t.Power is { } pw ? U.Metric("Мощность", $"{pw.Lo}–{pw.Hi} Вт") : null,
            t.Pace is { } pc ? U.Metric("Темп", $"{Engine.FmtClock(pc.Lo)}–{Engine.FmtClock(pc.Hi)} {pc.Unit}") : null,
            t.Power is null && t.Pace is null ? U.Metric("RPE", t.RpeShort + "/10", t.Rpe) : null,
        ];
    }

    private static Border Step(Profile p, Block b)
    {
        string time;
        StackPanel body;
        if (!b.IsInterval)
        {
            time = b.Sec < 600 ? Engine.FmtClock(b.Sec) : Engine.FmtDur(b.Sec);
            var distance = Engine.Distance(p, b.Sport, b.Zone, b.Sec);
            body = U.Stack(5,
                U.Row(8, U.Text(b.Name, 14, bold: true), distance is null ? null : U.Muted(distance, 12.5)),
                b.Note is null ? null : U.Muted(b.Note, 12.5),
                U.Wrap(8, [U.ZoneChip(b.Zone), .. Targets(p, b.Sport, b.Zone)]));
        }
        else
        {
            time = (b.Sets > 1 ? $"{b.Sets} × " : "") + $"{b.Reps} × {Engine.FmtClock(b.WorkSec)}";
            var distance = Engine.Distance(p, b.Sport, b.WorkZone, b.WorkSec);
            body = U.Stack(5,
                U.Text(b.Name, 14, bold: true),
                b.Note is null ? null : U.Muted(b.Note, 12.5),
                Line($"Работа {Engine.FmtClock(b.WorkSec)}" + (distance is null ? "" : " " + distance), p, b.Sport, b.WorkZone, bold: true),
                Line($"Отдых {Engine.FmtClock(b.RestSec)}", p, b.Sport, b.RestZone),
                b.Sets > 1 ? Line($"Между сериями {Engine.FmtClock(b.SetRestSec)}", p, b.Sport, 1) : null);
        }

        var timeText = U.Text(time, 15, b.IsInterval ? "Accent" : "Text", bold: true);
        return U.Box(U.Columns(12, ("110", timeText), ("*", body)));
    }

    private static Grid Line(string label, Profile p, string sport, int zone, bool bold = false) =>
        U.Columns(8,
            ("170", U.Text(label, 12.5, bold ? "Text" : "Muted", bold)),
            ("*", U.Wrap(8, [U.ZoneChip(zone), .. Targets(p, sport, zone)])));
}
