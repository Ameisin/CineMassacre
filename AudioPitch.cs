using System;
using System.Collections.Generic;
using UnityEngine;

namespace com.ameisin.cinemassacre;

internal sealed class AudioPitch
{
    private sealed class SourceState
    {
        internal AudioSource Source = null!;
        internal float Original;
        internal float Applied;
    }

    private readonly Dictionary<int, SourceState> _sources = new();
    private readonly List<int> _remove = new();
    private float _nextScan;

    internal void Update(float ratio)
    {
        if (Time.realtimeSinceStartup >= _nextScan)
        {
            _nextScan = Time.realtimeSinceStartup + 0.15f;
            foreach (var source in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (source == null || !source.isPlaying)
                    continue;

                int id = source.GetInstanceID();
                if (!_sources.TryGetValue(id, out var state) || state.Source != source)
                    _sources[id] = new SourceState { Source = source, Original = source.pitch, Applied = source.pitch };
            }
        }

        _remove.Clear();
        foreach (var pair in _sources)
        {
            var state = pair.Value;
            var source = state.Source;
            if (source == null)
            {
                _remove.Add(pair.Key);
                continue;
            }
            if (!source.isPlaying)
            {
                Restore(state);
                _remove.Add(pair.Key);
                continue;
            }

            var current = source.pitch;
            if (!Mathf.Approximately(current, state.Applied))
                state.Original = current;
            source.pitch = state.Original * ratio;
            state.Applied = source.pitch;
        }
        foreach (int id in _remove)
            _sources.Remove(id);
    }

    internal void Reset()
    {
        foreach (var state in _sources.Values)
        {
            try
            {
                Restore(state);
            }
            catch (Exception exception)
            {
                Plugin.Logger.LogWarning($"Could not restore an audio source: {exception}");
            }
        }
        _sources.Clear();
        _remove.Clear();
        _nextScan = 0f;
    }

    private static void Restore(SourceState state)
    {
        if (state.Source != null && Mathf.Approximately(state.Source.pitch, state.Applied))
            state.Source.pitch = state.Original;
    }
}
