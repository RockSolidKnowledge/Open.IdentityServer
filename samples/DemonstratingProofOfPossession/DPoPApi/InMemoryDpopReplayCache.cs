using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.IdentityModel.Dpop;

namespace DPoPApi;

public sealed class InMemoryDpopReplayCache : IJtiReplayCache
{
    private const int Capacity = 100_000;
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _entries = new();
    private int _operations;

    public Task<bool> TryAddAsync(
        string jti,
        DateTimeOffset expiration,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;

            if (++_operations % 256 == 0 || _entries.Count >= Capacity)
            {
                foreach (var key in _entries
                             .Where(entry => entry.Value < now)
                             .Select(entry => entry.Key)
                             .ToArray())
                {
                    _entries.Remove(key);
                }
            }

            if (_entries.TryGetValue(jti, out var existing) && existing >= now)
                return Task.FromResult(false);

            if (!_entries.ContainsKey(jti) && _entries.Count >= Capacity)
                throw new InvalidOperationException("DPoP replay cache is full.");

            // Retain the entry beyond the validator's expiration boundary.
            _entries[jti] = expiration.AddSeconds(1);
            return Task.FromResult(true);
        }
    }
}