namespace clipper.Services;

public enum IdleSignal { None, Sleep, Activity }

public sealed class SleepService(Func<TimeSpan> getIdleTime)
{
    private bool idleTriggered;

    public IdleSignal CheckIdle()
    {
        var idle = getIdleTime();
        if (!idleTriggered && idle >= TimeSpan.FromMinutes(3))
        {
            idleTriggered = true;
            return IdleSignal.Sleep;
        }
        // Keep checking until the active character accepts a wake trigger.
        return idleTriggered && idle < TimeSpan.FromSeconds(2) ? IdleSignal.Activity : IdleSignal.None;
    }

    public void ResetIdleCycle() => idleTriggered = false;
}
