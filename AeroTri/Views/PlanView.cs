using System.Windows;
using System.Windows.Controls;
using AeroTri.Core;
using AeroTri.Ui;

namespace AeroTri.Views;

internal static class PlanView
{
    public static FrameworkElement Build(MainWindow host)
    {
        var state = host.State;
        var view = host.View;
        var p = state.Profile!;
        var today = Dates.Today();
        var current = Dates.WeekStart(today);
        var ws = view.PlanWeek ??= current;

        var plan = Engine.EnsureWeek(state, ws);
        host.Save();
        var scale = plan.Sessions.Count > 0 ? Engine.WeekScale(state, ws) : 1;
        var items = plan.Sessions.Select(s => (Session: s, Workout: Engine.WorkoutFor(state, ws, s, scale))).ToList();
        var wi = Engine.WeekIndex(p, ws);

        if (items.All(x => x.Session.Id != view.PlanSelected))
        {
            var t = ws == current ? Dates.DayIndex(today) : -1;
            var pick = items.FirstOrDefault(x => x.Session.Day == t).Session
                       ?? items.FirstOrDefault(x => x.Session.Status == "planned" && x.Session.Day >= t).Session
                       ?? items.FirstOrDefault().Session;
            view.PlanSelected = pick?.Id;
        }

        var weekEnd = Dates.AddDays(ws, 6);
        var plannedSec = items.Where(x => x.Session.Status != "skipped").Sum(x => x.Workout.TotalSec);
        var doneSec = state.Log.Where(l => !Dates.Before(l.Date, ws) && !Dates.Before(weekEnd, l.Date)).Sum(l => l.Minutes * 60);
        var percent = plannedSec > 0 ? Math.Min(100, doneSec / plannedSec * 100) : 0;

        void Go(string week)
        {
            view.PlanWeek = week;
            view.PlanSelected = null;
            view.FeedbackFor = null;
            host.Refresh();
        }

        var todayButton = U.Button("Сегодня", () => Go(current));
        todayButton.IsEnabled = ws != current;
        var navigation = U.Row(8, U.Button("←", () => Go(Dates.AddDays(ws, -7))), todayButton, U.Button("→", () => Go(Dates.AddDays(ws, 7))));
        navigation.VerticalAlignment = VerticalAlignment.Bottom;
        var title = U.Stack(4,
            U.H1($"{Dates.Short(ws)} – {Dates.Short(weekEnd)}"),
            U.Row(8, U.Muted(wi >= 0 ? $"Неделя {wi % 4 + 1} из 4 цикла" : "До начала плана"), Engine.IsDeload(wi) ? U.Badge("разгрузка", "Warn") : null));

        var totals = U.Stack(6,
            U.Row(22,
                U.Rich($"Выполнено **{Engine.FmtHours(doneSec)}**"),
                U.Rich($"План **{Engine.FmtHours(plannedSec)}**"),
                U.Rich($"Цель **{p.Hours} ч**")),
            U.ProgressBar(percent));

        var fatigue = Engine.CheckFatigue(state);
        var banner = fatigue.Warn
            ? U.Box(U.Text($"⚠ За последние 7 дней тяжёлых тренировок: {fatigue.Hard}" + (fatigue.Spike ? ", объём вырос более чем на 30%" : "")
                           + ". Нагрузка в плане уже снижена — добавьте лёгкий день и сон.", 13.5, "Warn"))
            : null;

        var days = new UIElement[7];
        for (var i = 0; i < 7; i++)
        {
            var date = Dates.AddDays(ws, i);
            var content = new List<UIElement?>
            {
                U.Columns(4, ("*", U.Text(Dates.Wd[i], 13, bold: true)), ("auto", U.Muted(Dates.Short(date), 12))),
            };
            var here = items.Where(x => x.Session.Day == i).ToList();
            var manual = state.Log.Where(l => l.Date == date && l.Source == "manual").ToList();
            content.AddRange(here.Select(x => (UIElement?)SessionTile(host, x.Session, x.Workout, Dates.Before(date, today))));
            content.AddRange(manual.Select(l => (UIElement?)U.Box(U.Stack(2,
                U.Text($"{Engine.SportIcon(l.Sport)} Ручная запись", 12.5, bold: true),
                U.Muted($"{l.Minutes} мин · ✓", 11.5)), padding: 8, radius: 10)));
            if (here.Count == 0 && manual.Count == 0) content.Add(U.Muted("Отдых", 12));

            var day = new Border
            {
                Child = U.Stack(6, [.. content]), CornerRadius = new CornerRadius(12), Padding = new Thickness(8),
                BorderThickness = new Thickness(date == today ? 2 : 1), MinHeight = 118,
            };
            days[i] = day.Res(Border.BackgroundProperty, "Surface").Res(Border.BorderBrushProperty, date == today ? "Accent" : "Line");
        }

        var selected = items.FirstOrDefault(x => x.Session.Id == view.PlanSelected);
        var detail = selected.Session is not null
            ? WorkoutCard.Build(selected.Workout, p, Actions(host, ws, selected.Session))
            : U.Card(U.Muted(Dates.Before(ws, current) ? "Для этой недели плана нет." : "На этой неделе тренировок нет.", 14));

        return U.Stack(14,
            U.Columns(12, ("*", title), ("auto", navigation)),
            totals,
            banner,
            U.Even(8, days),
            detail);
    }

    private static Button SessionTile(MainWindow host, Session session, Workout w, bool past)
    {
        var stripe = w.Type switch { "recovery" => "Z1", "tempo" or "brick" => "Z3", "threshold" => "Z4", "vo2" => "Z5", _ => "Z2" };
        var status = session.Status switch { "done" => " · ✓", "skipped" => " · пропуск", _ => past ? " · не выполнено" : "" };
        var marker = new Border { Width = 4, CornerRadius = new CornerRadius(2) }.Res(Border.BackgroundProperty, stripe);
        var text = U.Stack(2,
            U.Text($"{Engine.SportIcon(w.Sport)} {w.Title}", 12.5, bold: true),
            U.Muted(Engine.FmtDur(w.TotalSec) + status, 11.5));

        var button = new Button
        {
            Content = U.Columns(6, ("4", marker), ("*", text)),
            Padding = new Thickness(7),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Opacity = session.Status == "planned" ? 1 : session.Status == "done" ? 0.75 : 0.5,
            ToolTip = w.Title,
        }.Res(FrameworkElement.StyleProperty, "AppButton");
        if (session.Id == host.View.PlanSelected) button.SetResourceReference(Control.BorderBrushProperty, "Accent");
        button.Click += (_, _) =>
        {
            host.View.PlanSelected = session.Id;
            host.View.FeedbackFor = null;
            host.Refresh();
        };
        return button;
    }

    private static FrameworkElement Actions(MainWindow host, string ws, Session session)
    {
        void Done()
        {
            host.Save();
            host.Refresh();
        }

        if (session.Status == "done")
            return U.Row(10,
                U.Badge("✓ Выполнено · " + Engine.FeedbackName(session.Feedback), session.Feedback == "hard" ? "Z5" : "Z2"),
                U.Button("Отменить", () => { Engine.Undo(host.State, session); Done(); }, small: true));

        if (session.Status == "skipped")
            return U.Row(10, U.Badge("Пропущено"), U.Button("Вернуть в план", () => { Engine.Undo(host.State, session); Done(); }, small: true));

        if (host.View.FeedbackFor == session.Id)
        {
            var buttons = Engine.Feedback.Select(f => (UIElement?)U.Button(f.Name, () =>
            {
                var message = Engine.Complete(host.State, ws, session, f.Key);
                host.View.FeedbackFor = null;
                host.Toast($"Записано: «{f.Name.ToLowerInvariant()}». Следующая нагрузка → {message}");
                Done();
            })).ToArray();
            return U.Stack(8,
                U.H3("Как прошла тренировка?"),
                U.Row(8, buttons),
                U.Muted("Оценка определит нагрузку следующих тренировок.", 12),
                U.Row(0, U.Button("Отмена", () => { host.View.FeedbackFor = null; host.Refresh(); }, small: true)));
        }

        var day = U.Combo(Dates.WdFull.Select((name, i) => (i.ToString(), name)), session.Day.ToString());
        day.Width = 160;
        day.SelectionChanged += (_, _) => { session.Day = int.Parse(day.Value()); Done(); };
        var label = U.Muted("День:");
        label.VerticalAlignment = VerticalAlignment.Center;
        return U.Row(10,
            U.Button("Выполнено", () => { host.View.FeedbackFor = session.Id; host.Refresh(); }, primary: true),
            U.Button("Пропустить", () => { session.Status = "skipped"; Done(); }),
            label, day);
    }
}
