using System.Windows;
using System.Windows.Controls;
using AeroTri.Core;
using AeroTri.Ui;

namespace AeroTri.Views;

internal static class GeneratorView
{
    public static FrameworkElement Build(MainWindow host)
    {
        var state = host.State;
        var view = host.View;
        var p = state.Profile!;

        var available = p.Sports.ToList();
        if (available.Contains("bike") && available.Contains("run")) available.Add("brick");
        if (view.GenSport is null || !available.Contains(view.GenSport)) view.GenSport = available[0];

        var types = view.GenSport == "brick" ? [("brick", "Кирпич")] : Engine.Types;
        if (types.All(t => t.Item1 != view.GenType)) view.GenType = types[0].Item1;

        var sport = U.Combo(available.Select(k => (k, $"{Engine.SportIcon(k)} {Engine.SportName(k)}")), view.GenSport);
        sport.SelectionChanged += (_, _) => { view.GenSport = sport.Value(); host.Refresh(); };
        var type = U.Combo(types, view.GenType);
        type.SelectionChanged += (_, _) => view.GenType = type.Value();
        var minutes = U.Input(view.GenMinutes, "Пусто — подобрать автоматически");
        minutes.TextChanged += (_, _) => view.GenMinutes = minutes.Text;
        var presets = new[] { 30, 45, 60, 90, 120 }
            .Select(m => (UIElement)U.Button($"{m} мин", () => minutes.Text = m.ToString(), small: true)).ToArray();

        void Generate()
        {
            int? target = int.TryParse(view.GenMinutes, out var m) ? Math.Clamp(m, 20, 360) : null;
            var spec = new Session { Sport = view.GenSport!, Type = view.GenSport == "brick" ? "brick" : view.GenType };
            var workout = Engine.BuildWorkout(state, spec, new BuildContext { Minutes = target });
            spec.Minutes = target;
            view.GenResult = (spec, workout);
            host.Refresh();
        }

        var form = U.Card(U.Stack(12,
            U.H2("Генератор тренировок"),
            U.Muted("Сложность подбирается из вашего профиля и истории отметок «легко / нормально / тяжело»."),
            U.Even(12, U.Field("Вид спорта", sport), U.Field("Тип тренировки", type), U.Field("Время, мин (необязательно)", minutes)),
            U.Wrap(8, presets),
            U.Row(0, U.Button("Сгенерировать", Generate, primary: true))));

        FrameworkElement? result = null;
        if (view.GenResult is { } generated)
        {
            var (spec, w) = generated;
            var day = U.Combo(Dates.WdFull.Select((name, i) => (i.ToString(), name)), Dates.DayIndex(Dates.Today()).ToString());
            day.Width = 160;
            var label = U.Muted("Добавить в текущую неделю:");
            label.VerticalAlignment = VerticalAlignment.Center;

            var add = U.Button("Добавить в план", () =>
            {
                var current = Dates.WeekStart(Dates.Today());
                var plan = Engine.EnsureWeek(state, current);
                plan.Sessions.Add(new Session
                {
                    Id = Engine.NewId(), Day = int.Parse(day.Value()), Sport = spec.Sport, Type = spec.Type,
                    Role = "custom", Minutes = spec.Minutes ?? Engine.Round(w.TotalSec / 60.0),
                });
                plan.Sessions = plan.Sessions.OrderBy(s => s.Day).ToList();
                host.Save();
                view.PlanWeek = current;
                view.PlanSelected = null;
                host.Toast("Тренировка добавлена в план.");
                host.Navigate("plan");
            }, primary: true);

            result = WorkoutCard.Build(w, p, U.Row(10, label, day, add, U.Button("Пересоздать", Generate)));
        }

        return U.Stack(16, form, result);
    }
}
