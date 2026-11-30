using System.Text;

namespace CursorLook.App.Platform;

/// <summary>
/// Опрос клавиш через GetAsyncKeyState. Клавиша не отнимается у игры;
/// работает с боковыми кнопками мыши.
/// </summary>
internal sealed class KeyState
{
    private readonly bool[] _prev = new bool[256];
    private readonly bool[] _now = new bool[256];

    public static bool IsDown(int vk) => vk > 0 && vk < 256 && (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>Снять состояние перечисленных клавиш на этом тике.</summary>
    public void Poll(ReadOnlySpan<int> keys)
    {
        foreach (int vk in keys)
        {
            if (vk <= 0 || vk >= 256) continue;
            _prev[vk] = _now[vk];
            _now[vk] = IsDown(vk);
        }
    }

    public bool Down(int vk) => vk > 0 && vk < 256 && _now[vk];
    public bool Pressed(int vk) => vk > 0 && vk < 256 && _now[vk] && !_prev[vk];
}

internal static class KeyNames
{
    public const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02, VK_MBUTTON = 0x04, VK_XBUTTON1 = 0x05, VK_XBUTTON2 = 0x06;
    public const int VK_ESCAPE = 0x1B, VK_BACK = 0x08, VK_DELETE = 0x2E;

    private static readonly Dictionary<int, string> Known = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x14] = "Caps Lock",
        [0x1B] = "Esc", [0x21] = "Page Up", [0x22] = "Page Down", [0x23] = "End",
        [0x24] = "Home", [0x25] = "←", [0x26] = "↑", [0x27] = "→", [0x28] = "↓", [0x2D] = "Insert",
        [0x2E] = "Delete", [0x90] = "Num Lock", [0x91] = "Scroll Lock",
        [0xA0] = "Left Shift", [0xA1] = "Right Shift", [0xA2] = "Left Ctrl", [0xA3] = "Right Ctrl",
        [0xA4] = "Left Alt", [0xA5] = "Right Alt",
        [0x6A] = "Num *", [0x6B] = "Num +", [0x6D] = "Num -", [0x6E] = "Num .", [0x6F] = "Num /",
    };

    /// <summary>Клавиши, названия которых зависят от языка интерфейса.</summary>
    private static readonly Dictionary<int, string> Localized = new()
    {
        [0] = "Key_None", [0x01] = "Key_LMB", [0x02] = "Key_RMB", [0x04] = "Key_MMB",
        [0x05] = "Key_X1", [0x06] = "Key_X2", [0x20] = "Key_Space",
    };

    public static string Name(int vk)
    {
        if (Localized.TryGetValue(vk, out var key)) return Loc.T(key);
        if (Known.TryGetValue(vk, out var n)) return n;
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
        if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
        if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
        uint sc = Native.MapVirtualKeyW((uint)vk, 0);
        if (sc != 0)
        {
            var sb = new StringBuilder(64);
            if (Native.GetKeyNameTextW((int)(sc << 16), sb, sb.Capacity) > 0)
                return sb.ToString();
        }
        return $"VK 0x{vk:X2}";
    }

    /// <summary>Первая нажатая клавиша (кроме ЛКМ), либо 0.</summary>
    public static int FirstPressed()
    {
        for (int vk = 2; vk < 256; vk++)
        {
            // Пропускаем обобщённые модификаторы — берём левый/правый вариант.
            if (vk is 0x10 or 0x11 or 0x12) continue;
            if (KeyState.IsDown(vk)) return vk;
        }
        return 0;
    }

    public static bool AnyDown()
    {
        for (int vk = 1; vk < 256; vk++)
            if (KeyState.IsDown(vk)) return true;
        return false;
    }
}
