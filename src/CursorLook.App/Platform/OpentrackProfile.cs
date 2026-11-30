using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace CursorLook.App.Platform;

/// <summary>
/// Проверка активного профиля opentrack: имя берётся из заголовка окна
/// («opentrack-2026.1.0 :: default.ini :: …»), файл — из «Документы\opentrack-2.3».
/// Фильтр и изогнутые кривые ломают привязку курсора к кабине, о них стоит предупредить.
/// </summary>
internal static class OpentrackProfile
{
    public sealed record Check(bool Running, string? Profile, List<string> Problems);

    public static Check Inspect()
    {
        var problems = new List<string>();
        string? title = null;
        foreach (var p in Process.GetProcessesByName("opentrack"))
        {
            title ??= p.MainWindowTitle;
            p.Dispose();
        }
        if (title == null)
            return new Check(false, null, problems);

        var m = Regex.Match(title, @"::\s*(.+?\.ini)\s*(::|$)");
        if (!m.Success)
            return new Check(true, null, problems);
        string profile = m.Groups[1].Value.Trim();

        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "opentrack-2.3", profile);
        if (!File.Exists(path))
            return new Check(true, profile, problems);

        var ini = ParseIni(File.ReadAllLines(path));
        string Get(string section, string key) =>
            ini.TryGetValue(section, out var s) && s.TryGetValue(key, out var v) ? v : "";

        if (Get("modules", "tracker-dll") != "udp")
            problems.Add(Loc.T("Ot_Input"));
        var filter = Get("modules", "filter-dll");
        if (!string.IsNullOrEmpty(filter))
            problems.Add(Loc.F("Ot_Filter", filter));
        foreach (var axis in new[] { "yaw", "pitch" })
        {
            var max = Get("opentrack-mappings", axis + "-max-value");
            if (max != "" && max != "180")
                problems.Add(Loc.F("Ot_Curve", axis, max));
        }
        // Центрирование (по умолчанию «с компенсацией крена») пересчитывает углы через кватернион:
        // за ±90° по вертикали рыскание и крен прыгают на 180° — камера в DCS бешено дёргается.
        if (Get("opentrack-ui", "centering-mode") != "0")
            problems.Add(Loc.T("Ot_Centering"));
        var pitchOut = Get("opentrack-mappings", "pitch-max-output-value");
        if (pitchOut != "" && pitchOut != "180")
            problems.Add(Loc.F("Ot_PitchOut", pitchOut));

        return new Check(true, profile, problems);
    }

    private static Dictionary<string, Dictionary<string, string>> ParseIni(string[] lines)
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        result[""] = cur;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                result[line[1..^1]] = cur;
            }
            else
            {
                int eq = line.IndexOf('=');
                if (eq > 0) cur[line[..eq].Trim()] = line[(eq + 1)..].Trim();
            }
        }
        return result;
    }
}
