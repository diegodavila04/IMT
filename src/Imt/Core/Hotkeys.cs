namespace Imt.Core;

public static class Hotkeys
{
    // RegisterHotKey modifier flags.
    public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8, NoRepeat = 0x4000;

    /// "Win+Shift+Q" -> (modifiers, virtual-key code); null when the text is not a usable shortcut.
    public static (uint Mods, uint Key)? Parse(string text)
    {
        uint mods = 0;
        uint? key = null;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "WIN" or "WINDOWS": mods |= Win; break;
                case "CTRL" or "CONTROL": mods |= Ctrl; break;
                case "ALT": mods |= Alt; break;
                case "SHIFT" or "MAYUS" or "MAYÚS": mods |= Shift; break;
                case var k:
                    if (key is not null) return null; // two keys, e.g. Win+Q+W
                    if (k.Length == 1 && (char.IsAsciiLetterUpper(k[0]) || char.IsAsciiDigit(k[0]))) key = k[0];
                    else if (k[0] == 'F' && int.TryParse(k[1..], out var f) && f is >= 1 and <= 24) key = (uint)(0x70 + f - 1);
                    else return null;
                    break;
            }
        }
        return key is null || mods == 0 ? null : (mods, key.Value);
    }
}
