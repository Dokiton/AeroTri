using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AeroTri.Core;
using AeroTri.Ui;
using AeroTri.Views;

namespace AeroTri;

/// <summary>Временное состояние экранов (не сохраняется на диск).</summary>
public sealed class ViewState
{
    public string? PlanWeek { get; set; }
    public string? PlanSelected { get; set; }
    public string? FeedbackFor { get; set; }
    public string? GenSport { get; set; }
    public string GenType { get; set; } = "vo2";
    public string GenMinutes { get; set; } = "";
    public (Session Spec, Workout Workout)? GenResult { get; set; }
    public string FaqCategory { get; set; } = "Все";
    public string FaqQuery { get; set; } = "";
}

public partial class MainWindow : Window
{
    private static readonly (string Route, string Title)[] Routes =
        [("plan", "📅 План"), ("generator", "⚡ Тренировка"), ("progress", "📈 Прогресс"), ("coach", "💬 Вопросы"), ("profile", "👤 Профиль")];

    private readonly Store _store;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4.5) };
    private readonly Dictionary<string, RadioButton> _nav = [];

    public MainWindow(Store store)
    {
        _store = store;
        Theme.Apply(State.Theme != "light");
        InitializeComponent();

        foreach (var (route, title) in Routes)
        {
            var button = new RadioButton { Content = title, Style = (Style)FindResource("NavButton") };
            button.Click += (_, _) => Navigate(route);
            _nav[route] = button;
            NavPanel.Children.Add(button);
        }
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ToastBox.Visibility = Visibility.Collapsed; };

        Route = State.Profile is null ? "profile" : "plan";
        Refresh();
    }

    public AppState State => _store.State;
    public Store Store => _store;
    public ViewState View { get; private set; } = new();
    public string Route { get; private set; }

    public void Navigate(string route)
    {
        var changed = route != Route;
        Route = route;
        Refresh();
        if (changed) Scroll.ScrollToTop();
    }

    /// <summary>Перерисовывает текущий экран, сохраняя позицию прокрутки.</summary>
    public void Refresh()
    {
        var offset = Scroll.VerticalOffset;
        _nav[Route].IsChecked = true;
        ThemeButton.Content = State.Theme == "light" ? "Тёмная тема" : "Светлая тема";

        Page.Content = Route switch
        {
            "plan" or "generator" or "progress" when State.Profile is null => ProfileView.NeedsProfile(this, Route),
            "plan" => PlanView.Build(this),
            "generator" => GeneratorView.Build(this),
            "progress" => ProgressView.Build(this),
            "coach" => CoachView.Build(this),
            _ => ProfileView.Build(this),
        };
        Scroll.ScrollToVerticalOffset(offset);
    }

    public void Save()
    {
        try { _store.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast("Не удалось сохранить данные: " + ex.Message);
        }
    }

    public void Toast(string message)
    {
        ToastText.Text = message;
        ToastBox.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    public void ResetViewState() => View = new ViewState();

    public void LoadDemo(string target)
    {
        if (State.Log.Count > 0 && MessageBox.Show(this, "Заменить ваши данные демонстрационными?", "AeroTri",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Engine.SeedDemo(State);
        Save();
        ResetViewState();
        Toast("Загружен демо-профиль с историей за 8 недель.");
        Navigate(target);
    }

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        State.Theme = State.Theme == "light" ? "dark" : "light";
        Theme.Apply(State.Theme != "light");
        Save();
        Refresh();
    }
}
