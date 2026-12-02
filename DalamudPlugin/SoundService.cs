using NAudio.Vorbis;
using NAudio.Wave;

namespace AetherGotchi;

public sealed class SoundService : IDisposable
{
    private readonly string directory;
    private readonly object sync = new();
    private WaveOutEvent? output;
    private VorbisWaveReader? reader;
    private int generation;
    private bool disposed;

    public SoundService(string assetDirectory) => directory = Path.Combine(assetDirectory, "Sounds");

    public void Play(string name, float volume)
    {
        if (name.Any(c => !char.IsAsciiLetterLower(c) && c != '_')) return;
        var path = Path.Combine(directory, name + ".ogg");
        if (!File.Exists(path)) return;
        var request = Interlocked.Increment(ref generation);
        _ = Task.Run(() =>
        {
            lock (sync)
            {
                if (disposed || request != generation) return;
                try
                {
                    StopCore();
                    reader = new VorbisWaveReader(path);
                    output = new WaveOutEvent { Volume = Math.Clamp(volume, 0.01f, 1f) };
                    output.Init(reader);
                    output.Play();
                }
                catch { StopCore(); }
            }
        });
    }

    private void StopCore()
    {
        output?.Stop();
        output?.Dispose();
        reader?.Dispose();
        output = null;
        reader = null;
    }
    public void Dispose()
    {
        lock (sync) { disposed = true; StopCore(); }
    }
}
