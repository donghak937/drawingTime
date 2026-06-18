using System.IO;
using System.Text.Json;
using DrawingTime.Models;

namespace DrawingTime.Services;

public sealed class DataStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _filePath;

    public DataStore()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DrawingTime");
        Directory.CreateDirectory(directory);
        _filePath = Path.Combine(directory, "data.json");
    }

    public AppData Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new AppData();
            }

            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<AppData>(json, JsonOptions) ?? new AppData();
        }
        catch (JsonException)
        {
            return new AppData();
        }
        catch (IOException)
        {
            return new AppData();
        }
    }

    public void Save(AppData data)
    {
        var temporaryPath = _filePath + ".tmp";
        var json = JsonSerializer.Serialize(data, JsonOptions);
        File.WriteAllText(temporaryPath, json);
        File.Move(temporaryPath, _filePath, true);
    }
}
