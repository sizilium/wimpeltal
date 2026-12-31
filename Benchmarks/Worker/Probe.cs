using System.Runtime.InteropServices.JavaScript;
using Wimpeltal;

// Isolated probe only. No dependency from the game or its published package.
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
public static partial class Probe
{
    static Game match;
    public static void Main() { }

    [JSExport]
    public static int Open(byte[] save)
    {
        using var stream = new MemoryStream(save, writable: false);
        match = HeadlessGame.Load(stream);
        return checked((int)match.GameTime);
    }

    [JSExport]
    public static int Advance(int ticks)
    {
        for (int i = 0; i < ticks; i++) match.Update();
        return checked((int)match.GameTime);
    }
}
