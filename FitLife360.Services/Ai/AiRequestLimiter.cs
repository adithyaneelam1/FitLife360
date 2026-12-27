using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FitLife360.Core.Ai;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// Questions per person, and how many run or wait on the whole site. Counted in memory, which is
    /// right for one web server.
    /// </summary>
    public sealed class AiRequestLimiter
    {
        private readonly AiSettings _settings;
        private readonly Func<DateTime> _utcNow;
        private readonly SemaphoreSlim _slots;
        private readonly Dictionary<string, List<DateTime>> _asked = new Dictionary<string, List<DateTime>>();
        private readonly HashSet<string> _active = new HashSet<string>();

        public AiRequestLimiter(AiSettings settings, Func<DateTime> utcNow = null)
        {
            _settings = settings;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _slots = new SemaphoreSlim(settings.MaxRunning);
        }

        /// <summary>Waits for a turn. Dispose the ticket when the answer is finished.</summary>
        public async Task<AiTicket> EnterAsync(string userId, CancellationToken cancel)
        {
            var now = _utcNow();
            lock (_asked)
            {
                foreach (var old in _asked.Where(p => p.Value.All(t => t <= now.AddDays(-1))).Select(p => p.Key).ToList())
                {
                    _asked.Remove(old);
                }

                if (_active.Contains(userId))
                {
                    return AiTicket.Refused(AiErrorKind.Busy);
                }

                if (_asked.TryGetValue(userId, out var times))
                {
                    var retryAt = RetryAt(times, now);
                    if (retryAt.HasValue)
                    {
                        return AiTicket.Refused(AiErrorKind.LimitReached, retryAt);
                    }
                }

                if (_active.Count >= _settings.MaxRunning + _settings.MaxWaiting)
                {
                    return AiTicket.Refused(AiErrorKind.Busy);
                }

                _active.Add(userId);
            }

            var hasSlot = false;
            try
            {
                hasSlot = await _slots.WaitAsync(_settings.FirstTextTimeout, cancel);
            }
            catch (OperationCanceledException)
            {
                Leave(userId, false);
                return AiTicket.Refused(AiErrorKind.Cancelled);
            }

            if (!hasSlot)
            {
                Leave(userId, false);
                return AiTicket.Refused(AiErrorKind.Busy);
            }

            var asked = _utcNow();
            lock (_asked)
            {
                if (!_asked.TryGetValue(userId, out var times))
                {
                    _asked[userId] = times = new List<DateTime>();
                }

                times.RemoveAll(t => t <= asked.AddDays(-1));
                times.Add(asked);
            }

            return AiTicket.Granted(() => Leave(userId, true), () => Refund(userId, asked));
        }

        /// <summary>When the next question is possible; null when it is possible now.</summary>
        private DateTime? RetryAt(IEnumerable<DateTime> times, DateTime now)
        {
            var newestFirst = times.OrderByDescending(t => t).ToList();
            var hour = newestFirst.Where(t => t > now.AddHours(-1)).ElementAtOrDefault(_settings.MessagesPerHour - 1);
            var day = newestFirst.Where(t => t > now.AddDays(-1)).ElementAtOrDefault(_settings.MessagesPerDay - 1);
            var retryAt = new[] { hour == default(DateTime) ? hour : hour.AddHours(1), day == default(DateTime) ? day : day.AddDays(1) }.Max();
            return retryAt == default(DateTime) ? (DateTime?)null : retryAt;
        }

        private void Leave(string userId, bool hadSlot)
        {
            lock (_asked)
            {
                _active.Remove(userId);
            }

            if (hadSlot)
            {
                _slots.Release();
            }
        }

        private void Refund(string userId, DateTime asked)
        {
            lock (_asked)
            {
                if (_asked.TryGetValue(userId, out var times))
                {
                    times.Remove(asked);
                }
            }
        }
    }

    /// <summary>Permission to ask one question, or the reason why not.</summary>
    public sealed class AiTicket : IDisposable
    {
        private Action _leave;
        private Action _refund;

        public AiErrorKind Error { get; private set; }

        public DateTime? RetryAtUtc { get; private set; }

        internal static AiTicket Refused(AiErrorKind error, DateTime? retryAtUtc = null) => new AiTicket { Error = error, RetryAtUtc = retryAtUtc };

        internal static AiTicket Granted(Action leave, Action refund) => new AiTicket { _leave = leave, _refund = refund };

        /// <summary>The assistant itself failed, so the question does not count.</summary>
        public void Refund() => Interlocked.Exchange(ref _refund, null)?.Invoke();

        public void Dispose() => Interlocked.Exchange(ref _leave, null)?.Invoke();
    }
}
