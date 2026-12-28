using System.Text.Json;
using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

public sealed class AppSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;

    /// <param name="directory">Tests only: keeps them away from the person's settings.</param>
    public AppSettingsService(string? directory = null)
    {
        directory ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PWE", "PC Monitor");
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonOptions) ?? new AppSettings()).Checked()
                : new AppSettings();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Settings could not be read; using the defaults", exception);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            // Complete the new file before it takes the place of the old one: a PC that loses power
            // in between keeps the old settings instead of half a file.
            var next = _path + ".new";
            File.WriteAllText(next, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(next, _path, overwrite: true);
        }
        catch (Exception exception)
        {
            // Settings failure must not take down a hardware monitor.
            AppDiagnostics.Write("Settings could not be saved", exception);
        }
    }
}
