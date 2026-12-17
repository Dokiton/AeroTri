using System.Text.Json.Serialization;

namespace AeroTri.Core;

// Имена свойств в JSON совпадают с веб-версией, поэтому её экспорт можно импортировать сюда.

public sealed class Profile
{
    public List<string> Sports { get; set; } = [];
    public string Level { get; set; } = "intermediate";
    public double Hours { get; set; } = 6;
    public string Goal { get; set; } = "base";
    public double? Age { get; set; }
    public double? HrRest { get; set; }
    public double? HrMax { get; set; }
    public double? Ftp { get; set; }
    public double? RunPace { get; set; }   // секунд на км
    public double? SwimCss { get; set; }   // секунд на 100 м

    [JsonPropertyName("vo2max")]
    public double? Vo2Max { get; set; }

    public int Rev { get; set; }
    public string StartWeek { get; set; } = "";
}

/// <summary>Состояние адаптации нагрузки для одного вида спорта.</summary>
public sealed class SportAdapt
{
    public double Factor { get; set; } = 1;
    public int Vo2 { get; set; }
    public int Tempo { get; set; }
    public int Threshold { get; set; }
    public Dictionary<string, int> Ok { get; set; } = [];

    public int GetLevel(string type) => type switch { "vo2" => Vo2, "tempo" => Tempo, "threshold" => Threshold, _ => 0 };

    public void SetLevel(string type, int value)
    {
        if (type == "vo2") Vo2 = value;
        else if (type == "tempo") Tempo = value;
        else if (type == "threshold") Threshold = value;
    }

    public SportAdapt Clone() => new() { Factor = Factor, Vo2 = Vo2, Tempo = Tempo, Threshold = Threshold, Ok = new(Ok) };
}

public sealed class Block
{
    public string Kind { get; set; } = "steady"; // steady | interval
    public string Sport { get; set; } = "run";
    public string Name { get; set; } = "";
    public string? Note { get; set; }

    // steady
    public int Sec { get; set; }
    public int Zone { get; set; }

    // interval
    public int Sets { get; set; }
    public int Reps { get; set; }
    public int WorkSec { get; set; }
    public int RestSec { get; set; }
    public int SetRestSec { get; set; }
    public int WorkZone { get; set; }
    public int RestZone { get; set; }

    [JsonIgnore]
    public bool IsInterval => Kind == "interval";

    [JsonIgnore]
    public int TotalSec => IsInterval
        ? Sets * (Reps * WorkSec + (Reps - 1) * RestSec) + (Sets - 1) * SetRestSec
        : Sec;
}

public sealed class LevelInfo
{
    public string Type { get; set; } = "";
    public int Index { get; set; }
    public int Max { get; set; }
}

public sealed class Workout
{
    public string Sport { get; set; } = "run";
    public string Type { get; set; } = "endurance";
    public string Title { get; set; } = "";
    public bool Deload { get; set; }
    public List<Block> Blocks { get; set; } = [];
    public string Effect { get; set; } = "";
    public List<string> Tips { get; set; } = [];
    public int TotalSec { get; set; }
    public int[] ZoneSec { get; set; } = new int[5];
    public Dictionary<string, int> SportSec { get; set; } = [];
    public LevelInfo? Level { get; set; }
}

/// <summary>Запланированная сессия; она же служит «заданием» для генератора тренировки.</summary>
public sealed class Session
{
    public string Id { get; set; } = "";
    public int Day { get; set; } // 0 = понедельник
    public string Sport { get; set; } = "run";
    public string Type { get; set; } = "endurance";
    public string Role { get; set; } = "";
    public int Shift { get; set; }
    public int? Minutes { get; set; }
    public string Status { get; set; } = "planned"; // planned | done | skipped
    public string? LogId { get; set; }
    public string? Feedback { get; set; }
    public Workout? Snapshot { get; set; }
    public Dictionary<string, SportAdapt>? AdaptPrev { get; set; }
}

public sealed class WeekPlan
{
    public int Rev { get; set; }
    public List<Session> Sessions { get; set; } = [];
}

public sealed class LogEntry
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string Sport { get; set; } = "run";
    public string Type { get; set; } = "endurance";
    public string Title { get; set; } = "";
    public double Minutes { get; set; }
    public double[] ZoneMin { get; set; } = new double[5];
    public Dictionary<string, double> SportMin { get; set; } = [];
    public string Feedback { get; set; } = "normal";
    public string Source { get; set; } = "plan"; // plan | manual
}

public sealed class ChatMessage
{
    public string Who { get; set; } = "bot";
    public string? Text { get; set; }
}

public sealed class AppState
{
    public Profile? Profile { get; set; }
    public Dictionary<string, SportAdapt> Adapt { get; set; } = [];
    public Dictionary<string, WeekPlan> Plans { get; set; } = [];
    public List<LogEntry> Log { get; set; } = [];
    public List<ChatMessage> Chat { get; set; } = [];
    public string Theme { get; set; } = "dark";
}
