using System;
internal sealed class Pm2CaptureRecovery
{
    internal enum Action { Ready, Waiting, Restored }
    private DateTime since, nextAttempt;
    internal Action Update(DateTime now, bool isIconic, System.Action stop, Func<bool> restore, System.Action<string> log)
    {
        if (!isIconic)
        {
            if (since == default(DateTime)) return Action.Ready;
            since = nextAttempt = default(DateTime);
            log("PM2 minimized source restored; restarting capture");
            return Action.Restored;
        }
        if (since == default(DateTime))
        {
            since = now;
            stop();
            log("PM2 source minimized; restoring without activation");
        }
        if (now - since >= TimeSpan.FromSeconds(4))
            throw new InvalidOperationException("二代原始視窗未能恢復，先切回普通視窗。");
        if (now >= nextAttempt)
        {
            nextAttempt = now.AddMilliseconds(500);
            restore();
        }
        return Action.Waiting;
    }
}
