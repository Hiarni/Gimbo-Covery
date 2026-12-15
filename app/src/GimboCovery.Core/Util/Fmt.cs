namespace GimboCovery.Core.Util;

public static class Fmt
{
    /// <summary>„1,4 GB“, „512 KB“, „37 Bytes“ (Zehnerpotenzen wie der Explorer bei Laufwerken).</summary>
    public static string Bytes(long b)
    {
        string[] u = ["KB", "MB", "GB", "TB", "PB"];
        if (b < 1000) return L.T($"{b} Bytes", $"{b} bytes");
        double v = b;
        int i = -1;
        while (v >= 1000 && i < u.Length - 1)
        {
            v /= 1000;
            i++;
        }
        return v.ToString(v < 10 ? "0.0" : "0", L.Culture) + " " + u[i];
    }
}
