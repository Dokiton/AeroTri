using System.Globalization;

namespace AeroTri.Core;

/// <summary>Даты в формате yyyy-MM-dd (строки удобно сравнивать и хранить).</summary>
public static class Dates
{
    public static readonly string[] Wd = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"];
    public static readonly string[] WdFull = ["Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье"];
    private static readonly string[] Months = ["янв", "фев", "мар", "апр", "мая", "июн", "июл", "авг", "сен", "окт", "ноя", "дек"];

    public static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static DateOnly Parse(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Today() => Iso(DateOnly.FromDateTime(DateTime.Now));
    public static string AddDays(string s, int n) => Iso(Parse(s).AddDays(n));
    public static int DayIndex(string s) => ((int)Parse(s).DayOfWeek + 6) % 7;
    public static string WeekStart(string s) => AddDays(s, -DayIndex(s));
    public static int DiffDays(string a, string b) => Parse(a).DayNumber - Parse(b).DayNumber;
    public static bool Before(string a, string b) => string.CompareOrdinal(a, b) < 0;

    public static string Short(string s)
    {
        var d = Parse(s);
        return $"{d.Day} {Months[d.Month - 1]}";
    }
}
