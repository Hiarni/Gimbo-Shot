using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GimboShot.Video;

/// <summary>
/// Ton vom PC und vom Mikrofon, gemischt als 48 kHz Stereo an FFmpeg. Spielt nichts, liefert Windows auch nichts:
/// die Uhr gibt den Takt vor, Lücken werden zu Stille, sonst liefe der Ton dem Bild davon.
/// </summary>
public sealed class Sound : IDisposable
{
    public const int Rate = 48000;
    private const int Lag = Rate * 8 / 100; // so weit hinkt das Mischen der Uhr nach: Vorrat gegen Aussetzer

    private readonly NamedPipeServerStream _pipe;
    private readonly List<Source> _sources = [];
    private readonly CancellationTokenSource _stop = new();
    private Task _run = Task.CompletedTask;

    public string Pipe { get; } = "gimboshot-" + Guid.NewGuid().ToString("N");

    /// <summary>Was nicht zu haben war (kein Mikrofon, gesperrt), sonst null. Dort ist dann Stille: so haben alle Stücke einer Aufnahme eine Tonspur.</summary>
    public string? Missing { get; private set; }

    public Sound(bool pc, bool microphone)
    {
        _pipe = new(Pipe, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 0, 1 << 14);
        using var all = new MMDeviceEnumerator();
        void Open(bool on, Func<WasapiRecorderBuilder, WasapiRecorderBuilder> how, string name)
        {
            if (!on) return;
            try
            {
                _sources.Add(new(how(new WasapiRecorderBuilder()).WithFormat(Source.Format).WithBufferLength(60).Build()));
            }
            catch (Exception e) when (e is COMException or InvalidOperationException or NotSupportedException or ArgumentException or UnauthorizedAccessException)
            {
                App.Log(e);
                Missing = Missing == null ? name : L.T("Ton", "sound");
            }
        }
        Open(pc, b => b.WithDevice(all.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)).WithLoopbackCapture(), L.T("Ton vom PC", "PC sound"));
        Open(microphone, b => b.WithDevice(all.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)), L.T("Mikrofon", "microphone"));
    }

    public void Begin() => _run = Task.Run(Pump);

    private async Task Pump()
    {
        try
        {
            await _pipe.WaitForConnectionAsync(_stop.Token);
            foreach (var s in _sources) s.Clear();
            var clock = Stopwatch.StartNew();
            long sent = 0;
            while (!_stop.IsCancellationRequested)
            {
                var due = (int)Math.Min(Rate, clock.ElapsedTicks * Rate / Stopwatch.Frequency - Lag - sent);
                if (due < Rate / 100)
                {
                    await Task.Delay(5);
                    continue;
                }
                var mix = new float[due * 2];
                foreach (var s in _sources) s.AddTo(mix);
                for (var i = 0; i < mix.Length; i++) mix[i] = Math.Clamp(mix[i], -1, 1);
                await _pipe.WriteAsync(MemoryMarshal.AsBytes(mix.AsSpan()).ToArray(), _stop.Token);
                sent += due;
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // FFmpeg ist fertig oder wurde beendet
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var s in _sources) s.Dispose();
        _pipe.Dispose();
    }

    private sealed class Source : IDisposable
    {
        public static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2); // Windows rechnet selbst um

        private readonly WasapiRecorder _in;
        private readonly BufferedWaveProvider _buffer = new(Format, TimeSpan.FromSeconds(2)) { DiscardOnBufferOverflow = true, ReadFully = false };
        private bool _flowing;

        public Source(WasapiRecorder r)
        {
            _in = r;
            r.DataAvailable += (data, _, _, _) => _buffer.AddSamples(data);
            r.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null) App.Log(e.Exception); // Kopfhörer abgezogen: ab da Stille
            };
            try
            {
                r.StartRecording();
            }
            catch
            {
                r.Dispose();
                throw;
            }
        }

        public void Clear() => _buffer.ClearBuffer();

        public void AddTo(float[] mix)
        {
            var have = _buffer.BufferedBytes / 8;
            // Nach Stille erst wieder den Vorrat füllen: so sitzt der Ton an derselben Stelle wie das Bild
            if (!_flowing && have < Lag - Rate / 50) return;
            // Die Uhr der Soundkarte geht schneller: das Alte weg
            if (have > mix.Length / 2 + Rate / 4) _buffer.Read(new byte[(have - mix.Length / 2 - Lag) * 8]);
            var part = new float[mix.Length];
            var n = _buffer.Read(MemoryMarshal.AsBytes(part.AsSpan())) / 4;
            for (var i = 0; i < n; i++) mix[i] += part[i];
            _flowing = n == part.Length;
        }

        public void Dispose()
        {
            try { _in.Dispose(); }
            catch (Exception e) when (e is COMException or InvalidOperationException) { App.Log(e); }
        }
    }
}
