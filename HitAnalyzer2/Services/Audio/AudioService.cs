using Avalonia.Threading;
using MiniAudioEx.Core.StandardAPI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HitAnalyzer2.Services.Localization;

namespace HitAnalyzer2.Services.Audio
{
    /// <summary>
    /// Owns the application's audio context. Create, use and dispose one instance on the UI thread.
    /// </summary>
    public sealed class AudioService : IDisposable
    {
        private readonly Dictionary<string, AudioClip> _clips = new(StringComparer.Ordinal);
        private readonly HashSet<string> _completeLanguages = new(StringComparer.Ordinal);
        private readonly Dictionary<AudioSource, Queue<AudioClip>> _playbacks = new();
        private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromMilliseconds(10) };
        private bool _disposed;
        private Queue<AudioClip>? _lastShot;
        private AudioSource? _guidance;
        private float _effectGain = 1;
        private float _guidanceGain = 1;
        private const int SampleRate = 48000;

        internal int EffectVolume
        {
            set
            {
                _effectGain = value / 50f;
                foreach (var source in _playbacks.Keys)
                    source.Volume = _effectGain;
            }
        }

        internal int GuidanceVolume
        {
            set
            {
                _guidanceGain = value / 50f;
                if (_guidance is not null)
                    _guidance.Volume = _guidanceGain;
            }
        }

        public AudioService()
        {
            Dispatcher.UIThread.VerifyAccess();
            var directory = Path.Combine(AppContext.BaseDirectory, "Data", "Audio");
            AudioContext.Initialize(SampleRate, 2);
            try
            {
                foreach (var path in Directory.EnumerateFiles(directory, "*.wav", SearchOption.AllDirectories))
                {
                    var name = Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/');
                    _clips.Add(name, new AudioClip(File.ReadAllBytes(path)));
                }

                var englishSamples = _clips.Keys
                    .Where(name => name.StartsWith("en/", StringComparison.Ordinal))
                    .Select(name => name[3..]).ToArray();
                foreach (var languageDirectory in Directory.EnumerateDirectories(directory))
                {
                    var language = Path.GetFileName(languageDirectory);
                    if (englishSamples.Length > 0 && englishSamples.All(name => _clips.ContainsKey($"{language}/{name}")))
                        _completeLanguages.Add(language);
                }
            }
            catch
            {
                AudioContext.Deinitialize();
                throw;
            }

            _updateTimer.Tick += Update;
        }

        /// <summary>Starts a WAV named by its path relative to Data/Audio, using forward slashes.</summary>
        public void Play(string sample) => PlaySequence(sample);

        /// <summary>Plays the given WAVs in order, independently of other playbacks.</summary>
        public void PlaySequence(params string[] samples)
        {
            StartSequence(samples);
        }

        internal void PlayShot(string[] samples) => _lastShot = StartSequence(samples);

        internal unsafe void StartGuidance(SgaGenerator generator)
        {
            if (_guidance is not null)
                return;

            _guidance = new AudioSource(1) { Spatial = false };
            _guidance.Read += (frames, count, channels) =>
                generator.Render(new Span<float>(frames.Pointer.ToPointer(), checked((int)count * channels)),
                    channels, SampleRate);
            _guidance.Play();
            _guidance.Volume = _guidanceGain;
        }

        internal void StopGuidance()
        {
            _guidance?.Dispose();
            _guidance = null;
        }

        internal void PlaySessionStart(string sample)
        {
            _lastShot = null;
            Play(sample);
        }

        internal void PlayAfterLastShot(string sample)
        {
            if (_lastShot is { } clips)
            {
                clips.Enqueue(_clips[ResolveSample(sample)]);
                _lastShot = null;
            }
            else
            {
                Play(sample);
            }
        }

        private Queue<AudioClip>? StartSequence(string[] samples)
        {
            Dispatcher.UIThread.VerifyAccess();
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(samples);
            if (samples.Length == 0)
                return null;

            var clips = new Queue<AudioClip>(samples.Length);
            foreach (var sample in samples)
            {
                if (!_clips.TryGetValue(ResolveSample(sample), out var clip))
                    throw new ArgumentException($"Unknown audio sample '{sample}'.", nameof(samples));

                clips.Enqueue(clip);
            }

            var source = new AudioSource(1) { Spatial = false };
            source.Play(clips.Dequeue());
            source.Volume = _effectGain;
            _playbacks.Add(source, clips);
            _updateTimer.Start();
            return clips;
        }

        private string ResolveSample(string sample)
        {
            // Language-independent effects keep their original path.
            if (!sample.StartsWith("en/", StringComparison.Ordinal))
                return sample;

            var language = LocalizationService.Current.SelectedLanguage.Code;
            return _completeLanguages.Contains(language) ? $"{language}/{sample[3..]}" : sample;
        }

        private void Update(object? sender, EventArgs e)
        {
            AudioContext.Update();
            foreach (var (source, clips) in _playbacks)
            {
                if (source.IsPlaying)
                    continue;

                if (clips.TryDequeue(out var next))
                {
                    source.Play(next);
                    source.Volume = _effectGain;
                }
                else
                {
                    if (ReferenceEquals(_lastShot, clips))
                        _lastShot = null;
                    source.Dispose();
                    _playbacks.Remove(source);
                }
            }

            if (_playbacks.Count == 0)
                _updateTimer.Stop();
        }

        public void Dispose()
        {
            Dispatcher.UIThread.VerifyAccess();
            if (_disposed)
                return;

            _disposed = true;
            _updateTimer.Stop();
            _updateTimer.Tick -= Update;
            AudioContext.Deinitialize();
            _playbacks.Clear();
            _lastShot = null;
            _clips.Clear();
            _guidance = null;
        }
    }
}
