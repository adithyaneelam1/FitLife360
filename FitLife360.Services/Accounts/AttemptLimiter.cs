using System;
using System.Collections.Generic;
using System.Linq;

namespace FitLife360.Services.Accounts
{
    public sealed class AttemptLimits
    {
        /// <summary>Wrong passwords for one account from one address or one known browser.</summary>
        public int PerAccountAndAddress { get; set; } = 5;

        /// <summary>Wrong passwords for one account from all unknown browsers together, so changing the address does not help.</summary>
        public int PerAccount { get; set; } = 10;

        /// <summary>Wrong passwords from one address for all accounts together, so changing the account does not help.</summary>
        public int PerAddress { get; set; } = 20;

        /// <summary>From here on the whole site counts as under attack and <see cref="PerAddress"/> is a quarter.</summary>
        public int SiteWarning { get; set; } = 300;

        public TimeSpan SignInWindow { get; set; } = TimeSpan.FromMinutes(15);

        public int SignUpsPerAddress { get; set; } = 10;

        /// <summary>From here on <see cref="SignUpsPerAddress"/> is a quarter.</summary>
        public int SignUpSiteWarning { get; set; } = 200;

        public TimeSpan SignUpWindow { get; set; } = TimeSpan.FromHours(1);

        /// <summary>A missing or wrong setting keeps the default; it never switches a limit off.</summary>
        public static AttemptLimits Read(Func<string, string> setting)
        {
            var limits = new AttemptLimits();
            limits.PerAddress = Positive(setting("RateLimit.SignInsPerAddress"), limits.PerAddress);
            limits.SignUpsPerAddress = Positive(setting("RateLimit.SignUpsPerAddress"), limits.SignUpsPerAddress);
            return limits;
        }

        private static int Positive(string text, int fallback) => int.TryParse(text, out var value) && value > 0 ? value : fallback;
    }

    /// <summary>
    /// Limits password guessing and mass registration. A refusal always ends by itself when the window
    /// ends, and further attempts do not make it longer. Nothing is written to the account, so nobody can
    /// lock another person's account: a browser that signed in before has a counter of its own.
    /// Counted in memory, which is right for one web server.
    /// </summary>
    public sealed class AttemptLimiter
    {
        private const int MaxCounters = 100000;

        private readonly AttemptLimits _limits;
        private readonly Func<DateTime> _utcNow;
        private readonly Dictionary<string, Counter> _counters = new Dictionary<string, Counter>();
        private DateTime _nextCleanUp;

        public AttemptLimiter(AttemptLimits limits, Func<DateTime> utcNow = null)
        {
            _limits = limits;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        /// <summary>
        /// Counts the attempt before the password is checked, so attempts at the same moment can't slip
        /// through. Call <see cref="Attempt.Succeeded"/> to take it back.
        /// </summary>
        /// <param name="account">The account's id, or the typed name when there is no such account.</param>
        /// <param name="device">Id of a browser that signed in to this account before; otherwise null.</param>
        public Attempt SignIn(string account, string address, string device)
        {
            if (device != null)
            {
                return Count(_limits.SignInWindow, null, Limit("device|" + device, _limits.PerAccountAndAddress));
            }

            return Count(_limits.SignInWindow, Limit("signins", _limits.SiteWarning),
                Limit("account+address|" + account + "|" + address, _limits.PerAccountAndAddress),
                Limit("account|" + account, _limits.PerAccount),
                Limit("address|" + address, _limits.PerAddress, true));
        }

        /// <summary>Every attempt counts, also a successful one.</summary>
        public Attempt SignUp(string address)
        {
            return Count(_limits.SignUpWindow, Limit("signups", _limits.SignUpSiteWarning), Limit("signup-address|" + address, _limits.SignUpsPerAddress, true));
        }

        private static Rule Limit(string key, int max, bool stricterUnderAttack = false) => new Rule { Key = key, Max = max, StricterUnderAttack = stricterUnderAttack };

        private Attempt Count(TimeSpan window, Rule site, params Rule[] limits)
        {
            var now = _utcNow();
            lock (_counters)
            {
                CleanUp(now);
                var underAttack = site != null && Find(site.Key, now)?.Count >= site.Max;
                Counter reached = null;
                var kind = string.Empty;
                foreach (var limit in limits)
                {
                    var counter = Find(limit.Key, now);
                    var max = underAttack && limit.StricterUnderAttack ? Math.Max(1, limit.Max / 4) : limit.Max;
                    if (counter != null && counter.Count >= max && (reached == null || counter.EndsUtc > reached.EndsUtc))
                    {
                        reached = counter;
                        kind = limit.Key.Split('|')[0];
                    }
                }

                if (reached != null)
                {
                    var first = !reached.Reported;
                    reached.Reported = true;
                    return new Attempt(reached.EndsUtc - now, first ? kind : null);
                }

                var used = limits.Concat(new[] { site }).Where(rule => rule != null).Select(rule => Add(rule.Key, now + window, now)).ToList();
                return new Attempt(() => TakeBack(used));
            }
        }

        private Counter Find(string key, DateTime now) => _counters.TryGetValue(key, out var counter) && counter.EndsUtc > now ? counter : null;

        private Counter Add(string key, DateTime endsUtc, DateTime now)
        {
            var counter = Find(key, now);
            if (counter == null)
            {
                _counters[key] = counter = new Counter { EndsUtc = endsUtc };
            }

            counter.Count++;
            return counter;
        }

        private void TakeBack(IEnumerable<Counter> used)
        {
            lock (_counters)
            {
                foreach (var counter in used)
                {
                    counter.Count--;
                }
            }
        }

        private void CleanUp(DateTime now)
        {
            if (now < _nextCleanUp && _counters.Count < MaxCounters)
            {
                return;
            }

            _nextCleanUp = now.AddMinutes(1);
            foreach (var key in _counters.Where(c => c.Value.EndsUtc <= now || c.Value.Count <= 0).Select(c => c.Key).ToList())
            {
                _counters.Remove(key);
            }

            if (_counters.Count >= MaxCounters)
            {
                // Keeps the memory bounded: the least used counters go first.
                foreach (var key in _counters.OrderBy(c => c.Value.Count).Take(MaxCounters / 10).Select(c => c.Key).ToList())
                {
                    _counters.Remove(key);
                }
            }
        }

        private sealed class Rule
        {
            public string Key;
            public int Max;
            public bool StricterUnderAttack;
        }

        private sealed class Counter
        {
            public int Count;
            public DateTime EndsUtc;
            public bool Reported;
        }
    }

    public sealed class Attempt
    {
        private Action _takeBack;

        internal Attempt(Action takeBack)
        {
            Allowed = true;
            _takeBack = takeBack;
        }

        internal Attempt(TimeSpan retryAfter, string newlyReached)
        {
            RetryAfter = retryAfter;
            NewlyReached = newlyReached;
        }

        public bool Allowed { get; }

        public TimeSpan RetryAfter { get; }

        /// <summary>The kind of limit, only for its first refusal: one log line, not one for each request.</summary>
        public string NewlyReached { get; }

        /// <summary>
        /// Takes back this one attempt only. Older wrong attempts stay counted, so signing in to an
        /// account of one's own doesn't give new guesses for others.
        /// </summary>
        public void Succeeded()
        {
            _takeBack?.Invoke();
            _takeBack = null;
        }
    }
}
