using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AeroTri.Core;
using AeroTri.Ui;
using Microsoft.Win32;

namespace AeroTri.Views;

internal static class ProfileView
{
    private static string Str(double? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>Экран вкладки, которой нужен профиль.</summary>
    public static FrameworkElement NeedsProfile(MainWindow host, string route)
    {
        var (title, text) = route switch
        {
            "plan" => ("План на неделю", "Недельный план строится по вашим видам спорта, доступным часам и цели."),
            "generator" => ("Генератор тренировок", "Чтобы подобрать зоны и сложность тренировки, нужны ваши базовые метрики."),
            _ => ("Прогресс", "Здесь появятся графики объёма и интенсивности и журнал тренировок."),
        };
        var buttons = U.Row(10,
            U.Button("Заполнить профиль", () => host.Navigate("profile"), primary: true),
            U.Button("Демо-профиль с историей", () => host.LoadDemo(route)));
        buttons.HorizontalAlignment = HorizontalAlignment.Center;
        var message = U.Muted(text, 14);
        message.TextAlignment = TextAlignment.Center;
        return U.Stack(14, U.H1(title), U.Card(U.Stack(16, message, buttons).Margin(0, 20, 0, 20)));
    }

    public static FrameworkElement Build(MainWindow host)
    {
        var p = host.State.Profile;
        var first = p is null;

        var sports = Engine.BaseSports.ToDictionary(k => k, k =>
            U.Chip($"{Engine.SportIcon(k)} {Engine.SportName(k)}", p?.Sports.Contains(k) ?? k == "run"));
        var level = U.Combo(Engine.Levels, p?.Level ?? "intermediate");
        var hours = U.Input(Str(p?.Hours ?? 6));
        var goal = U.Combo(Engine.Goals, p?.Goal ?? "base");
        var hrRest = U.Input(Str(p?.HrRest), "например, 55");
        var hrMax = U.Input(Str(p?.HrMax), "например, 188");
        var age = U.Input(Str(p?.Age), "например, 35");
        var ftp = U.Input(Str(p?.Ftp), "например, 220");
        var runPace = U.Input(p?.RunPace is { } rp ? Engine.FmtClock(rp) : "", "м:сс, например 5:00");
        var swimCss = U.Input(p?.SwimCss is { } css ? Engine.FmtClock(css) : "", "м:сс, например 1:45");
        var vo2 = U.Input(Str(p?.Vo2Max), "например, 50");
        var errors = U.Text("", 13, "Danger");
        errors.Visibility = Visibility.Collapsed;

        void Submit()
        {
            var errs = new List<string>();
            double? Num(TextBox box, string name)
            {
                var s = box.Text.Trim().Replace(',', '.');
                if (s.Length == 0) return null;
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)) return v;
                errs.Add($"{name}: введите число.");
                return null;
            }

            var chosen = Engine.BaseSports.Where(k => sports[k].IsChecked == true).ToList();
            var h = Num(hours, "Время в неделю");
            var rest = Num(hrRest, "Пульс покоя");
            var max = Num(hrMax, "Максимальный пульс");
            var years = Num(age, "Возраст");
            var watts = Num(ftp, "FTP");
            var vo2Max = Num(vo2, "VO2max");
            double? pace = Engine.ParseClock(runPace.Text);
            double? swim = Engine.ParseClock(swimCss.Text);

            if (chosen.Count == 0) errs.Add("Выберите хотя бы один вид спорта.");
            if (h is null or < 1 or > 25) errs.Add("Время в неделю: от 1 до 25 часов.");
            if (max is null && years is null) errs.Add("Укажите максимальный пульс или возраст — по ним считаются зоны.");
            if (max is < 120 or > 230) errs.Add("Максимальный пульс должен быть в пределах 120–230.");
            if (rest is < 30 or > 100) errs.Add("Пульс покоя: 30–100 уд/мин.");
            if (max - rest < 40) errs.Add("Максимальный пульс должен быть заметно выше пульса покоя.");
            if (years is < 10 or > 90) errs.Add("Возраст: 10–90 лет.");
            if (watts is < 50 or > 600) errs.Add("FTP: 50–600 Вт.");
            if (runPace.Text.Trim().Length > 0 && pace is null or < 120 or > 600) errs.Add("Темп бега: формат м:сс, от 2:00 до 10:00 на км.");
            if (swimCss.Text.Trim().Length > 0 && swim is null or < 60 or > 240) errs.Add("CSS: формат м:сс, от 1:00 до 4:00 на 100 м.");

            if (errs.Count > 0)
            {
                errors.Text = string.Join("\n", errs);
                errors.Visibility = Visibility.Visible;
                errors.BringIntoView();
                return;
            }

            var prev = host.State.Profile;
            host.State.Profile = new Profile
            {
                Sports = chosen, Level = level.Value(), Hours = h!.Value, Goal = goal.Value(),
                Age = years, HrRest = rest, HrMax = max, Ftp = watts, RunPace = pace, SwimCss = swim, Vo2Max = vo2Max,
                Rev = (prev?.Rev ?? 0) + 1,
                StartWeek = prev?.StartWeek ?? Dates.WeekStart(Dates.Today()),
            };
            if (prev is null) { host.State.Adapt = []; host.State.Plans = []; }
            host.Save();
            host.Toast(prev is null ? "Профиль создан — вот ваша первая неделя." : "Профиль сохранён, план пересчитан.");
            if (prev is null) host.Navigate("plan");
            else host.Refresh();
        }

        var save = U.Button(first ? "Создать план" : "Сохранить и пересчитать", Submit, primary: true);
        save.IsDefault = true;

        var form = U.Card(U.Stack(14,
            U.H2("Профиль и калибровка"),
            U.H3("1. Ваши цели"),
            U.Field("Виды спорта", U.Wrap(8, sports.Values.ToArray<UIElement>())),
            U.Even(12, U.Field("Уровень подготовки", level), U.Field("Время в неделю, часов", hours), U.Field("Цель", goal)),
            U.H3("2. Базовые метрики"),
            U.Even(12, U.Field("Пульс покоя, уд/мин", hrRest, "Утром, лёжа, до подъёма"), U.Field("Максимальный пульс", hrMax, "Если не знаете — укажите возраст"), U.Field("Возраст", age)),
            U.Even(12, U.Field("FTP, Вт (вело)", ftp), U.Field("Пороговый темп бега, мин/км", runPace, "м:сс"), U.Field("CSS плавания, мин/100 м", swimCss, "м:сс")),
            U.Even(12, U.Field("VO2max (если известен)", vo2, "мл/кг/мин"), new Border(), new Border()),
            U.Muted("Без FTP или темпа зоны будут показаны по пульсу и ощущениям (RPE)."),
            Calculators(hrMax, age, hrRest, ftp, runPace, swimCss, vo2),
            errors,
            U.Row(10, save, first ? U.Button("Демо-профиль с историей", () => host.LoadDemo("progress")) : null)));

        var page = U.Stack(16,
            first ? U.Stack(6, U.H1("Выносливость без угадывания"), U.Muted("Укажите виды спорта и базовые метрики — приложение построит зоны, недельный план и интервальные тренировки (4×4, 5×3, Z2), а нагрузка будет подстраиваться по вашим отметкам «легко / нормально / тяжело». Данные хранятся только на этом компьютере.", 14)) : null,
            form);
        if (p is not null)
        {
            page.Children.Add(Zones(p).Margin(0, 16));
            page.Children.Add(Data(host).Margin(0, 16));
        }
        return page;
    }

    private static Expander Calculators(TextBox hrMax, TextBox age, TextBox hrRest, TextBox ftp, TextBox runPace, TextBox swimCss, TextBox vo2)
    {
        Border Calc(string title, (string Label, TextBox Box)[] inputs, Func<string> run)
        {
            var output = U.Text("", 12.5, "Z2");
            var items = new List<UIElement?> { U.H3(title) };
            items.AddRange(inputs.Select(i => (UIElement?)U.Field(i.Label, i.Box)));
            items.Add(U.Button("Рассчитать", () => output.Text = run(), small: true));
            items.Add(output);
            var box = U.Box(U.Stack(8, [.. items]));
            box.Width = 290;
            return box;
        }

        var power = U.Input("");
        var thresholdPace = U.Input("");
        var t200 = U.Input("");
        var t400 = U.Input("");
        var years = U.Input("");

        var panel = U.Wrap(10,
            Calc("FTP по 20-минутному тесту", [("Средняя мощность, Вт", power)], () =>
            {
                if (!double.TryParse(power.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) || w <= 0) return "Введите значение";
                ftp.Text = Engine.Round(w * 0.95).ToString();
                return "FTP заполнен ✓";
            }),
            Calc("Пороговый темп бега", [("Средний темп 30-мин максимума, м:сс", thresholdPace)], () =>
            {
                if (Engine.ParseClock(thresholdPace.Text) is not { } seconds || seconds <= 0) return "Введите значение";
                runPace.Text = Engine.FmtClock(seconds);
                return "Темп заполнен ✓";
            }),
            Calc("CSS по заплывам 200 и 400 м", [("Время 200 м, м:сс", t200), ("Время 400 м, м:сс", t400)], () =>
            {
                var a = Engine.ParseClock(t200.Text);
                var b = Engine.ParseClock(t400.Text);
                if (a is not > 0 || b is not > 0 || b <= a) return "Формат м:сс (400 м больше 200 м)";
                swimCss.Text = Engine.FmtClock(Engine.Round((b.Value - a.Value) / 2.0));
                return $"CSS = {swimCss.Text} на 100 м ✓";
            }),
            Calc("Максимальный пульс по возрасту", [("Возраст", years)], () =>
            {
                if (!int.TryParse(years.Text, out var y) || y <= 0) return "Введите значение";
                hrMax.Text = Engine.Round(208 - 0.7 * y).ToString();
                age.Text = y.ToString();
                return "Пульс заполнен ✓";
            }),
            Calc("Оценка VO2max (формула Уса)", [], () =>
            {
                static double? Read(TextBox b) => double.TryParse(b.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
                if (Read(hrRest) is not { } rest) return "Укажите пульс покоя";
                var v = Engine.EstimateVo2(Engine.HrMax(new Profile { HrMax = Read(hrMax), Age = Read(age) }), rest);
                vo2.Text = v.ToString();
                return $"≈ {v} мл/кг/мин ✓ (оценка, ±10%)";
            }));

        return new Expander { Header = "Калькуляторы тестов", Content = panel.Margin(0, 10) }.Res(Control.ForegroundProperty, "Text");
    }

    private static FrameworkElement Zones(Profile p)
    {
        var sections = new List<UIElement?>
        {
            U.H2("Ваши зоны"),
            U.Muted($"Пульс — по резерву ЧСС (Карвонен): покой {Engine.HrRest(p)}, максимум {Engine.HrMax(p)}. Мощность — % от FTP, темп — % от порогового темпа."),
        };
        foreach (var sport in Engine.BaseSports.Where(p.Sports.Contains))
        {
            var rows = new List<UIElement?>
            {
                U.H3($"{Engine.SportIcon(sport)} {Engine.SportName(sport)}"),
                Row(U.Muted("Зона"), U.Muted("ЧСС"), U.Muted(sport == "bike" ? "Мощность" : "Темп"), U.Muted("RPE")),
            };
            for (var z = 1; z <= 5; z++)
            {
                var t = Engine.Targets(p, sport, z);
                var extra = t.Power is { } pw ? $"{pw.Lo}–{pw.Hi} Вт" : t.Pace is { } pc ? $"{Engine.FmtClock(pc.Lo)}–{Engine.FmtClock(pc.Hi)} {pc.Unit}" : "—";
                rows.Add(Row(U.ZoneChip(z), U.Text($"{t.HrLo}–{t.HrHi}"), U.Text(extra), U.Text(t.RpeShort)));
            }
            sections.Add(U.Stack(6, [.. rows]));
        }
        return U.Card(U.Stack(14, [.. sections]));

        static Grid Row(UIElement a, UIElement b, UIElement c, UIElement d) => U.Columns(8, ("200", a), ("*", b), ("*", c), ("80", d));
    }

    private static FrameworkElement Data(MainWindow host)
    {
        void Export()
        {
            var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = $"aerotri-{Dates.Today()}.json" };
            if (dialog.ShowDialog(host) != true) return;
            try { host.Store.Export(dialog.FileName); host.Toast("Данные экспортированы."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { host.Toast("Не удалось сохранить файл: " + ex.Message); }
        }

        void Import()
        {
            var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(host) != true) return;
            try
            {
                host.Store.Import(dialog.FileName);
                host.ResetViewState();
                host.Toast("Данные импортированы.");
                host.Refresh();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                host.Toast("Не удалось прочитать файл: это не экспорт AeroTri.");
            }
        }

        void Reset()
        {
            if (MessageBox.Show(host, "Удалить профиль, план и журнал? Это нельзя отменить.", "AeroTri",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            host.Store.Reset();
            host.ResetViewState();
            host.Refresh();
        }

        return U.Card(U.Stack(10,
            U.H2("Данные"),
            U.Muted("Файл данных: " + host.Store.FilePath + ". Экспорт веб-версии AeroTri тоже можно импортировать."),
            U.Row(10, U.Button("Экспорт JSON", Export), U.Button("Импорт JSON", Import), U.Button("Стереть все данные", Reset))));
    }
}
