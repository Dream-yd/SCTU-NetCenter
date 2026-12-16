namespace NetCenter;

// All transitions run on the dispatcher. A credential edit invalidates an outstanding result.
internal sealed class AutomaticSignIn(TimeProvider clock)
{
    private string? link;
    private bool busy;
    private bool failed;
    private int generation;
    private long? lastAttempt;

    public void InvalidateResult() => generation++;

    public void Reset()
    {
        generation++;
        failed = false;
        lastAttempt = null;
    }

    public async Task ObserveAsync(NetworkSnapshot snapshot, bool enabled,
        Func<Task<AccountReply>> authenticate, Action<string> report)
    {
        if (link != snapshot.Link.Sig)
        {
            link = snapshot.Link.Sig;
            Reset();
        }
        if (snapshot.Portal.Code != "walled" || !enabled || busy || failed ||
            lastAttempt is long start && clock.GetElapsedTime(start) < TimeSpan.FromMinutes(2)) return;

        busy = true;
        lastAttempt = clock.GetTimestamp();
        var attempt = generation;
        try
        {
            var reply = await authenticate();
            if (attempt != generation) return;
            failed = reply.Code is not (0 or 2 or 4);
            report(reply.Code == 4 ? reply.AuthenticationStatus : "自动认证：" + reply.AuthenticationStatus);
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (attempt != generation) return;
            failed = true;
            report("自动认证失败：" + error.Message);
        }
        finally { busy = false; }
    }
}
