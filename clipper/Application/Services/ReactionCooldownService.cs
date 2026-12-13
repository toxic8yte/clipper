using System;
using System.Collections.Generic;

namespace clipper.Services
{
    internal sealed class ReactionCooldownService(TimeProvider clock)
    {
        private readonly Dictionary<string, DateTimeOffset> lastReactionTimes = new(StringComparer.OrdinalIgnoreCase);

        private readonly TimeSpan defaultCooldown =
            TimeSpan.FromSeconds(30);

        public bool CanReact(string key)
        {
            return CanReact(key, defaultCooldown);
        }

        public bool CanReact(string key, TimeSpan cooldown)
        {
            if (!lastReactionTimes.TryGetValue(key, out DateTimeOffset lastTime))
                return true;

            return clock.GetUtcNow() - lastTime >= cooldown;
        }

        public void MarkReacted(string key)
        {
            lastReactionTimes[key] = clock.GetUtcNow();
        }

        public void Reset(string key)
        {
            lastReactionTimes.Remove(key);
        }

        public void ResetAll()
        {
            lastReactionTimes.Clear();
        }
    }
}
