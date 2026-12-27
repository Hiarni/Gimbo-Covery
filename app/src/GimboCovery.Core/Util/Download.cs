namespace GimboCovery.Core.Util;

internal static class Download
{
    /// <summary>
    /// Kopiert den Inhalt einer Antwort. Die Zeitgrenze des HttpClient gilt nur bis zu den Kopfzeilen: reißt die Verbindung danach still ab
    /// (WLAN weg, Standby), wartete das Lesen ewig. Darum darf jeder Schritt höchstens <paramref name="idle"/> dauern.
    /// </summary>
    public static async Task CopyAsync(Stream src, Stream dst, Action<long>? done, CancellationToken ct, TimeSpan? idle = null)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var buf = new byte[81920];
        long got = 0;
        while (true)
        {
            limit.CancelAfter(idle ?? TimeSpan.FromSeconds(60));
            int n;
            try { n = await src.ReadAsync(buf, limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new IOException(L.T("Die Verbindung ist abgerissen.", "The connection was lost."));
            }
            if (n == 0) return;
            await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
            got += n;
            done?.Invoke(got);
        }
    }
}
