namespace clipper.Services;

public enum ClippyState { Idle, Speaking, Sleeping, WakingUp }

public sealed class ClippyStateService
{
    public ClippyState CurrentState { get; private set; } = ClippyState.Idle;
    public bool IsSleeping => CurrentState == ClippyState.Sleeping;
    public bool CanBlink => CurrentState is ClippyState.Idle or ClippyState.Speaking;
    public bool CanReact => CurrentState == ClippyState.Idle;

    public bool TryTransition(ClippyState next)
    {
        var allowed = (CurrentState, next) switch
        {
            (ClippyState.Idle, ClippyState.Speaking or ClippyState.Sleeping) => true,
            (ClippyState.Speaking, ClippyState.Speaking or ClippyState.Idle or ClippyState.Sleeping) => true,
            (ClippyState.Sleeping, ClippyState.WakingUp) => true,
            (ClippyState.WakingUp, ClippyState.Idle) => true,
            _ => false
        };
        if (allowed) CurrentState = next;
        return allowed;
    }
}
