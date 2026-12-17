using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AeroTri.Core;
using AeroTri.Ui;

namespace AeroTri.Views;

internal static class ProgressView
{
    public static FrameworkElement Build(MainWindow host)
    {
        var state = host.State;
        var weeks = Engine.WeeklyStats(state, 8);
        var labels = weeks.Select(w => w.Label).ToList();

        var volume = StackedChart.Build(labels,
            Engine.BaseSports.Select(s => new ChartSeries(Engine.SportName(s), char.ToUpper(s[0]) + s[1..], weeks.Select(w => w.Sport[s] / 60).ToArray())).ToList());

        string[] zoneNames = ["Z1 Восстановление", "Z2 Аэробная", "Z3 Темп", "Z4 Порог", "Z5 VO2max"];
        var intensity = StackedChart.Build(labels,
            zoneNames.Select((name, i) => new ChartSeries(name, "Z" + (i + 1), weeks.Select(w => w.Zones[i] / 60).ToArray())).ToList());

        var last4 = weeks.TakeLast(4).ToList();
        var zones = Enumerable.Range(0, 5).Select(i => last4.Sum(w => w.Zones[i])).ToArray();
        var total = zones.Sum();
        int Share(int from, int to) => total > 0 ? Engine.Round(zones[from..to].Sum() / total * 100) : 0;
        var thisWeek = weeks[^1];
        var cutoff = Dates.AddDays(Dates.Today(), -27);
        var recent = state.Log.Where(l => !Dates.Before(l.Date, cutoff)).ToList();

        var tiles = U.Even(12,
            Tile("Эта неделя", Engine.Decimal1(thisWeek.TotalMinutes / 60) + " ч", $"{thisWeek.Count} трен."),
            Tile("Последние 4 недели", Engine.Decimal1(last4.Sum(w => w.TotalMinutes) / 60) + " ч", $"{last4.Sum(w => w.Count)} трен."),
            Tile("Интенсивность (4 нед.)", total > 0 ? $"{Share(0, 2)} / {Share(2, 3)} / {Share(3, 5)}" : "—", "лёгкая / темп / тяжёлая, %"),
            Tile("Самочувствие (4 нед.)", $"{recent.Count(l => l.Feedback == "easy")} · {recent.Count(l => l.Feedback == "normal")} · {recent.Count(l => l.Feedback == "hard")}", "легко · норм. · тяжело"));

        var charts = U.Even(16,
            U.Card(U.Stack(8, U.H2("Объём по видам спорта"), U.Muted("Часов в неделю, последние 8 недель", 12), volume)),
            U.Card(U.Stack(8, U.H2("Интенсивность по зонам"), U.Muted("Часов в неделю; около 80% — Z1–Z2", 12), intensity)));

        return U.Stack(16, U.H1("Прогресс"), tiles, charts, Journal(host), ManualForm(host));
    }

    private static Border Tile(string label, string value, string note)
    {
        var tile = U.Card(U.Stack(2, U.Muted(label, 12), U.Text(value, 25, bold: true), U.Muted(note, 11.5)));
        tile.Padding = new Thickness(14);
        return tile;
    }

    private static Grid JournalRow(UIElement date, UIElement title, UIElement time, UIElement zones, UIElement feeling, UIElement action) =>
        U.Columns(8, ("80", date), ("*", title), ("80", time), ("180", zones), ("110", feeling), ("44", action));

    private static Border Journal(MainWindow host)
    {
        var rows = host.State.Log.OrderByDescending(l => l.Date, StringComparer.Ordinal).Take(40).ToList();
        if (rows.Count == 0)
            return U.Card(U.Stack(8, U.H2("Журнал"), U.Muted("Пока пусто. Отмечайте выполненные тренировки в плане или добавьте запись вручную.")));

        var items = new List<UIElement?>
        {
            U.H2("Журнал"),
            JournalRow(U.Muted("Дата"), U.Muted("Тренировка"), U.Muted("Время"), U.Muted("Зоны (мин)"), U.Muted("Ощущение"), new Border()),
        };
        foreach (var l in rows)
        {
            var zones = new StackPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < Math.Min(5, l.ZoneMin.Length); i++)
            {
                if (l.ZoneMin[i] < 1) continue;
                var chip = U.ZoneChip(i + 1, withName: false);
                ((TextBlock)chip.Child).Text = Engine.Round(l.ZoneMin[i]).ToString();
                chip.ToolTip = $"Z{i + 1}: {Engine.Round(l.ZoneMin[i])} мин";
                chip.Margin = new Thickness(0, 0, 3, 0);
                zones.Children.Add(chip);
            }
            var remove = U.Button("✕", () => { Engine.RemoveLog(host.State, l.Id); host.Save(); host.Refresh(); }, small: true);
            remove.ToolTip = "Удалить запись";
            var line = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 0, 0),
                Child = JournalRow(
                    U.Text(Dates.Short(l.Date), 13),
                    U.Text($"{Engine.SportIcon(l.Sport)} {l.Title}", 13),
                    U.Text($"{l.Minutes} мин", 13),
                    zones,
                    U.Badge(Engine.FeedbackName(l.Feedback), l.Feedback == "hard" ? "Z5" : l.Feedback == "easy" ? "Z2" : "Muted"),
                    remove),
            }.Res(Border.BorderBrushProperty, "Line");
            items.Add(line);
        }
        return U.Card(U.Stack(6, [.. items]));
    }

    private static Border ManualForm(MainWindow host)
    {
        var sport = U.Combo(Engine.BaseSports.Select(k => (k, Engine.SportName(k))), "run");
        var date = new DatePicker { SelectedDate = DateTime.Today, DisplayDateEnd = DateTime.Today, MinHeight = 34 };
        var minutes = U.Input("", "Длительность в минутах");
        var zone = U.Combo(Enumerable.Range(1, 5).Select(z => (z.ToString(), $"Z{z} · {Engine.ZoneName(z)}")), "2");
        var feeling = U.Combo(Engine.Feedback, "normal");

        void Add()
        {
            if (!int.TryParse(minutes.Text, out var min) || min < 5 || min > 600 || date.SelectedDate is not { } picked || picked.Date > DateTime.Today)
            {
                host.Toast("Укажите дату (не позже сегодняшней) и длительность от 5 до 600 минут.");
                return;
            }
            var z = int.Parse(zone.Value());
            var zoneMin = new double[5];
            zoneMin[z - 1] = min;
            var type = z >= 5 ? "vo2" : z == 4 ? "threshold" : z == 3 ? "tempo" : z == 1 ? "recovery" : "endurance";
            var key = sport.Value();
            host.State.Log.Add(new LogEntry
            {
                Id = Engine.NewId(), Date = picked.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Sport = key, Type = type,
                Title = "Ручная запись · " + Engine.SportName(key), Minutes = min, ZoneMin = zoneMin,
                SportMin = new() { [key] = min }, Feedback = feeling.Value(), Source = "manual",
            });
            var message = Engine.ApplyFeedback(host.State, key, type, feeling.Value());
            host.Save();
            host.Toast("Добавлено. " + message);
            host.Refresh();
        }

        return U.Card(U.Stack(12,
            U.H3("Добавить тренировку вручную"),
            U.Even(12, U.Field("Вид", sport), U.Field("Дата", date), U.Field("Минут", minutes), U.Field("Основная зона", zone), U.Field("Ощущение", feeling)),
            U.Row(0, U.Button("Добавить в журнал", Add))));
    }
}
