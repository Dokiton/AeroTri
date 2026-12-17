using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AeroTri.Core;

/// <summary>Хранение данных в JSON-файле (по умолчанию %APPDATA%\AeroTri\data.json).</summary>
public sealed class Store
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string FilePath { get; }
    public AppState State { get; private set; }

    /// <summary>Сообщение, если файл данных не удалось прочитать.</summary>
    public string? LoadWarning { get; private set; }

    public Store(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AeroTri", "data.json");
        State = Load();
    }

    private AppState Load()
    {
        if (!File.Exists(FilePath)) return new AppState();
        try
        {
            return Parse(File.ReadAllText(FilePath));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Повреждённый файл не затираем, а откладываем в сторону.
            var backup = FilePath + $".bad-{DateTime.Now:yyyyMMdd-HHmmss}";
            try { File.Copy(FilePath, backup, true); } catch (IOException) { }
            LoadWarning = "Файл данных повреждён. Копия сохранена: " + backup;
            return new AppState();
        }
    }

    private static AppState Parse(string text)
    {
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("profile", out _))
            throw new InvalidDataException("Это не файл данных AeroTri.");
        var state = JsonSerializer.Deserialize<AppState>(text, Json) ?? throw new InvalidDataException("Пустой файл.");
        state.Chat.RemoveAll(m => string.IsNullOrEmpty(m.Text)); // сообщения веб-версии хранятся как HTML
        return state;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(State, Json));
        File.Move(tmp, FilePath, true);
    }

    public void Export(string path) => File.WriteAllText(path, JsonSerializer.Serialize(State, Json));

    public void Import(string path)
    {
        var theme = State.Theme;
        State = Parse(File.ReadAllText(path));
        State.Theme = theme;
        Save();
    }

    public void Reset()
    {
        State = new AppState { Theme = State.Theme };
        Save();
    }

    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json), Json)!;
}
