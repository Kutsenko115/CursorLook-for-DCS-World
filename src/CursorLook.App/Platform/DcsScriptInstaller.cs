using System.IO;
using System.Reflection;
using System.Text;

namespace CursorLook.App.Platform;

/// <summary>
/// Установка хука FOV: Saved Games\DCS*\Scripts\Hooks\CursorLookHook.lua.
/// Хук работает в GUI-среде DCS, где есть DCS.getCurrentFOV() (в среде Export.lua FOV недоступен).
/// Заодно убирает следы старой версии (строка в Export.lua и Scripts\CursorLook.lua).
/// </summary>
internal static class DcsScriptInstaller
{
    public const string HookName = "CursorLookHook.lua";
    private const string OldScriptName = "CursorLook.lua";

    /// <summary>Папки профиля DCS в «Сохранённых играх» (DCS, DCS.openbeta и т. п.).</summary>
    public static List<string> FindDcsWriteDirs()
    {
        var result = new List<string>();
        var roots = new List<string>();
        var sg = Native.SavedGamesFolder();
        if (!string.IsNullOrEmpty(sg)) roots.Add(sg);
        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
        if (!roots.Contains(fallback, StringComparer.OrdinalIgnoreCase)) roots.Add(fallback);

        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var dir in Directory.GetDirectories(root, "DCS*"))
            {
                if (Directory.Exists(Path.Combine(dir, "Config")) && !result.Contains(dir, StringComparer.OrdinalIgnoreCase))
                    result.Add(dir);
            }
        }
        return result;
    }

    public static string HookText()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(HookName)
                      ?? throw new InvalidOperationException("хук не встроен в программу");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    private static string HookPath(string writeDir) => Path.Combine(writeDir, "Scripts", "Hooks", HookName);

    public static bool IsInstalled(string writeDir) => File.Exists(HookPath(writeDir));

    /// <summary>Установленный хук отличается от встроенного в программу (обновили программу).</summary>
    public static bool IsOutdated(string writeDir)
    {
        try { return IsInstalled(writeDir) && File.ReadAllText(HookPath(writeDir)) != HookText(); }
        catch { return false; }
    }

    private static bool HasOldExport(string writeDir)
    {
        var export = Path.Combine(writeDir, "Scripts", "Export.lua");
        return File.Exists(Path.Combine(writeDir, "Scripts", OldScriptName)) ||
               (File.Exists(export) && File.ReadAllText(export).Contains(OldScriptName));
    }

    public static string Describe(string writeDir)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Loc.F("Hook_DescWrite", HookPath(writeDir)));
        if (HasOldExport(writeDir))
            sb.AppendLine(Loc.T("Hook_DescOld"));
        sb.AppendLine(Loc.T("Hook_DescRestart"));
        return sb.ToString();
    }

    public static void Install(string writeDir)
    {
        var hooks = Path.Combine(writeDir, "Scripts", "Hooks");
        Directory.CreateDirectory(hooks);
        File.WriteAllText(HookPath(writeDir), HookText(), new UTF8Encoding(false));
        RemoveOldExport(writeDir);
    }

    public static void Uninstall(string writeDir)
    {
        var hook = HookPath(writeDir);
        if (File.Exists(hook))
            File.Delete(hook);
        RemoveOldExport(writeDir);
    }

    private static void RemoveOldExport(string writeDir)
    {
        var scripts = Path.Combine(writeDir, "Scripts");
        var export = Path.Combine(scripts, "Export.lua");
        if (File.Exists(export))
        {
            var lines = File.ReadAllLines(export);
            var kept = lines.Where(l => !l.Contains(OldScriptName)).ToArray();
            if (kept.Length != lines.Length)
            {
                File.Copy(export, export + ".cursorlook.bak", overwrite: true);
                if (kept.All(string.IsNullOrWhiteSpace))
                    File.Delete(export);
                else
                    File.WriteAllLines(export, kept, new UTF8Encoding(false));
            }
        }
        var old = Path.Combine(scripts, OldScriptName);
        if (File.Exists(old))
            File.Delete(old);
    }
}
