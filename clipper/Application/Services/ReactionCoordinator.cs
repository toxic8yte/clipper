using clipper.Models;

namespace clipper.Services;

public sealed class ReactionCoordinator(AppReactionService local, TimeProvider clock,
    Func<ActiveWindowInfo> foreground)
{
    private readonly ReactionCooldownService cooldown = new(clock);
    private string signature = "";
    private DateTimeOffset lastAutomatic = DateTimeOffset.MinValue;
    public ActiveWindowInfo? LastWindow { get; private set; }
    public bool CanWake(ArchetypeService character) => character.CanWakeFor(foreground());

    public void Reset()
    {
        signature = "";
        LastWindow = null;
    }

    public async Task PollAsync(ClippyStateService state, ArchetypeService character, Personality personality,
        LlmSettings settings, Func<ActiveWindowInfo, Task<bool>> react)
    {
        if (settings.IsConfigured && !settings.ShareWindowContext)
        {
            Reset();
            return;
        }
        var window = foreground();
        if (window.ProcessId == Environment.ProcessId || string.IsNullOrWhiteSpace(window.ProcessName)) return;
        LastWindow = window;
        if (!state.CanReact || !character.CanSpeakAutomatically()) return;
        string next = $"{window.ProcessId}|{window.Title}";
        if (signature == next) return;
        signature = next;
        var process = window.ProcessName;
        if (settings.IsConfigured && !settings.AutomaticReactions) return;
        var delay = settings.IsConfigured ? TimeSpan.FromMinutes(2) : local.DelayFor(process);
        if (!cooldown.CanReact(process, personality.Delay(character.ApplyCooldown(delay), clock.GetLocalNow()))) return;
        if (settings.IsConfigured)
        {
            var now = clock.GetUtcNow();
            if (now - lastAutomatic < TimeSpan.FromSeconds(45)) return;
            lastAutomatic = now;
            cooldown.MarkReacted(process);
            await react(window);
        }
        else if (await react(window)) cooldown.MarkReacted(process);
    }
}
