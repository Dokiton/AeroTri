using System.Windows;
using System.Windows.Media;

namespace AeroTri.Ui;

/// <summary>Тёмная и светлая палитры. Элементы ссылаются на кисти динамически.</summary>
public static class Theme
{
    public static void Apply(bool dark)
    {
        var app = Application.Current;
        app.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;

        Set("Bg", dark ? "#0E1217" : "#F3F5F8");
        Set("Surface", dark ? "#161C24" : "#FFFFFF");
        Set("Surface2", dark ? "#1D2530" : "#EEF1F6");
        Set("Line", dark ? "#2A3441" : "#D9E0EA");
        Set("Text", dark ? "#E8EDF3" : "#121821");
        Set("Muted", dark ? "#93A1B3" : "#5D6B7E");
        Set("Accent", dark ? "#4F8CFF" : "#2563EB");
        Set("AccentSoft", dark ? "#27395A" : "#DCE7FD");
        Set("Warn", dark ? "#F2B84B" : "#B7791F");
        Set("Danger", dark ? "#EF5350" : "#D32F2F");
        Set("Z1", dark ? "#7B8CA3" : "#8393A8");
        Set("Z2", dark ? "#3EC28F" : "#1FA874");
        Set("Z3", dark ? "#F2C94C" : "#D9A514");
        Set("Z4", dark ? "#F2994A" : "#E07B1C");
        Set("Z5", dark ? "#EB5757" : "#D63B3B");
        Set("Swim", dark ? "#38BDF8" : "#0EA5E9");
        Set("Bike", dark ? "#B794F6" : "#8B5CF6");
        Set("Run", dark ? "#F472B6" : "#EC4899");

        void Set(string key, string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            app.Resources[key] = brush;
        }
    }
}
