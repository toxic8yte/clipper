using clipper.Models;

namespace clipper.Services
{
    public sealed class ArchetypeService(ArchetypeDefinition definition)
    {
        public ArchetypeDefinition Current { get; } = definition;

        public bool CanSpeakAutomatically()
        {
            return !Current.Behavior.ClickOnly;
        }

        public TimeSpan ApplyCooldown(TimeSpan baseCooldown)
        {
            double multiplier =
                Math.Max(0, Current.Behavior.CooldownMultiplier);

            return TimeSpan.FromMilliseconds(
                baseCooldown.TotalMilliseconds * multiplier
            );
        }

        public bool CanWakeFor(ActiveWindowInfo window)
        {
            string[] triggers = Current.Behavior.WakeTriggers;

            if (triggers.Length == 0)
                return true;

            foreach (string trigger in triggers)
            {
                if (window.ProcessName.Contains(
                        trigger,
                        StringComparison.OrdinalIgnoreCase) ||

                    window.Title.Contains(
                        trigger,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
