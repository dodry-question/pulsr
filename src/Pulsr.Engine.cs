// pulsr engine for Windows PowerShell: WASAPI loopback capture, spectrum analysis,
// ridge state, rasterisation and terminal encoding. Compiled at run time by Add-Type.
// Kept to C# 5 syntax so Windows PowerShell 5.1 (.NET Framework) can build it.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Pulsr
{
    // ---------------------------------------------------------------- bands
    public static class Bands
    {
        public const int BANDS = 64;
        public const int CHANNELS = 2;
        public const int FRAME_RATE = 240;
        public const double FREQ_LOW_HZ = 50.0;
        public const double FREQ_HIGH_HZ = 16000.0;

        public static double OctaveWidth(int bands)
        {
            return Math.Log(FREQ_HIGH_HZ / FREQ_LOW_HZ, 2.0) / Math.Max(bands - 1, 1);
        }

        public static double[] Frequencies(int bands)
        {
            double width = OctaveWidth(bands);
            double[] f = new double[bands];
            for (int k = 0; k < bands; k++) f[k] = FREQ_LOW_HZ * Math.Pow(2.0, k * width);
            return f;
        }

        public static double[] OnsetDelays(int bands)
        {
            double width = OctaveWidth(bands);
            double[] fr = Frequencies(bands);
            double[] d = new double[bands];
            for (int i = 0; i < bands; i++)
            {
                double f = fr[i];
                double w0 = 2.0 * Math.PI * f / 48000.0;
                double alpha = Math.Sin(w0) * Math.Sinh(Math.Log(2.0) / 2.0 * width * w0 / Math.Sin(w0));
                double tau = -2.0 / Math.Log((1.0 - alpha) / (1.0 + alpha));
                d[i] = tau * Math.Log(2.0) / 48000.0;
            }
            return d;
        }
    }

    // ---------------------------------------------------------- filter bank
    public class FilterBank
    {
        public const double ENVELOPE_LOWPASS_HZ = 20.0;
        public const double ENVELOPE_LOWPASS_Q = 0.707;
        public const double POWER_FLOOR = 1e-10;
        const double STATE_FLOOR = 1e-30;

        int bands;
        double sampleRate;
        ulong fps;
        double[] b0, a1, a2;
        double[] s1, s2, t1, t2, envelope;
        double lb0, lb1, lb2, la1, la2;
        ulong rate, phase, samplesSeen;
        float[] db;

        public double SampleRate { get { return sampleRate; } }
        public double Position { get { return samplesSeen / sampleRate; } }

        public FilterBank(int bandsIn, int fpsIn, double sampleRateIn)
        {
            bands = Math.Max(bandsIn, 2);
            sampleRate = sampleRateIn;
            fps = (ulong)Math.Max(fpsIn, 1);
            int states = Bands.CHANNELS * bands;
            double width = Bands.OctaveWidth(bands);
            double[] fr = Bands.Frequencies(bands);
            b0 = new double[bands]; a1 = new double[bands]; a2 = new double[bands];
            for (int k = 0; k < bands; k++)
            {
                double f = Math.Min(fr[k], sampleRate * 0.45);
                double w0 = 2.0 * Math.PI * f / sampleRate;
                double alpha = Math.Sin(w0) * Math.Sinh(Math.Log(2.0) / 2.0 * width * w0 / Math.Sin(w0));
                double a0 = 1.0 + alpha;
                b0[k] = alpha / a0;
                a1[k] = -2.0 * Math.Cos(w0) / a0;
                a2[k] = (1.0 - alpha) / a0;
            }
            double ew0 = 2.0 * Math.PI * ENVELOPE_LOWPASS_HZ / sampleRate;
            double ealpha = Math.Sin(ew0) / (2.0 * ENVELOPE_LOWPASS_Q);
            double ea0 = 1.0 + ealpha;
            lb0 = (1.0 - Math.Cos(ew0)) / 2.0 / ea0;
            lb1 = (1.0 - Math.Cos(ew0)) / ea0;
            lb2 = lb0;
            la1 = -2.0 * Math.Cos(ew0) / ea0;
            la2 = (1.0 - ealpha) / ea0;
            s1 = new double[states]; s2 = new double[states]; t1 = new double[states];
            t2 = new double[states]; envelope = new double[states];
            rate = (ulong)Math.Max(Math.Round(sampleRate), 1.0);
            phase = 0; samplesSeen = 0;
            db = new float[states];
        }

        public void Reset()
        {
            Array.Clear(s1, 0, s1.Length); Array.Clear(s2, 0, s2.Length);
            Array.Clear(t1, 0, t1.Length); Array.Clear(t2, 0, t2.Length);
            Array.Clear(envelope, 0, envelope.Length);
        }

        public void Process(float[] left, float[] right, int count, Action<double, float[]> onFrame)
        {
            if (count > left.Length) count = left.Length;
            if (count > right.Length) count = right.Length;
            int done = 0;
            while (done < count)
            {
                ulong untilCut = (rate - phase + fps - 1) / fps;
                int n = (int)Math.Min(untilCut, (ulong)(count - done));
                if (n < 1) n = 1;
                Run(left, done, n, 0);
                Run(right, done, n, 1);
                done += n;
                samplesSeen += (ulong)n;
                phase += (ulong)n * fps;
                if (phase >= rate)
                {
                    phase -= rate;
                    for (int i = 0; i < db.Length; i++)
                    {
                        double e = envelope[i];
                        if (e < POWER_FLOOR) e = POWER_FLOOR;
                        db[i] = (float)(10.0 * Math.Log10(e));
                    }
                    onFrame(Position, db);
                }
            }
        }

        void Run(float[] x, int start, int n, int channel)
        {
            int baseIdx = channel * bands;
            int end = start + n;
            for (int k = 0; k < bands; k++)
            {
                double b = b0[k], c1 = a1[k], c2 = a2[k];
                int i = baseIdx + k;
                double bs1 = s1[i], bs2 = s2[i];
                double lt1 = t1[i], lt2 = t2[i];
                double e = envelope[i];
                for (int j = start; j < end; j++)
                {
                    float sample = x[j];
                    double v = (float.IsNaN(sample) || float.IsInfinity(sample)) ? 0.0 : (double)sample;
                    double y = b * v + bs1;
                    bs1 = bs2 - c1 * y;
                    bs2 = -b * v - c2 * y;
                    double p = y * y;
                    e = lb0 * p + lt1;
                    lt1 = lb1 * p - la1 * e + lt2;
                    lt2 = lb2 * p - la2 * e;
                }
                if (Math.Abs(bs1) < STATE_FLOOR && Math.Abs(bs2) < STATE_FLOOR) { bs1 = 0.0; bs2 = 0.0; }
                if (Math.Abs(lt1) < STATE_FLOOR && Math.Abs(lt2) < STATE_FLOOR) { lt1 = 0.0; lt2 = 0.0; }
                s1[i] = bs1; s2[i] = bs2; t1[i] = lt1; t2[i] = lt2; envelope[i] = e;
            }
        }
    }

    // ---------------------------------------------------------- level mapper
    public class LevelMapper
    {
        public const float DB_FLOOR = -90.0f;
        public const float DYNAMIC_RANGE_DB = 55.0f;
        public const float PEAK_HEADROOM_DB = 2.0f;
        public const float COMPRESSION = 0.6f;
        public const float PEAK_SEED_DB = -20.0f;
        public const float PEAK_DECAY_DB_PER_SEC = 6.0f;
        public const float TILT_DB_PER_OCTAVE = 1.0f;
        public const float PEAK_FLOOR_DB = -40.0f;

        float peakDb, decayPerFrame, tiltDbPerOctave;
        float[] tilt, tilted;

        public float PeakDb { get { return peakDb; } }

        public LevelMapper(int fps)
        {
            peakDb = PEAK_SEED_DB;
            decayPerFrame = PEAK_DECAY_DB_PER_SEC / Math.Max(fps, 1);
            tiltDbPerOctave = TILT_DB_PER_OCTAVE;
            tilt = new float[0]; tilted = new float[0];
        }

        static float Sanitise(float d)
        {
            if (!float.IsNaN(d) && !float.IsInfinity(d)) return Math.Max(d, DB_FLOOR);
            if (float.IsPositiveInfinity(d)) return 0.0f;
            return DB_FLOOR;
        }

        static float LevelInRange(float db, float floor, float ceiling)
        {
            if (float.IsNaN(db) || float.IsInfinity(db) || ceiling <= floor || db <= floor) return 0.0f;
            float t = (Math.Min(db, ceiling) - floor) / (ceiling - floor);
            if (t < 0.0f) t = 0.0f;
            return (float)Math.Pow(t, COMPRESSION);
        }

        void BuildTilt(int len)
        {
            tilt = new float[len];
            int n = len / Bands.CHANNELS;
            if (tiltDbPerOctave == 0.0f || n < 2 || len % Bands.CHANNELS != 0) return;
            float span = (float)Math.Log(Bands.FREQ_HIGH_HZ / Bands.FREQ_LOW_HZ, 2.0);
            for (int i = 0; i < len; i++)
            {
                float k = (float)(i % n) / (float)(n - 1);
                tilt[i] = tiltDbPerOctave * span * (k - 0.5f);
            }
        }

        public void Map(float[] db, int len, float[] outArr)
        {
            if (tilt.Length != len) BuildTilt(len);
            if (tilted.Length != len) tilted = new float[len];
            for (int i = 0; i < len; i++)
            {
                float d = Sanitise(db[i]);
                if (d > DB_FLOOR) tilted[i] = Math.Max(d + tilt[i], DB_FLOOR);
                else tilted[i] = d;
            }
            float frameMax = DB_FLOOR;
            for (int i = 0; i < len; i++) if (tilted[i] > frameMax) frameMax = tilted[i];
            if (frameMax > peakDb) peakDb = frameMax;
            else
            {
                float decayed = peakDb - decayPerFrame;
                peakDb = Math.Max(Math.Max(decayed, frameMax), PEAK_FLOOR_DB);
            }
            float ceiling = peakDb + PEAK_HEADROOM_DB;
            float floor = Math.Max(ceiling - DYNAMIC_RANGE_DB, DB_FLOOR);
            for (int i = 0; i < len; i++) outArr[i] = LevelInRange(tilted[i], floor, ceiling);
        }
    }

    // ------------------------------------------------------ spectrum + ring
    public class SpectrumRing
    {
        public const double CLOCK_STALE_SEC = 0.1;
        public const double LAG_TOLERANCE_SEC = 0.1;
        public const double RING_SECONDS = 2.0;

        readonly object gate = new object();
        int width, capacity, head, count;
        double[] pos;
        float[] levels;
        bool hasClock;
        double clockPos, clockAt;
        double maxGap;

        public int Width { get { return width; } }

        public SpectrumRing(int widthIn, int fpsIn)
        {
            double fps = Math.Max(fpsIn, 1);
            width = widthIn;
            capacity = Math.Max((int)Math.Ceiling(RING_SECONDS * fps), 2);
            pos = new double[capacity];
            levels = new float[capacity * width];
            head = 0; count = 0; hasClock = false;
            maxGap = 2.5 / fps;
        }

        int Slot(int i)
        {
            int s = head + capacity - count + i;
            return ((s % capacity) + capacity) % capacity;
        }

        public void Push(double p, float[] frame)
        {
            if (frame.Length != width) return;
            lock (gate)
            {
                pos[head] = p;
                Array.Copy(frame, 0, levels, head * width, width);
                head = (head + 1) % capacity;
                count = Math.Min(count + 1, capacity);
            }
        }

        public void SetAudibleClock(double position, double at)
        {
            lock (gate)
            {
                hasClock = true; clockPos = position; clockAt = at;
            }
        }

        bool Audible(double now, out double audible)
        {
            audible = 0.0;
            if (!hasClock) return false;
            if (now - clockAt > CLOCK_STALE_SEC) return false;
            audible = clockPos + (now - clockAt);
            return true;
        }

        public bool Read(double now, double lead, double[] ahead, float[] outArr)
        {
            lock (gate)
            {
                double audible;
                if (!Audible(now, out audible)) return false;
                int bands = ahead.Length;
                if (count == 0 || bands == 0 || width % bands != 0 || outArr.Length != width) return false;
                double target = audible + lead;
                double newest = pos[Slot(count - 1)];
                if (newest < target - LAG_TOLERANCE_SEC) return false;
                for (int k = 0; k < bands; k++)
                {
                    double want = target + ahead[k];
                    int lo = 0, hi = count;
                    while (lo < hi)
                    {
                        int mid = (lo + hi) / 2;
                        if (pos[Slot(mid)] <= want) lo = mid + 1;
                        else hi = mid;
                    }
                    int a, b;
                    float t;
                    if (lo == 0) { a = 0; b = 0; t = 0.0f; }
                    else if (lo == count) { a = lo - 1; b = lo - 1; t = 0.0f; }
                    else
                    {
                        double pa = pos[Slot(lo - 1)], pb = pos[Slot(lo)];
                        double gap = pb - pa;
                        if (gap <= 0.0 || gap > maxGap) { a = lo - 1; b = lo - 1; t = 0.0f; }
                        else { a = lo - 1; b = lo; t = (float)((want - pa) / gap); }
                    }
                    int sa = Slot(a) * width;
                    int sb = Slot(b) * width;
                    for (int c = k; c < width; c += bands)
                    {
                        float fa = levels[sa + c], fb = levels[sb + c];
                        outArr[c] = fa + (fb - fa) * t;
                    }
                }
                return true;
            }
        }
    }

    public class SpectrumReader
    {
        readonly SpectrumRing ring;
        readonly double[] ahead;
        public SpectrumReader(SpectrumRing ringIn, double[] aheadIn) { ring = ringIn; ahead = aheadIn; }
        public int Width { get { return ring.Width; } }
        public bool Read(double now, double leadSec, float[] outArr) { return ring.Read(now, leadSec, ahead, outArr); }
    }

    public class CaptureStats
    {
        public double SampleRate;
        public float Peak;
        public bool HeardSignal;
        public ulong Blocks;
    }

    public class LiveSpectrum
    {
        public readonly SpectrumRing Ring;
        readonly object gate = new object();
        double outputDelay;
        CaptureStats stats = new CaptureStats();

        public LiveSpectrum()
        {
            Ring = new SpectrumRing(Bands.BANDS * Bands.CHANNELS, Bands.FRAME_RATE);
        }

        public SpectrumReader Reader()
        {
            return new SpectrumReader(Ring, Bands.OnsetDelays(Bands.BANDS));
        }

        public double OutputDelay { get { lock (gate) { return outputDelay; } } set { lock (gate) { outputDelay = value; } } }

        public CaptureStats Stats
        {
            get
            {
                lock (gate)
                {
                    CaptureStats copy = new CaptureStats();
                    copy.SampleRate = stats.SampleRate; copy.Peak = stats.Peak;
                    copy.HeardSignal = stats.HeardSignal; copy.Blocks = stats.Blocks;
                    return copy;
                }
            }
        }

        public void UpdateStats(double sampleRate, float peak)
        {
            lock (gate)
            {
                stats.SampleRate = sampleRate;
                if (peak > stats.Peak) stats.Peak = peak;
                if (peak > 0.0f) stats.HeardSignal = true;
                stats.Blocks += 1;
            }
        }
    }

    public class Analyser
    {
        public const double DISCONTINUITY_SEC = 0.05;
        readonly LiveSpectrum live;
        FilterBank bank;
        LevelMapper mapper;
        float[] levels;
        bool hasExpected;
        double expectedStart;
        double timelineShift;

        public Analyser(LiveSpectrum liveIn)
        {
            live = liveIn;
            bank = null;
            mapper = new LevelMapper(Bands.FRAME_RATE);
            levels = new float[Bands.BANDS * Bands.CHANNELS];
            hasExpected = false; expectedStart = 0.0; timelineShift = 0.0;
        }

        public void Process(float[] left, float[] right, int count, double sampleRate, double start)
        {
            if (count == 0 || !(sampleRate > 0.0)) return;
            if (bank == null || bank.SampleRate != sampleRate)
            {
                double carried = bank != null ? bank.Position : 0.0;
                timelineShift += carried;
                bank = new FilterBank(Bands.BANDS, Bands.FRAME_RATE, sampleRate);
                hasExpected = false;
            }
            double duration = count / sampleRate;
            if (hasExpected && Math.Abs(start - expectedStart) > DISCONTINUITY_SEC)
            {
                timelineShift += start - expectedStart;
                bank.Reset();
            }
            hasExpected = true; expectedStart = start + duration;

            float peak = 0.0f;
            for (int i = 0; i < count; i++)
            {
                float a = Math.Abs(left[i]); if (a > peak) peak = a;
                float b = Math.Abs(right[i]); if (b > peak) peak = b;
            }
            float[] localLevels = levels;
            LevelMapper localMapper = mapper;
            SpectrumRing ring = live.Ring;
            double shift = timelineShift;
            bank.Process(left, right, count, delegate(double pos, float[] db)
            {
                localMapper.Map(db, db.Length, localLevels);
                ring.Push(pos + shift, localLevels);
            });
            double end = start + duration;
            ring.SetAudibleClock(bank.Position + shift - live.OutputDelay, end);
            live.UpdateStats(sampleRate, peak);
        }
    }

    // ------------------------------------------------------------- ridge
    public class RidgeParams
    {
        public int RidgeRows = 51;
        public double RidgeHeight = 0.621;
        public double RidgePeak = 0.6;
        public double RidgeDepthScale = 0.394;
        public double RidgeBottom = 0.01;
        public double RidgeSpan = 1.0;
        public double RidgeLineWidth = 1.25;
        public int RidgeOversample = 5;
        public double RidgeAlpha = 0.85;
        public double RidgeBackAlpha = 0.0;
        public double RidgeFadeCurve = 0.75;
        public double RidgeRowMs = 33.0;
        public double RidgeEmerge = 1.0;
        public bool RidgeRising = false;
        public double RidgeSpread = 1.0;
        public double RidgeSmooth = 0.1;
        public double RidgeGrain = 0.03;
        public double RidgeEdgeTaper = 0.22;
        public double RidgeAttack = 0.67;
        public double RidgeDecay = 0.5;
        public double RidgeGamma = 4.0;
        public double RidgeFloorCut = 0.6;
        public double RidgeGain = 1.15;
        public double RidgeAxisCurve = 0.75;
    }

    public class RidgeScratch
    {
        public float[] bell = new float[0];
        public double bellSigma = 0.0;
        public float[] secant = new float[0];
        public float[] slope = new float[0];
    }

    public class RidgeRandom
    {
        ulong state;
        public RidgeRandom(ulong seed) { state = seed; }
        ulong Next()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
        public void Reroll(float[] noise)
        {
            for (int i = 0; i < noise.Length; i++)
                noise[i] = (float)(Next() >> 40) / (float)(1u << 23) - 1.0f;
        }
    }

    public class RidgeHistory
    {
        public int Rows;
        public int Width;
        public float[] Slots;
        float[] silence;
        int head;

        public RidgeHistory(int rowsIn, int widthIn)
        {
            Rows = Math.Max(rowsIn, 1);
            Width = widthIn;
            Slots = new float[Rows * Width];
            silence = new float[Width];
            head = 0;
        }

        public void Push(float[] row)
        {
            int at = head * Width;
            int m = Math.Min(row.Length, Width);
            Array.Copy(row, 0, Slots, at, m);
            for (int i = m; i < Width; i++) Slots[at + i] = 0.0f;
            head = (head + 1) % Rows;
        }

        public float[] RowData(int k, out int offset)
        {
            if (k >= Rows) { offset = 0; return silence; }
            int i = (head + Rows - 1 - k) % Rows;
            offset = i * Width;
            return Slots;
        }
    }

    public class RidgeFrame
    {
        public int Rows;
        public float[] Live;
        public RidgeHistory History;
        public float[] Edge;
        public RidgeParams Layout;
        public double Phase;
        public ulong Cuts;

        public float[] Levels(int k, out int offset)
        {
            if (k == 0) { offset = 0; return Live; }
            return History.RowData(k - 1, out offset);
        }
    }

    public static class RidgeMath
    {
        public const double EASE_REFERENCE_DT = 1.0 / 60.0;
        public static double JsRound(double x) { return Math.Floor(x + 0.5); }

        public static double EaseAlpha(double ease, double dt)
        {
            if (dt <= 0.0) return 0.0;
            if (ease < 0.0) ease = 0.0; if (ease > 1.0) ease = 1.0;
            return 1.0 - Math.Pow(1.0 - ease, dt / EASE_REFERENCE_DT);
        }

        public static double EaseHalfTime(double ease)
        {
            if (ease < 0.0) ease = 0.0; if (ease > 1.0) ease = 1.0;
            double rest = 1.0 - ease;
            if (rest <= 0.0) return 0.0;
            if (rest >= 1.0) return double.PositiveInfinity;
            return EASE_REFERENCE_DT * Math.Log(0.5) / Math.Log(rest);
        }

        public static double SyncLead(RidgeParams p, double displayDelay, double paintPeriod, double analysisPeriod)
        {
            return displayDelay + paintPeriod / 2.0 + analysisPeriod / 2.0 + EaseHalfTime(p.RidgeAttack);
        }

        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        public static void MixBands(float[] levels, int channels, int n, float[] outArr)
        {
            if (channels == 0 || levels.Length != n * channels) { Array.Clear(outArr, 0, n); return; }
            double scale = 1.0 / channels;
            for (int k = 0; k < n; k++)
            {
                double sum = 0.0;
                for (int c = 0; c < channels; c++) sum += levels[c * n + k];
                outArr[k] = (float)(sum * scale);
            }
        }

        public static void SmoothRow(float[] src, int n, float[] outArr, double amount)
        {
            double side = amount / 2.0;
            double own = 1.0 - amount;
            for (int i = 0; i < n; i++)
            {
                double l = src[i > 0 ? i - 1 : 0];
                double r = src[i + 1 < n ? i + 1 : n - 1];
                outArr[i] = (float)(own * src[i] + side * (l + r));
            }
        }

        public static void SpreadRow(float[] src, int n, float[] outArr, double sigma, RidgeScratch scratch)
        {
            if (!(sigma > 0.0)) { Array.Copy(src, outArr, n); return; }
            if (n == 0) return;
            int radius = Math.Min(n - 1, (int)Math.Ceiling(sigma * 3.0));
            if (sigma != scratch.bellSigma || scratch.bell.Length != radius + 1)
            {
                float[] bell = new float[radius + 1];
                for (int d = 0; d <= radius; d++)
                    bell[d] = (float)Math.Exp(-((double)(d * d)) / (2.0 * sigma * sigma));
                scratch.bell = bell; scratch.bellSigma = sigma;
            }
            float[] b = scratch.bell;
            for (int i = 0; i < n; i++)
            {
                double best = src[i];
                for (int d = 1; d <= radius; d++)
                {
                    double k = b[d];
                    if (i >= d) best = Math.Max(best, src[i - d] * k);
                    if (i + d < n) best = Math.Max(best, src[i + d] * k);
                }
                outArr[i] = (float)best;
            }
        }

        public static void ApplyGrain(float[] src, float[] outArr, float[] noise, double amount)
        {
            int n = src.Length;
            if (!(amount > 0.0)) { Array.Copy(src, outArr, n); return; }
            for (int i = 0; i < n; i++)
            {
                double v = src[i] * (1.0 + amount * noise[i]);
                outArr[i] = v > 0.0 ? (float)v : 0.0f;
            }
        }

        public static float[] EdgeWindow(int n, double taper)
        {
            int ramp = (int)JsRound(Math.Max(taper, 0.0) * n);
            float[] w = new float[n];
            for (int i = 0; i < n; i++)
            {
                int fromEdge = Math.Min(i, n - 1 - i);
                if (ramp == 0 || fromEdge >= ramp) w[i] = 1.0f;
                else w[i] = (float)(0.5 - 0.5 * Math.Cos(Math.PI * fromEdge / ramp));
            }
            return w;
        }

        public static void AxisSamples(int bands, double curve, float[] outArr)
        {
            if (outArr.Length == 0) return;
            int last = outArr.Length - 1;
            double inverse = curve > 0.0 ? 1.0 / curve : 1.0;
            double span = Math.Max(bands - 1, 0);
            for (int j = 0; j < outArr.Length; j++)
            {
                double x = last > 0 ? (double)j / last : 0.0;
                outArr[j] = (float)(Math.Pow(x, inverse) * span);
            }
        }

        public static void MonotoneTangents(float[] y, int n, float[] slope, ref float[] secant)
        {
            if (n == 0) return;
            if (n == 1) { slope[0] = 0.0f; return; }
            if (secant.Length < n - 1) secant = new float[n - 1];
            float[] d = secant;
            for (int k = 0; k < n - 1; k++) d[k] = y[k + 1] - y[k];
            slope[0] = d[0];
            slope[n - 1] = d[n - 2];
            for (int k = 1; k < n - 1; k++)
            {
                double l = d[k - 1], r = d[k];
                slope[k] = (l * r <= 0.0) ? 0.0f : (float)((l + r) / 2.0);
            }
            for (int k = 0; k < n - 1; k++)
            {
                if (d[k] == 0.0f) { slope[k] = 0.0f; slope[k + 1] = 0.0f; continue; }
                double dk = d[k];
                double a = slope[k] / dk;
                double b = slope[k + 1] / dk;
                double r2 = a * a + b * b;
                if (r2 > 9.0)
                {
                    double t = 3.0 / Math.Sqrt(r2);
                    slope[k] = (float)(t * a * dk);
                    slope[k + 1] = (float)(t * b * dk);
                }
            }
        }

        public static void ResampleRow(float[] src, int n, float[] at, float[] outArr, RidgeScratch scratch)
        {
            if (n == 0 || outArr.Length != at.Length) { Array.Clear(outArr, 0, outArr.Length); return; }
            if (n == 1) { for (int i = 0; i < outArr.Length; i++) outArr[i] = src[0]; return; }
            if (scratch.slope.Length < n) scratch.slope = new float[n];
            MonotoneTangents(src, n, scratch.slope, ref scratch.secant);
            float[] m = scratch.slope;
            double top = n - 1;
            for (int j = 0; j < outArr.Length; j++)
            {
                double c = Clamp(at[j], 0.0, top);
                int i = Math.Min((int)Math.Floor(c), n - 2);
                double t = c - i;
                double t2 = t * t;
                double t3 = t2 * t;
                outArr[j] = (float)((2.0 * t3 - 3.0 * t2 + 1.0) * src[i]
                    + (t3 - 2.0 * t2 + t) * m[i]
                    + (-2.0 * t3 + 3.0 * t2) * src[i + 1]
                    + (t3 - t2) * m[i + 1]);
            }
        }
    }

    // --------------------------------------------------------- ridge state
    public class Ridge
    {
        public const double MAX_STEP = 1.0 / 240.0;
        public const double STALL = 0.25;
        public const double MIN_VISIBLE_HEIGHT = 0.5;
        public const float SILENCE = 1e-6f;
        const int CHANNELS = 2;
        const int DEFAULT_BANDS = 64;

        public RidgeParams Params;
        public double LeadSec = 0.0;
        public bool KeepMoving = false;

        float[] levels;
        float peak;
        float[] raw, target, shaped, spread, smoothed;
        float[] fine, axis, taper, grain, grained;
        double axisCurve = double.NaN, taperAmount = double.NaN;
        RidgeHistory history;
        RidgeRandom random;
        RidgeScratch scratch = new RidgeScratch();
        bool hasLastStep = false;
        double lastStepAt = 0.0;
        double lastRowAt = 0.0;
        ulong cuts = 0;
        bool hasQuiet = false;
        double quietSince = 0.0;
        bool idle = false;
        int paintedRows = 0;
        int drawRows = 0;

        public int RowCount { get { return Math.Max(Params.RidgeRows, 1); } }
        public double RowPeriod { get { return Math.Max(Params.RidgeRowMs / 1000.0, 1e-3); } }
        public int DrawRows { get { return drawRows; } }
        public bool IsIdle { get { return idle; } }
        public float[] LevelsArr { get { return levels; } }
        public double LastRowAt { get { return lastRowAt; } }

        public Ridge(RidgeParams paramsIn, ulong seed)
        {
            Params = paramsIn;
            int n = DEFAULT_BANDS;
            levels = new float[n];
            peak = 0.0f;
            raw = new float[n * CHANNELS];
            target = new float[n]; shaped = new float[n]; spread = new float[n]; smoothed = new float[n];
            fine = new float[0]; axis = new float[0]; taper = new float[0]; grain = new float[0]; grained = new float[0];
            history = null;
            random = new RidgeRandom(seed);
        }

        public static float Shape(float level, RidgeParams p)
        {
            if (!(p.RidgeFloorCut > 0.0 || p.RidgeGamma != 1.0 || p.RidgeGain != 1.0)) return level;
            double v = level;
            if (v <= p.RidgeFloorCut) v = 0.0;
            else v = (v - p.RidgeFloorCut) / (1.0 - p.RidgeFloorCut);
            if (p.RidgeGamma != 1.0) v = Math.Pow(v, p.RidgeGamma);
            return (float)Math.Min(v * p.RidgeGain, 1.0);
        }

        bool IsFlat(float peakIn, double height)
        {
            double rise = height * Params.RidgePeak * Math.Max(Params.RidgeDepthScale, 1.0);
            return peakIn * rise < MIN_VISIBLE_HEIGHT;
        }

        public bool Advance(double now, SpectrumReader source, double height)
        {
            SizeBuffers(source);
            int rows = RowCount;
            double rowPeriod = RowPeriod;

            double prev;
            if (hasLastStep)
            {
                if (now >= lastStepAt && now - lastStepAt <= STALL) prev = lastStepAt;
                else
                {
                    double gap = now - lastStepAt;
                    lastRowAt += gap;
                    if (hasQuiet) quietSince += gap;
                    prev = now;
                }
            }
            else
            {
                lastRowAt = now;
                prev = now;
            }
            hasLastStep = true; lastStepAt = now;

            if (idle && KeepMoving)
            {
                idle = false;
                lastRowAt = now;
            }
            if (idle)
            {
                Step(now, now - prev, source, height);
                if (!hasQuiet) { idle = false; lastRowAt = now; }
                else if (rows == paintedRows) return false;
            }
            else
            {
                double t = prev;
                while (true)
                {
                    double nextCut = lastRowAt + rowPeriod;
                    double to = Math.Min(t + MAX_STEP, now);
                    bool cut = nextCut <= to;
                    if (cut) to = Math.Max(nextCut, t);
                    Step(to, to - t, source, height);
                    t = to;
                    if (cut)
                    {
                        CutRow();
                        lastRowAt = nextCut;
                        double limit = (rows + 1) * rowPeriod;
                        if (!KeepMoving && hasQuiet && t - quietSince > limit)
                        {
                            idle = true;
                            break;
                        }
                    }
                    if (t >= now) break;
                }
            }

            paintedRows = rows;
            drawRows = 0;
            if (levels.Length < 2) return true;
            RidgeMath.ResampleRow(levels, levels.Length, axis, fine, scratch);
            RidgeMath.ApplyGrain(fine, grained, grain, Params.RidgeGrain);
            drawRows = rows;
            return true;
        }

        public RidgeFrame Frame(double now)
        {
            if (drawRows == 0) return null;
            if (history == null) return null;
            double phase = idle ? 0.0 : RidgeMath.Clamp((now - lastRowAt) / RowPeriod, 0.0, 1.0);
            RidgeFrame f = new RidgeFrame();
            f.Rows = drawRows; f.Live = grained; f.History = history; f.Edge = taper;
            f.Layout = Params; f.Phase = phase; f.Cuts = cuts;
            return f;
        }

        void Step(double t, double dt, SpectrumReader source, double height)
        {
            bool haveFrame = source != null && source.Read(t, LeadSec, raw);
            if (!haveFrame && peak == 0.0f)
            {
                if (!hasQuiet) { hasQuiet = true; quietSince = t; }
                return;
            }
            int n = target.Length;
            if (haveFrame) RidgeMath.MixBands(raw, CHANNELS, n, target);
            else Array.Clear(target, 0, n);

            RidgeParams p = Params;
            for (int i = 0; i < n; i++) shaped[i] = Shape(target[i], p);
            float[] input = shaped;
            if (p.RidgeSpread > 0.0)
            {
                RidgeMath.SpreadRow(input, n, spread, p.RidgeSpread, scratch);
                input = spread;
            }
            if (p.RidgeSmooth > 0.0)
            {
                RidgeMath.SmoothRow(input, n, smoothed, p.RidgeSmooth);
                input = smoothed;
            }
            double alphaAttack = RidgeMath.EaseAlpha(p.RidgeAttack, dt);
            double alphaDecay = RidgeMath.EaseAlpha(p.RidgeDecay, dt);
            float peakNow = 0.0f;
            for (int i = 0; i < n; i++)
            {
                double prev = levels[i];
                double level = input[i];
                double alpha = level > prev ? alphaAttack : alphaDecay;
                float value = (float)(prev + (level - prev) * alpha);
                if (!haveFrame && value < SILENCE) value = 0.0f;
                levels[i] = value;
                if (value > peakNow) peakNow = value;
            }
            peak = peakNow;
            if (!IsFlat(peakNow, height)) hasQuiet = false;
            else if (!hasQuiet) { hasQuiet = true; quietSince = t; }
        }

        void CutRow()
        {
            if (levels.Length < 2) return;
            RidgeMath.ResampleRow(levels, levels.Length, axis, fine, scratch);
            RidgeMath.ApplyGrain(fine, grained, grain, Params.RidgeGrain);
            if (history != null)
            {
                history.Push(grained);
                cuts++;
            }
            random.Reroll(grain);
        }

        void SizeBuffers(SpectrumReader source)
        {
            if (source != null && source.Width != raw.Length)
            {
                int width = source.Width;
                int points = width / CHANNELS;
                raw = new float[width];
                levels = new float[points];
                target = new float[points]; shaped = new float[points];
                spread = new float[points]; smoothed = new float[points];
                peak = 0.0f;
            }
            int pts = levels.Length;
            if (pts < 2) return;
            int perBand = Math.Min(Math.Max(Params.RidgeOversample, 1), 8);
            int fineN = (pts - 1) * perBand + 1;
            bool resized = fine.Length != fineN;
            if (resized)
            {
                fine = new float[fineN]; grain = new float[fineN]; grained = new float[fineN]; axis = new float[fineN];
                random.Reroll(grain);
            }
            int rows = RowCount;
            if (history == null || history.Rows != rows || history.Width != fineN)
                history = new RidgeHistory(rows, fineN);
            if (resized || taperAmount != Params.RidgeEdgeTaper)
            {
                taper = RidgeMath.EdgeWindow(fineN, Params.RidgeEdgeTaper);
                taperAmount = Params.RidgeEdgeTaper;
            }
            if (resized || axisCurve != Params.RidgeAxisCurve)
            {
                RidgeMath.AxisSamples(pts, Params.RidgeAxisCurve, axis);
                axisCurve = Params.RidgeAxisCurve;
            }
        }
    }

    // ------------------------------------------------- layout + geometry
    public struct RidgeTarget
    {
        public int PixelWidth;
        public int PixelHeight;
        public double Scale;
        public double Height() { return PixelHeight / Scale; }
    }

    public class RowGeometry
    {
        public double Baseline;
        public double Scale;
        public double Alpha;
    }

    public class RowPlacement
    {
        public int Row;
        public double Baseline;
        public double Rise;
        public double Alpha;
        public bool HasFloor;
        public double Floor;
    }

    public static class Layout
    {
        public static RowGeometry RidgeRow(double depth, double h, RidgeParams p)
        {
            RowGeometry g = new RowGeometry();
            double front = h * (1.0 - p.RidgeBottom);
            g.Baseline = front - depth * h * p.RidgeHeight;
            g.Scale = h * p.RidgePeak * (1.0 + (p.RidgeDepthScale - 1.0) * depth);
            double behind = Math.Max(1.0 - depth, 0.0);
            g.Alpha = p.RidgeBackAlpha + (p.RidgeAlpha - p.RidgeBackAlpha) * Math.Pow(behind, p.RidgeFadeCurve);
            return g;
        }

        public static void Place(RidgeFrame frame, RidgeTarget target, List<RowPlacement> outList)
        {
            outList.Clear();
            int rows = frame.Rows;
            if (rows == 0 || target.PixelWidth == 0 || target.PixelHeight == 0 || !(target.Scale > 0.0)) return;
            RidgeParams p = frame.Layout;
            double scale = target.Scale;
            double h = target.Height();
            double halfStroke = p.RidgeLineWidth * scale / 2.0;
            double frontY = RidgeRow(0.0, h, p).Baseline;
            double backY = RidgeRow(rows > 1 ? 1.0 : 0.0, h, p).Baseline;
            double front = RidgeMath.JsRound(frontY * scale - halfStroke) + halfStroke;
            double pitch = rows > 1 ? RidgeMath.JsRound((frontY - backY) / (rows - 1) * scale) : 0.0;

            int span = Math.Max(rows, 2) - 1;
            double phase = RidgeMath.Clamp(frame.Phase, 0.0, 1.0);
            double shift = RidgeMath.JsRound(phase * pitch);

            RowGeometry g0 = RidgeRow(0.0, h, p);
            AddPlacement(outList, 0, p.RidgeRising ? front + pitch - shift : front, g0.Scale * scale, g0.Alpha);
            if (rows > 1)
            {
                int histRows = frame.History.Rows;
                for (int j = 0; j < histRows; j++)
                {
                    double depth = (j + phase) / span;
                    if (depth > 1.0) break;
                    if (!p.RidgeRising && j == 0 && shift < p.RidgeEmerge) continue;
                    RowGeometry gj = RidgeRow(depth, h, p);
                    AddPlacement(outList, j + 1, front - j * pitch - shift, gj.Scale * scale, gj.Alpha);
                }
            }
            int count = outList.Count;
            for (int i = 0; i < Math.Max(count - 1, 0); i++)
            {
                outList[i].HasFloor = true;
                outList[i].Floor = Math.Min(outList[i].Baseline, outList[i + 1].Baseline + halfStroke + 1.0);
            }
            outList.Reverse();
        }

        static void AddPlacement(List<RowPlacement> list, int row, double baseline, double rise, double alpha)
        {
            RowPlacement pl = new RowPlacement();
            pl.Row = row; pl.Baseline = baseline; pl.Rise = rise; pl.Alpha = alpha; pl.HasFloor = false; pl.Floor = 0.0;
            list.Add(pl);
        }
    }

    public struct EraseSpan { public float X0, X1, Top0, Top1, Floor; }
    public struct StrokeSegment { public float X1, Y1, X2, Y2, Alpha; }
    public class RowDraw
    {
        public int SpansStart, SpansEnd, SegmentsStart, SegmentsEnd;
        public float Baseline, Rise;
        public ulong Id;
    }
    public class DrawList
    {
        public List<EraseSpan> Spans = new List<EraseSpan>();
        public List<StrokeSegment> Segments = new List<StrokeSegment>();
        public List<RowDraw> Rows = new List<RowDraw>();
        public void Clear() { Spans.Clear(); Segments.Clear(); Rows.Clear(); }
    }

    public class GeometryBuilder
    {
        readonly List<RowPlacement> placements = new List<RowPlacement>();

        struct Pt { public float X, Y; }
        Pt[] points = new Pt[0];

        public void Build(RidgeFrame frame, RidgeTarget target, DrawList list)
        {
            list.Clear();
            if (frame == null) return;
            int n = frame.Edge.Length;
            if (n < 2 || frame.Rows == 0) return;
            Layout.Place(frame, target, placements);
            if (placements.Count == 0) return;
            RidgeParams p = frame.Layout;
            double fieldW = target.PixelWidth * p.RidgeSpan;
            double fieldX = (target.PixelWidth - fieldW) / 2.0;
            double step = fieldW / (n - 1);
            if (points.Length < n)
            {
                points = new Pt[n];
            }
            for (int pi = 0; pi < placements.Count; pi++)
            {
                RowPlacement place = placements[pi];
                int offset;
                float[] values = frame.Levels(place.Row, out offset);
                for (int i = 0; i < n; i++)
                {
                    float level = (values != null && i < values.Length) ? values[offset + i] : 0.0f;
                    double y = place.Baseline - level * frame.Edge[i] * place.Rise;
                    points[i].X = (float)(fieldX + i * step);
                    points[i].Y = (float)y;
                }
                int spanStart = list.Spans.Count;
                if (place.HasFloor) Erase(points, n, place.Floor, list.Spans);
                int segStart = list.Segments.Count;
                if (place.Alpha > 0.0) Stroke(points, n, (float)place.Alpha, list.Segments);
                RowDraw row = new RowDraw();
                row.SpansStart = spanStart; row.SpansEnd = list.Spans.Count;
                row.SegmentsStart = segStart; row.SegmentsEnd = list.Segments.Count;
                row.Baseline = (float)place.Baseline; row.Rise = (float)place.Rise;
                unchecked
                {
                    row.Id = (place.Row == 0 && !p.RidgeRising) ? ulong.MaxValue : (frame.Cuts - (ulong)place.Row);
                }
                list.Rows.Add(row);
            }
        }

        static void Erase(Pt[] points, int n, double floor, List<EraseSpan> outList)
        {
            float f = (float)floor;
            for (int i = 0; i < n - 1; i++)
            {
                float ax = points[i].X, ayF = points[i].Y;
                float bx = points[i + 1].X, byF = points[i + 1].Y;
                double ay = ayF, by = byF;
                bool aAbove = ay < floor, bAbove = by < floor;
                if (!aAbove && !bAbove) continue;
                EraseSpan span;
                span.X0 = ax; span.X1 = bx; span.Top0 = ayF; span.Top1 = byF; span.Floor = f;
                if (aAbove != bAbove)
                {
                    double t = (floor - ay) / (by - ay);
                    float crossing = (float)(ax + t * (bx - ax));
                    if (aAbove) { span.X1 = crossing; span.Top1 = f; }
                    else { span.X0 = crossing; span.Top0 = f; }
                }
                outList.Add(span);
            }
        }

        static void Stroke(Pt[] points, int n, float alpha, List<StrokeSegment> outList)
        {
            for (int i = 0; i < n - 1; i++)
            {
                StrokeSegment s;
                s.X1 = points[i].X; s.Y1 = points[i].Y; s.X2 = points[i + 1].X; s.Y2 = points[i + 1].Y; s.Alpha = alpha;
                outList.Add(s);
            }
        }
    }

    // -------------------------------------------------------------- raster
    public class Canvas
    {
        public int Width;
        public int Height;
        public float[] Pixels;
        public float[] Levels;
        float[] top, low, high;

        public Canvas(int width, int height)
        {
            Width = width; Height = height;
            Pixels = new float[width * height];
            Levels = new float[width * height];
            top = new float[width]; low = new float[width]; high = new float[width];
        }

        struct Range { public int First, Last; }
        static Range Columns(float x0, float x1, int width)
        {
            int first = (int)Math.Max(Math.Floor(x0), 0.0);
            int last = (int)Math.Min(Math.Max(Math.Ceiling(x1), 0.0), width);
            if (first > last) first = last;
            Range r; r.First = first; r.Last = last; return r;
        }

        public void Draw(DrawList list, float halfWidth)
        {
            Array.Clear(Pixels, 0, Pixels.Length);
            for (int ri = 0; ri < list.Rows.Count; ri++)
            {
                RowDraw row = list.Rows[ri];
                int spanCount = row.SpansEnd - row.SpansStart;
                if (spanCount > 0)
                {
                    float floor = list.Spans[row.SpansStart].Floor;
                    for (int c = 0; c < Width; c++) top[c] = float.PositiveInfinity;
                    for (int si = row.SpansStart; si < row.SpansEnd; si++)
                    {
                        EraseSpan span = list.Spans[si];
                        if (!(span.X1 > span.X0)) continue;
                        Range r = Columns(span.X0, span.X1, Width);
                        for (int col = r.First; col < r.Last; col++)
                        {
                            float x = (float)col + 0.5f;
                            if (x < span.X0) x = span.X0; if (x > span.X1) x = span.X1;
                            float t = (x - span.X0) / (span.X1 - span.X0);
                            float y = span.Top0 + t * (span.Top1 - span.Top0);
                            if (y < top[col]) top[col] = y;
                        }
                    }
                    for (int col = 0; col < Width; col++)
                    {
                        float topv = top[col];
                        if (topv < floor) Cover(col, topv, floor, 0.0f, false, 0.0f, 0.0f);
                    }
                }
                int segCount = row.SegmentsEnd - row.SegmentsStart;
                if (segCount == 0) continue;
                float alpha = list.Segments[row.SegmentsStart].Alpha;
                for (int c = 0; c < Width; c++) { low[c] = float.PositiveInfinity; high[c] = float.NegativeInfinity; }
                for (int si = row.SegmentsStart; si < row.SegmentsEnd; si++)
                {
                    StrokeSegment seg = list.Segments[si];
                    if (!(seg.X2 > seg.X1)) continue;
                    float slope = (seg.Y2 - seg.Y1) / (seg.X2 - seg.X1);
                    Range r = Columns(seg.X1, seg.X2, Width);
                    for (int col = r.First; col < r.Last; col++)
                    {
                        float left = Math.Max((float)col, seg.X1);
                        float right = Math.Min((float)col + 1.0f, seg.X2);
                        float a = seg.Y1 + (left - seg.X1) * slope;
                        float b = seg.Y1 + (right - seg.X1) * slope;
                        float mn = Math.Min(a, b), mx = Math.Max(a, b);
                        if (mn < low[col]) low[col] = mn;
                        if (mx > high[col]) high[col] = mx;
                    }
                }
                for (int col = 0; col < Width; col++)
                {
                    float lo = low[col], hi = high[col];
                    if (lo <= hi)
                        Cover(col, lo - halfWidth, hi + halfWidth, alpha, true, row.Baseline, row.Rise);
                }
            }
        }

        void Cover(int column, float from, float to, float value, bool hasRow, float baseline, float rise)
        {
            if (from < 0.0f) from = 0.0f;
            if (to > Height) to = (float)Height;
            if (!(to > from)) return;
            int first = (int)Math.Floor(from);
            int last = Math.Min((int)Math.Ceiling(to), Height);
            for (int y = first; y < last; y++)
            {
                float share = Math.Min(to, (float)y + 1.0f) - Math.Max(from, (float)y);
                if (share >= 0.5f)
                {
                    int at = y * Width + column;
                    Pixels[at] = value;
                    Levels[at] = (hasRow && rise > 0.0f)
                        ? (float)RidgeMath.Clamp((baseline - ((float)y + 0.5f)) / rise, 0.0, 1.0)
                        : 0.0f;
                }
            }
        }
    }

    // -------------------------------------------------------------- colour
    public static class ColourMath
    {
        public static int Mix(int a, int b, float t)
        {
            if (t < 0.0f) t = 0.0f; if (t > 1.0f) t = 1.0f;
            int ar = (a >> 16) & 255, ag = (a >> 8) & 255, ab = a & 255;
            int br = (b >> 16) & 255, bg = (b >> 8) & 255, bb = b & 255;
            int r = (int)(ar + (br - ar) * t + 0.5f);
            int g = (int)(ag + (bg - ag) * t + 0.5f);
            int bl = (int)(ab + (bb - ab) * t + 0.5f);
            return (r << 16) | (g << 8) | bl;
        }
    }

    public class Gradient
    {
        public int[] Stops = new int[3];
        public Gradient(int[] stopsIn) { for (int i = 0; i < 3; i++) Stops[i] = stopsIn[i]; }

        public int At(float t)
        {
            if (float.IsNaN(t)) t = 0.0f;
            if (t < 0.0f) t = 0.0f; if (t > 1.0f) t = 1.0f;
            t *= 2.0f;
            if (t <= 1.0f) return ColourMath.Mix(Stops[0], Stops[1], t);
            return ColourMath.Mix(Stops[1], Stops[2], t - 1.0f);
        }
    }

    public class Paint
    {
        public Gradient Gradient;
        public float TopLevel;
        public float Full;
        public int Backdrop;
        public bool HasBackground;
        public int Background;

        public int Colour(float brightness, float level, float curve)
        {
            float strength = Full > 0.0f ? (float)Math.Pow(Math.Min(brightness / Full, 1.0f), curve) : 1.0f;
            float along = TopLevel > 0.0f ? level / TopLevel : 0.0f;
            return ColourMath.Mix(Backdrop, Gradient.At(along), strength);
        }
    }

    // --------------------------------------------------------------- cells
    public class CellStyle
    {
        public int[] Glyphs = new int[256];
        public float Curve;
    }

    public static class Cells
    {
        public const int Across = 2, Down = 4;
        public const float LIT = 0.04f;
        public const float KEEP = 0.7f;

        static readonly int[] OCTANTS = new int[] {
            0x20,0x1CEA8,0x1CEAB,0x1FB82,0x1CD00,0x2598,0x1CD01,0x1CD02,
            0x1CD03,0x1CD04,0x259D,0x1CD05,0x1CD06,0x1CD07,0x1CD08,0x2580,
            0x1CD09,0x1CD0A,0x1CD0B,0x1CD0C,0x1FBE6,0x1CD0D,0x1CD0E,0x1CD0F,
            0x1CD10,0x1CD11,0x1CD12,0x1CD13,0x1CD14,0x1CD15,0x1CD16,0x1CD17,
            0x1CD18,0x1CD19,0x1CD1A,0x1CD1B,0x1CD1C,0x1CD1D,0x1CD1E,0x1CD1F,
            0x1FBE7,0x1CD20,0x1CD21,0x1CD22,0x1CD23,0x1CD24,0x1CD25,0x1CD26,
            0x1CD27,0x1CD28,0x1CD29,0x1CD2A,0x1CD2B,0x1CD2C,0x1CD2D,0x1CD2E,
            0x1CD2F,0x1CD30,0x1CD31,0x1CD32,0x1CD33,0x1CD34,0x1CD35,0x1FB85,
            0x1CEA3,0x1CD36,0x1CD37,0x1CD38,0x1CD39,0x1CD3A,0x1CD3B,0x1CD3C,
            0x1CD3D,0x1CD3E,0x1CD3F,0x1CD40,0x1CD41,0x1CD42,0x1CD43,0x1CD44,
            0x2596,0x1CD45,0x1CD46,0x1CD47,0x1CD48,0x258C,0x1CD49,0x1CD4A,
            0x1CD4B,0x1CD4C,0x259E,0x1CD4D,0x1CD4E,0x1CD4F,0x1CD50,0x259B,
            0x1CD51,0x1CD52,0x1CD53,0x1CD54,0x1CD55,0x1CD56,0x1CD57,0x1CD58,
            0x1CD59,0x1CD5A,0x1CD5B,0x1CD5C,0x1CD5D,0x1CD5E,0x1CD5F,0x1CD60,
            0x1CD61,0x1CD62,0x1CD63,0x1CD64,0x1CD65,0x1CD66,0x1CD67,0x1CD68,
            0x1CD69,0x1CD6A,0x1CD6B,0x1CD6C,0x1CD6D,0x1CD6E,0x1CD6F,0x1CD70,
            0x1CEA0,0x1CD71,0x1CD72,0x1CD73,0x1CD74,0x1CD75,0x1CD76,0x1CD77,
            0x1CD78,0x1CD79,0x1CD7A,0x1CD7B,0x1CD7C,0x1CD7D,0x1CD7E,0x1CD7F,
            0x1CD80,0x1CD81,0x1CD82,0x1CD83,0x1CD84,0x1CD85,0x1CD86,0x1CD87,
            0x1CD88,0x1CD89,0x1CD8A,0x1CD8B,0x1CD8C,0x1CD8D,0x1CD8E,0x1CD8F,
            0x2597,0x1CD90,0x1CD91,0x1CD92,0x1CD93,0x259A,0x1CD94,0x1CD95,
            0x1CD96,0x1CD97,0x2590,0x1CD98,0x1CD99,0x1CD9A,0x1CD9B,0x259C,
            0x1CD9C,0x1CD9D,0x1CD9E,0x1CD9F,0x1CDA0,0x1CDA1,0x1CDA2,0x1CDA3,
            0x1CDA4,0x1CDA5,0x1CDA6,0x1CDA7,0x1CDA8,0x1CDA9,0x1CDAA,0x1CDAB,
            0x2582,0x1CDAC,0x1CDAD,0x1CDAE,0x1CDAF,0x1CDB0,0x1CDB1,0x1CDB2,
            0x1CDB3,0x1CDB4,0x1CDB5,0x1CDB6,0x1CDB7,0x1CDB8,0x1CDB9,0x1CDBA,
            0x1CDBB,0x1CDBC,0x1CDBD,0x1CDBE,0x1CDBF,0x1CDC0,0x1CDC1,0x1CDC2,
            0x1CDC3,0x1CDC4,0x1CDC5,0x1CDC6,0x1CDC7,0x1CDC8,0x1CDC9,0x1CDCA,
            0x1CDCB,0x1CDCC,0x1CDCD,0x1CDCE,0x1CDCF,0x1CDD0,0x1CDD1,0x1CDD2,
            0x1CDD3,0x1CDD4,0x1CDD5,0x1CDD6,0x1CDD7,0x1CDD8,0x1CDD9,0x1CDDA,
            0x2584,0x1CDDB,0x1CDDC,0x1CDDD,0x1CDDE,0x2599,0x1CDDF,0x1CDE0,
            0x1CDE1,0x1CDE2,0x259F,0x1CDE3,0x2586,0x1CDE4,0x1CDE5,0x2588
        };

        static readonly int[,] STAND_INS = new int[,] {
            {0x01,0x05},{0x02,0x0A},{0x40,0x50},{0x80,0xA0},{0x14,0x15},{0x28,0x2A}
        };

        public static CellStyle Octants()
        {
            CellStyle s = new CellStyle();
            Array.Copy(OCTANTS, s.Glyphs, 256);
            s.Curve = 0.6f;
            return s;
        }

        public static CellStyle CautiousOctants()
        {
            CellStyle s = Octants();
            for (int i = 0; i < 6; i++) s.Glyphs[STAND_INS[i, 0]] = OCTANTS[STAND_INS[i, 1]];
            return s;
        }

        public static CellStyle Braille()
        {
            int[] dot = new int[] { 0x01, 0x08, 0x02, 0x10, 0x04, 0x20, 0x40, 0x80 };
            CellStyle s = new CellStyle();
            for (int pattern = 0; pattern < 256; pattern++)
            {
                int sum = 0;
                for (int bit = 0; bit < 8; bit++) if ((pattern & (1 << bit)) != 0) sum += dot[bit];
                s.Glyphs[pattern] = 0x2800 + sum;
            }
            s.Curve = 0.35f;
            return s;
        }

        static string[] GlyphStrings(CellStyle style)
        {
            string[] strs = new string[256];
            for (int i = 0; i < 256; i++) strs[i] = char.ConvertFromUtf32(style.Glyphs[i]);
            return strs;
        }

        public static string Encode(Canvas canvas, CellStyle style, Paint paint)
        {
            string[] glyphs = GlyphStrings(style);
            int cols = canvas.Width / Across;
            int lines = canvas.Height / Down;
            StringBuilder sb = new StringBuilder(lines * cols * 4 + lines * 32);
            int lastColor = -1;
            for (int line = 0; line < lines; line++)
            {
                if (paint.HasBackground) AppendBg(sb, paint.Background);
                lastColor = -1;
                for (int col = 0; col < cols; col++)
                {
                    float brightest = 0.0f;
                    for (int row = 0; row < Down; row++)
                    {
                        int baseAt = (line * Down + row) * canvas.Width + col * Across;
                        for (int side = 0; side < Across; side++)
                        {
                            float v = canvas.Pixels[baseAt + side];
                            if (v > brightest) brightest = v;
                        }
                    }
                    int pattern = 0;
                    float level = 0.0f;
                    for (int row = 0; row < Down; row++)
                    {
                        int baseAt = (line * Down + row) * canvas.Width + col * Across;
                        for (int side = 0; side < Across; side++)
                        {
                            float value = canvas.Pixels[baseAt + side];
                            if (value > LIT && value >= brightest * KEEP)
                            {
                                pattern |= 1 << (row * Across + side);
                                float lv = canvas.Levels[baseAt + side];
                                if (lv > level) level = lv;
                            }
                        }
                    }
                    if (pattern == 0) { sb.Append(' '); continue; }
                    int next = paint.Colour(brightest, level, style.Curve);
                    if (next != lastColor) { AppendFg(sb, next); lastColor = next; }
                    sb.Append(glyphs[pattern]);
                }
                sb.Append("\x1b[0m");
                if (line + 1 < lines) sb.Append("\r\n");
            }
            if (lines > 1) sb.Append("\x1b[").Append(lines - 1).Append('A');
            sb.Append('\r');
            return sb.ToString();
        }

        public static void AppendFg(StringBuilder sb, int rgb)
        {
            sb.Append("\x1b[38;2;").Append((rgb >> 16) & 255).Append(';').Append((rgb >> 8) & 255).Append(';').Append(rgb & 255).Append('m');
        }

        public static void AppendBg(StringBuilder sb, int rgb)
        {
            sb.Append("\x1b[48;2;").Append((rgb >> 16) & 255).Append(';').Append((rgb >> 8) & 255).Append(';').Append(rgb & 255).Append('m');
        }
    }

    // ---------------------------------------------------------------- ascii
    public enum Look { Static = 0, Line = 1 }

    public static class Ascii
    {
        public const float CURVE = 0.45f;
        public const float FLAT = 0.12f;
        public const float GENTLE = 0.45f;
        public const float STEEP = 1.7f;
        public const float TURN = 0.22f;
        public const float TURN_SPAN = 1.2f;
        public const float HOT = 0.6f;
        public const float RESTLESS = 0.6f;
        public const float DRIFT0 = 1.5f;
        public const float DRIFT1 = 8.5f;
        public const float GAPS = 0.5f;
        public const double FLICKER_HZ = 7.0;

        public enum Stroke { Top, Middle, Bottom, Upper, Lower, Rising, Falling, Upright, Crest, Dip }

        public static bool IsFlat(Stroke s)
        {
            return s == Stroke.Top || s == Stroke.Middle || s == Stroke.Bottom || s == Stroke.Upper || s == Stroke.Lower;
        }

        public static char Plain(Stroke s)
        {
            switch (s)
            {
                case Stroke.Top: return '"';
                case Stroke.Upper: return '\'';
                case Stroke.Middle: return '-';
                case Stroke.Lower: return '.';
                case Stroke.Bottom: return '_';
                case Stroke.Rising: return '/';
                case Stroke.Falling: return '\\';
                case Stroke.Upright: return '|';
                case Stroke.Crest: return '^';
                case Stroke.Dip: return 'v';
            }
            return '?';
        }

        static readonly string[] FAM_TOP = { "\"'\"^*#" };
        static readonly string[] FAM_UPPER = { "'`'\"*#" };
        static readonly string[] FAM_MIDDLE = { "--~=+#" };
        static readonly string[] FAM_LOWER = { ".,._:=" };
        static readonly string[] FAM_BOTTOM = { "__.,_=" };
        static readonly string[] FAM_RISING = { "//////" };
        static readonly string[] FAM_FALLING = { "\\\\\\\\\\\\" };
        static readonly string[] FAM_UPRIGHT = { "|:!|I#" };
        static readonly string[] FAM_CREST = { "^^A*#@" };
        static readonly string[] FAM_DIP = { "vvvVVV" };

        public static string Family(Stroke s)
        {
            switch (s)
            {
                case Stroke.Top: return FAM_TOP[0];
                case Stroke.Upper: return FAM_UPPER[0];
                case Stroke.Middle: return FAM_MIDDLE[0];
                case Stroke.Lower: return FAM_LOWER[0];
                case Stroke.Bottom: return FAM_BOTTOM[0];
                case Stroke.Rising: return FAM_RISING[0];
                case Stroke.Falling: return FAM_FALLING[0];
                case Stroke.Upright: return FAM_UPRIGHT[0];
                case Stroke.Crest: return FAM_CREST[0];
                case Stroke.Dip: return FAM_DIP[0];
            }
            return "------";
        }

        public struct StrokeAt { public long Line; public Stroke Kind; }

        public static void Trace(float left, float right, float top, float bottom, List<StrokeAt> outList)
        {
            outList.Clear();
            float climb = left - right;
            float span = Math.Abs(climb);
            float middle = (left + right) / 2.0f;
            float upper = Math.Min(left, right), lower = Math.Max(left, right);
            if (upper - top > TURN && span < TURN_SPAN)
            {
                long line = (long)Math.Floor(top);
                AddStroke(outList, line, Stroke.Crest);
                long upTo = (long)Math.Floor(upper);
                for (long l = line + 1; l <= upTo; l++) AddStroke(outList, l, Stroke.Upright);
                return;
            }
            if (bottom - lower > TURN && span < TURN_SPAN)
            {
                AddStroke(outList, (long)Math.Floor(bottom), Stroke.Dip);
                return;
            }
            long mid = (long)Math.Floor(middle);
            float within = middle - (float)Math.Floor(middle);
            if (span < FLAT)
            {
                Stroke st = within < 0.3f ? Stroke.Top : (within < 0.7f ? Stroke.Middle : Stroke.Bottom);
                AddStroke(outList, mid, st);
            }
            else if (span < GENTLE)
            {
                Stroke st;
                switch ((uint)(within * 5.0f))
                {
                    case 0: st = Stroke.Top; break;
                    case 1: st = Stroke.Upper; break;
                    case 2: st = Stroke.Middle; break;
                    case 3: st = Stroke.Lower; break;
                    default: st = Stroke.Bottom; break;
                }
                AddStroke(outList, mid, st);
            }
            else if (Math.Floor(lower) - Math.Floor(upper) >= 2.0f || span > STEEP)
            {
                long from = (long)Math.Floor(upper), to = (long)Math.Floor(lower);
                for (long l = from; l <= to; l++) AddStroke(outList, l, Stroke.Upright);
            }
            else
            {
                AddStroke(outList, mid, climb > 0.0f ? Stroke.Rising : Stroke.Falling);
            }
        }

        static void AddStroke(List<StrokeAt> list, long line, Stroke kind)
        {
            StrokeAt s; s.Line = line; s.Kind = kind; list.Add(s);
        }

        public static float Hash(uint a, uint b, uint c)
        {
            unchecked
            {
                uint n = a * 374761393u + b * 668265263u + c * 1442695041u;
                n = (n ^ (n >> 13)) * 1274126177u;
                n ^= n >> 16;
                return (float)(n / 4294967296.0);
            }
        }

        public static float Noise(double x)
        {
            double whole = Math.Floor(x);
            float t = (float)(x - whole);
            float ease = t * t * (3.0f - 2.0f * t);
            uint at = unchecked((uint)(long)whole);
            return Hash(at, 7u, 0u) * (1.0f - ease) + Hash(unchecked(at + 1u), 7u, 0u) * ease;
        }
    }

    public class AsciiGrid
    {
        int cols, lines;
        char[] glyphs;
        float[] brightness, levels;
        float[] top, left, right, low, high;
        List<Ascii.StrokeAt> strokes = new List<Ascii.StrokeAt>();
        const float Across = 2.0f, Down = 4.0f;

        public AsciiGrid(int colsIn, int linesIn)
        {
            cols = colsIn; lines = linesIn;
            glyphs = new char[cols * lines];
            brightness = new float[cols * lines];
            levels = new float[cols * lines];
            top = new float[cols]; left = new float[cols]; right = new float[cols];
            low = new float[cols]; high = new float[cols];
            for (int i = 0; i < glyphs.Length; i++) glyphs[i] = ' ';
        }

        static int FirstColumn(float x0, float across, int cols)
        {
            int first = (int)Math.Max(Math.Floor(x0 / across), 0.0);
            if (first > cols) first = cols;
            return first;
        }
        static int LastColumn(float x1, float across, int cols)
        {
            int last = (int)Math.Min(Math.Max(Math.Ceiling(x1 / across), 0.0), cols);
            return last;
        }

        public void Draw(DrawList list, Look look, double now)
        {
            for (int i = 0; i < glyphs.Length; i++) glyphs[i] = ' ';
            uint tick = unchecked((uint)(long)Math.Floor(now * Ascii.FLICKER_HZ));
            for (int ri = 0; ri < list.Rows.Count; ri++)
            {
                RowDraw row = list.Rows[ri];
                int spanCount = row.SpansEnd - row.SpansStart;
                if (spanCount > 0)
                {
                    float floor = list.Spans[row.SpansStart].Floor;
                    for (int c = 0; c < cols; c++) top[c] = float.PositiveInfinity;
                    for (int si = row.SpansStart; si < row.SpansEnd; si++)
                    {
                        EraseSpan span = list.Spans[si];
                        if (!(span.X1 > span.X0)) continue;
                        int first = FirstColumn(span.X0, Across, cols);
                        int last = LastColumn(span.X1, Across, cols);
                        for (int col = first; col < last; col++)
                        {
                            float from = Math.Max((float)col * Across, span.X0);
                            float to = Math.Min((float)(col + 1) * Across, span.X1);
                            float yFrom = span.Top0 + (from - span.X0) / (span.X1 - span.X0) * (span.Top1 - span.Top0);
                            float yTo = span.Top0 + (to - span.X0) / (span.X1 - span.X0) * (span.Top1 - span.Top0);
                            float mn = Math.Min(yFrom, yTo);
                            if (mn < top[col]) top[col] = mn;
                        }
                    }
                    for (int col = 0; col < cols; col++)
                    {
                        if (top[col] < floor) Clear(col, top[col] / Down, floor / Down);
                    }
                }
                int segCount = row.SegmentsEnd - row.SegmentsStart;
                if (segCount == 0) continue;
                float alpha = list.Segments[row.SegmentsStart].Alpha;
                for (int c = 0; c < cols; c++) { low[c] = float.PositiveInfinity; high[c] = float.NegativeInfinity; left[c] = 0.0f; right[c] = 0.0f; }
                for (int si = row.SegmentsStart; si < row.SegmentsEnd; si++)
                {
                    StrokeSegment seg = list.Segments[si];
                    if (!(seg.X2 > seg.X1)) continue;
                    float slope = (seg.Y2 - seg.Y1) / (seg.X2 - seg.X1);
                    int first = FirstColumn(seg.X1, Across, cols);
                    int last = LastColumn(seg.X2, Across, cols);
                    for (int col = first; col < last; col++)
                    {
                        float from = Math.Max((float)col * Across, seg.X1);
                        float to = Math.Min((float)(col + 1) * Across, seg.X2);
                        float a = seg.Y1 + (from - seg.X1) * slope;
                        float b = seg.Y1 + (to - seg.X1) * slope;
                        if (low[col] > high[col]) left[col] = a;
                        right[col] = b;
                        float mn = Math.Min(a, b), mx = Math.Max(a, b);
                        if (mn < low[col]) low[col] = mn;
                        if (mx > high[col]) high[col] = mx;
                    }
                }
                uint id = unchecked((uint)row.Id);
                float pace = Ascii.DRIFT0 + (Ascii.DRIFT1 - Ascii.DRIFT0) * Ascii.RESTLESS * (0.6f + 0.8f * Ascii.Hash(id, 5u, 0u));
                double driftD = Math.Floor(now * (double)pace * ((id & 1u) == 1u ? 1.0 : -1.0));
                long drift = (long)driftD;
                for (int col = 0; col < cols; col++)
                {
                    float lo = low[col], hi = high[col];
                    if (!(lo <= hi)) continue;
                    float topv = lo / Down, bottomv = hi / Down;
                    float leftv = left[col] / Down, rightv = right[col] / Down;
                    int fromLine = (int)Math.Max(Math.Floor(topv), 0.0);
                    int toLine = Math.Min((int)Math.Max(Math.Floor(bottomv), 0.0), Math.Max(lines - 1, 0));
                    for (int line = fromLine; line <= toLine; line++) glyphs[line * cols + col] = ' ';
                    Ascii.Trace(leftv, rightv, topv, bottomv, strokes);
                    float heat = Math.Min(LevelAt(row, topv) / Ascii.HOT, 1.0f);
                    uint along = unchecked((uint)((long)col + drift));
                    bool gap = look == Look.Static && Ascii.Noise((double)along * 0.42 + (double)(id % 4096u) * 17.3) < Ascii.GAPS * (1.0f - heat * 3.0f) * Ascii.RESTLESS + 0.04f;
                    for (int si = 0; si < strokes.Count; si++)
                    {
                        long line = strokes[si].Line;
                        Ascii.Stroke st = strokes[si].Kind;
                        float y;
                        if (st == Ascii.Stroke.Upright) y = (float)line + 0.5f;
                        else if (st == Ascii.Stroke.Crest) y = topv;
                        else if (st == Ascii.Stroke.Dip) y = bottomv;
                        else y = (leftv + rightv) / 2.0f;
                        if (look == Look.Static)
                        {
                            if (gap && Ascii.IsFlat(st)) continue;
                            uint turn = Ascii.Hash(along, id, tick) < 0.25f * Ascii.RESTLESS ? tick : 0u;
                            float flick = Ascii.Hash(along, unchecked((uint)line), unchecked(id + turn));
                            string family = Ascii.Family(st);
                            int pick = (int)((heat * 0.75f + flick * (0.15f + 0.55f * Ascii.RESTLESS)) * family.Length);
                            if (pick > family.Length - 1) pick = family.Length - 1;
                            char glyph = family[pick];
                            Put(col, line, glyph, alpha * (0.75f + 0.25f * flick), LevelAt(row, y));
                        }
                        else
                        {
                            Put(col, line, Ascii.Plain(st), alpha, LevelAt(row, y));
                        }
                    }
                }
            }
        }

        static float LevelAt(RowDraw row, float y)
        {
            if (row.Rise > 0.0f)
            {
                double v = ((double)row.Baseline - y * 4.0) / row.Rise;
                return (float)RidgeMath.Clamp(v, 0.0, 1.0);
            }
            return 0.0f;
        }

        void Clear(int column, float from, float to)
        {
            if (from < 0.0f) from = 0.0f;
            if (to > lines) to = (float)lines;
            if (!(to > from)) return;
            int first = (int)Math.Floor(from);
            int last = (int)Math.Ceiling(to);
            for (int line = first; line < last; line++)
            {
                if (Math.Min(to, (float)line + 1.0f) - Math.Max(from, (float)line) >= 0.5f)
                    glyphs[line * cols + column] = ' ';
            }
        }

        void Put(int column, long line, char glyph, float bright, float level)
        {
            if (line < 0 || line >= lines) return;
            int at = (int)line * cols + column;
            glyphs[at] = glyph;
            brightness[at] = bright;
            levels[at] = level;
        }

        public string Encode(Paint paint)
        {
            StringBuilder sb = new StringBuilder(lines * cols * 2 + lines * 32);
            int lastColor = -1;
            for (int line = 0; line < lines; line++)
            {
                if (paint.HasBackground) Cells.AppendBg(sb, paint.Background);
                lastColor = -1;
                for (int col = 0; col < cols; col++)
                {
                    int at = line * cols + col;
                    char glyph = glyphs[at];
                    if (glyph != ' ')
                    {
                        int next = paint.Colour(brightness[at], levels[at], Ascii.CURVE);
                        if (next != lastColor) { Cells.AppendFg(sb, next); lastColor = next; }
                    }
                    sb.Append(glyph);
                }
                sb.Append("\x1b[0m");
                if (line + 1 < lines) sb.Append("\r\n");
            }
            if (lines > 1) sb.Append("\x1b[").Append(lines - 1).Append('A');
            sb.Append('\r');
            return sb.ToString();
        }
    }

    // --------------------------------------------------------------- session
    public class Session
    {
        int cols, rows, lines, width, height;
        string mode;
        bool cautiousOctants;
        Ridge ridge;
        RidgeTarget target;
        Canvas canvas;
        AsciiGrid grid;
        GeometryBuilder builder = new GeometryBuilder();
        DrawList list = new DrawList();
        SpectrumReader reader;
        CellStyle octantStyle, brailleStyle;

        public int Cols { get { return cols; } }
        public int Lines { get { return lines; } }
        public int CanvasWidth { get { return width; } }
        public int CanvasHeight { get { return height; } }
        public Ridge RidgeState { get { return ridge; } }
        public int RowCount { get { return ridge.RowCount; } }

        public Session(int colsIn, int rowsIn, int linesIn, bool full, string modeIn, double pitch,
            double asciiPitch, double heightPct, double fade, double curve, bool rising, bool settle,
            bool cautiousOctantsIn, ulong seed)
        {
            cols = colsIn; rows = rowsIn; mode = modeIn; cautiousOctants = cautiousOctantsIn;
            int l = full ? rowsIn : (linesIn > 0 ? linesIn : Math.Max(rowsIn - 1, 0));
            lines = Math.Max(2, Math.Min(l, Math.Max(rowsIn, 2)));
            width = Math.Max(colsIn * 2, 2);
            height = Math.Max(lines * 4, 2);

            RidgeParams p = new RidgeParams();
            p.RidgeHeight = heightPct / 100.0;
            p.RidgePeak = 0.5;
            p.RidgeDepthScale = 0.34;
            p.RidgeBottom = 0.0;
            p.RidgeEmerge = double.PositiveInfinity;
            p.RidgeRising = rising;
            p.RidgeBackAlpha = p.RidgeAlpha * (1.0 - fade / 100.0);
            p.RidgeFadeCurve = curve;
            double dotPitch = (mode == "static" || mode == "line") ? asciiPitch : pitch;
            double stack = height * p.RidgeHeight;
            int rr = (int)Math.Round(stack / dotPitch);
            int rowsWanted = Math.Max(4, Math.Min(rr + 1, p.RidgeRows));
            p.RidgeRows = rowsWanted;
            p.RidgeRowMs = 2500.0 / (rowsWanted - 1);
            ridge = new Ridge(p, seed);
            ridge.KeepMoving = !settle;

            target.PixelWidth = width; target.PixelHeight = height; target.Scale = 1.0;
            canvas = new Canvas(width, height);
            grid = new AsciiGrid(cols, lines);
            reader = Engine.Live.Reader();
            octantStyle = cautiousOctants ? Cells.CautiousOctants() : Cells.Octants();
            brailleStyle = Cells.Braille();
        }

        public void SetRising(bool value) { ridge.Params.RidgeRising = value; }
        public void SetKeepMoving(bool value) { ridge.KeepMoving = value; }
        public void SetFade(double fade, double curve)
        {
            ridge.Params.RidgeBackAlpha = ridge.Params.RidgeAlpha * (1.0 - fade / 100.0);
            ridge.Params.RidgeFadeCurve = curve;
        }

        public double LeadFor(double fps, double paintPeriod)
        {
            return RidgeMath.SyncLead(ridge.Params, paintPeriod, paintPeriod, 1.0 / (double)Bands.FRAME_RATE);
        }

        public string PaintFrame(double now, double fps, int[] stops, int backdrop, bool hasBackground, int background, double fullAlpha)
        {
            double period = 1.0 / fps;
            ridge.LeadSec = RidgeMath.SyncLead(ridge.Params, period, period, 1.0 / (double)Bands.FRAME_RATE);
            ridge.Advance(now, reader, target.Height());
            RidgeFrame frame = ridge.Frame(now);
            builder.Build(frame, target, list);

            Paint paint = new Paint();
            paint.Gradient = new Gradient(stops);
            paint.TopLevel = 0.6f;
            paint.Full = (float)fullAlpha;
            paint.Backdrop = backdrop;
            paint.HasBackground = hasBackground;
            paint.Background = background;

            if (mode == "static" || mode == "line")
            {
                grid.Draw(list, mode == "static" ? Look.Static : Look.Line, now);
                return grid.Encode(paint);
            }
            canvas.Draw(list, 0.5f);
            CellStyle style = mode == "octant" ? octantStyle : brailleStyle;
            return Cells.Encode(canvas, style, paint);
        }
    }

    // ------------------------------------------------------------- capture
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr format, IntPtr audioSessionGuid);
        [PreserveSig] int GetBufferSize(out uint numBufferFrames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint numPaddingFrames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
        [PreserveSig] int GetMixFormat(out IntPtr deviceFormat);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr eventHandle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint numFrames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint numFrames);
        [PreserveSig] int GetNextPacketSize(out uint numFrames);
    }

    // -------------------------------------------------------------- engine
    public static class Engine
    {
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        public static LiveSpectrum Live = new LiveSpectrum();
        static Analyser analyser = new Analyser(Live);
        static volatile bool stopping = false;
        static Thread worker;
        static IAudioClient audioClient;
        static IAudioCaptureClient captureClient;
        static IMMDevice device;
        static IMMDeviceEnumerator enumerator;

        public static double Now() { return clock.Elapsed.TotalSeconds; }

        public static CaptureStats GetStats() { return Live.Stats; }

        public static string StartCapture(bool testTone)
        {
            StopCapture();
            Live = new LiveSpectrum();
            analyser = new Analyser(Live);
            Live.OutputDelay = 0.0;
            stopping = false;
            WasapiNonZero = 0; WasapiPackets = 0; WasapiSilentPackets = 0; WasapiLastFlags = 0;
            if (testTone)
            {
                worker = new Thread(TestToneLoop);
                worker.IsBackground = true;
                worker.Start();
                return null;
            }
            string error = InitWasapi();
            if (error != null) return error;
            worker = new Thread(WasapiLoop);
            worker.IsBackground = true;
            worker.Start();
            return null;
        }

        public static void StopCapture()
        {
            stopping = true;
            Thread t = worker;
            worker = null;
            if (t != null)
            {
                try { t.Join(2000); } catch (Exception) { }
            }
            if (audioClient != null)
            {
                try { audioClient.Stop(); } catch (Exception) { }
            }
            if (captureClient != null) { Marshal.ReleaseComObject(captureClient); captureClient = null; }
            if (audioClient != null) { Marshal.ReleaseComObject(audioClient); audioClient = null; }
            if (device != null) { Marshal.ReleaseComObject(device); device = null; }
            if (enumerator != null) { Marshal.ReleaseComObject(enumerator); enumerator = null; }
        }

        static string Hr(int hr) { return "0x" + ((uint)hr).ToString("X8"); }

        static string InitWasapi()
        {
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                int hr = enumerator.GetDefaultAudioEndpoint(0, 0, out device);
                if (hr < 0 || device == null) return "no default audio output (" + Hr(hr) + ")";
                Guid iidClient = typeof(IAudioClient).GUID;
                object clientObj;
                hr = device.Activate(ref iidClient, 23, IntPtr.Zero, out clientObj);
                if (hr < 0 || clientObj == null) return "cannot activate the audio output (" + Hr(hr) + ")";
                audioClient = (IAudioClient)clientObj;
                IntPtr fmt;
                hr = audioClient.GetMixFormat(out fmt);
                if (hr < 0 || fmt == IntPtr.Zero) return "cannot read the output format (" + Hr(hr) + ")";
                wasapiFormat = fmt;
                wasapiTag = Marshal.ReadInt16(fmt, 0) & 0xFFFF;
                wasapiChannels = Marshal.ReadInt16(fmt, 2) & 0xFFFF;
                wasapiRate = Marshal.ReadInt32(fmt, 4);
                wasapiBlockAlign = Marshal.ReadInt16(fmt, 12) & 0xFFFF;
                wasapiBits = Marshal.ReadInt16(fmt, 14) & 0xFFFF;
                if (wasapiTag == 0xFFFE) wasapiTag = Marshal.ReadInt16(fmt, 24) & 0xFFFF;
                WasapiTagSeen = wasapiTag; WasapiChannelsSeen = wasapiChannels; WasapiBitsSeen = wasapiBits; WasapiRateSeen = wasapiRate;
                hr = audioClient.Initialize(0, 0x00020000u, 2000000, 0, fmt, IntPtr.Zero);
                if (hr < 0) { Marshal.FreeCoTaskMem(fmt); return "cannot open loopback capture (" + Hr(hr) + ")"; }
                Marshal.FreeCoTaskMem(fmt);
                wasapiFormat = IntPtr.Zero;
                Guid iidCapture = typeof(IAudioCaptureClient).GUID;
                object ccObj;
                hr = audioClient.GetService(ref iidCapture, out ccObj);
                if (hr < 0 || ccObj == null) return "cannot get the capture service (" + Hr(hr) + ")";
                captureClient = (IAudioCaptureClient)ccObj;
                hr = audioClient.Start();
                if (hr < 0) return "cannot start capture (" + Hr(hr) + ")";
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        static IntPtr wasapiFormat;
        static int wasapiTag, wasapiChannels, wasapiRate, wasapiBlockAlign, wasapiBits;
        public static int WasapiTagSeen, WasapiChannelsSeen, WasapiBitsSeen, WasapiRateSeen;
        public static uint WasapiLastFlags;
        public static long WasapiNonZero;
        public static long WasapiPackets, WasapiSilentPackets;

        static void WasapiLoop()
        {
            float[] left = new float[0], right = new float[0], fbuf = new float[0];
            double[] dbuf = new double[0];
            short[] sbuf = new short[0];
            int[] ibuf = new int[0];
            byte[] bbuf = new byte[0];
            while (!stopping)
            {
                uint packet = 0;
                int guard = 0;
                while (guard++ < 64)
                {
                    if (stopping) break;
                    int hr;
                    try { hr = captureClient.GetNextPacketSize(out packet); }
                    catch (Exception) { return; }
                    if (hr < 0 || packet == 0) break;
                    IntPtr data; uint frames, flags; ulong dpos, qpos;
                    hr = captureClient.GetBuffer(out data, out frames, out flags, out dpos, out qpos);
                    if (hr < 0) break;
                    int n = (int)frames;
                    if (left.Length < n) { left = new float[n]; right = new float[n]; }
                    WasapiLastFlags = flags;
                    WasapiPackets++;
                    bool silent = (flags & 2u) != 0u || data == IntPtr.Zero;
                    if (silent) WasapiSilentPackets++;
                    int ch = Math.Max(wasapiChannels, 1);
                    if (silent)
                    {
                        Array.Clear(left, 0, n); Array.Clear(right, 0, n);
                    }
                    else if (wasapiTag == 3 && wasapiBits == 32)
                    {
                        int need = n * ch;
                        if (fbuf.Length < need) fbuf = new float[need];
                        Marshal.Copy(data, fbuf, 0, need);
                        for (int i = 0; i < n; i++)
                        {
                            left[i] = fbuf[i * ch];
                            right[i] = ch > 1 ? fbuf[i * ch + 1] : fbuf[i * ch];
                        }
                    }
                    else if (wasapiTag == 3 && wasapiBits == 64)
                    {
                        int need = n * ch;
                        if (dbuf.Length < need) dbuf = new double[need];
                        Marshal.Copy(data, dbuf, 0, need);
                        for (int i = 0; i < n; i++)
                        {
                            left[i] = (float)dbuf[i * ch];
                            right[i] = ch > 1 ? (float)dbuf[i * ch + 1] : (float)dbuf[i * ch];
                        }
                    }
                    else if (wasapiTag == 1 && wasapiBits == 16)
                    {
                        int need = n * ch;
                        if (sbuf.Length < need) sbuf = new short[need];
                        Marshal.Copy(data, sbuf, 0, need);
                        for (int i = 0; i < n; i++)
                        {
                            left[i] = sbuf[i * ch] / 32768.0f;
                            right[i] = (ch > 1 ? sbuf[i * ch + 1] : sbuf[i * ch]) / 32768.0f;
                        }
                    }
                    else if (wasapiTag == 1 && wasapiBits == 32)
                    {
                        int need = n * ch;
                        if (ibuf.Length < need) ibuf = new int[need];
                        Marshal.Copy(data, ibuf, 0, need);
                        for (int i = 0; i < n; i++)
                        {
                            left[i] = (float)(ibuf[i * ch] / 2147483648.0);
                            right[i] = (float)((ch > 1 ? ibuf[i * ch + 1] : ibuf[i * ch]) / 2147483648.0);
                        }
                    }
                    else if (wasapiTag == 1 && wasapiBits == 24)
                    {
                        int bytesPerFrame = ch * 3;
                        int need = n * bytesPerFrame;
                        if (bbuf.Length < need) bbuf = new byte[need];
                        Marshal.Copy(data, bbuf, 0, need);
                        for (int i = 0; i < n; i++)
                        {
                            int o = i * bytesPerFrame;
                            int v0 = bbuf[o] | (bbuf[o + 1] << 8) | ((sbyte)bbuf[o + 2] << 16);
                            left[i] = v0 / 8388608.0f;
                            if (ch > 1) { int o1 = o + 3; int v1 = bbuf[o1] | (bbuf[o1 + 1] << 8) | ((sbyte)bbuf[o1 + 2] << 16); right[i] = v1 / 8388608.0f; }
                            else right[i] = left[i];
                        }
                    }
                    else
                    {
                        Array.Clear(left, 0, n); Array.Clear(right, 0, n);
                    }
                    captureClient.ReleaseBuffer(frames);
                    if (n > 0)
                    {
                        for (int z = 0; z < n; z++) { if (left[z] != 0.0f || right[z] != 0.0f) { WasapiNonZero++; break; } }
                        double now = Now();
                        double duration = n / (double)wasapiRate;
                        double start = now - duration;
                        analyser.Process(left, right, n, wasapiRate, start);
                    }
                }
                Thread.Sleep(2);
            }
        }

        // The silent synthetic stereo signal: kick twice a second, off-beat noise tick and a slow sine sweep.
        class ToneGenerator
        {
            double sweepLeft, sweepRight;
            ulong noiseState = 0x9E3779B97F4A7C15UL;
            float lastNoise;

            public float Noise()
            {
                unchecked
                {
                    noiseState ^= noiseState << 13;
                    noiseState ^= noiseState >> 7;
                    noiseState ^= noiseState << 17;
                    return (float)(noiseState >> 40) / (float)(1u << 23) - 1.0f;
                }
            }

            public void Sample(double t, out float l, out float r)
            {
                const double TAU = 2.0 * Math.PI;
                double beat = t - Math.Floor(t / 0.5) * 0.5;
                double kick = 0.6 * Math.Exp(-beat * 18.0) * Math.Sin(TAU * (50.0 * beat + 90.0 / 40.0 * (1.0 - Math.Exp(-beat * 40.0))));
                double off = (t + 0.25) - Math.Floor((t + 0.25) / 0.5) * 0.5;
                float noise = Noise();
                double tick = (double)(noise - lastNoise) * 0.12 * Math.Exp(-off * 90.0);
                lastNoise = noise;
                double sweep = 0.5 + 0.5 * Math.Sin(TAU * t / 8.0);
                sweepLeft += TAU * 200.0 * Math.Pow(2.0, 4.0 * sweep) / 48000.0;
                sweepRight += TAU * 200.0 * Math.Pow(2.0, 4.0 * (1.0 - sweep)) / 48000.0;
                l = (float)(kick + tick + 0.1 * Math.Sin(sweepLeft));
                r = (float)(kick + tick + 0.1 * Math.Sin(sweepRight));
            }
        }

        static void TestToneLoop()
        {
            ToneGenerator g = new ToneGenerator();
            double start = Now();
            ulong produced = 0;
            float[] l = new float[4800], r = new float[4800];
            while (!stopping)
            {
                double now = Now();
                ulong due = (ulong)((now - start) * 48000.0);
                ulong count = due > produced ? due - produced : 0;
                if (count > 4800) count = 4800;
                if (count > 0)
                {
                    for (int i = 0; i < (int)count; i++)
                    {
                        double t = (produced + (ulong)i) / 48000.0;
                        float lv, rv;
                        g.Sample(t, out lv, out rv);
                        l[i] = lv; r[i] = rv;
                    }
                    analyser.Process(l, r, (int)count, 48000.0, start + produced / 48000.0);
                    produced += count;
                }
                Thread.Sleep(4);
            }
        }

        [DllImport("kernel32.dll")]
        static extern IntPtr GetStdHandle(int nStdHandle);
        [DllImport("kernel32.dll")]
        static extern bool GetConsoleMode(IntPtr handle, out uint mode);
        [DllImport("kernel32.dll")]
        static extern bool SetConsoleMode(IntPtr handle, uint mode);

        public static void EnableVirtualTerminal()
        {
            IntPtr h = GetStdHandle(-11);
            uint mode;
            if (GetConsoleMode(h, out mode)) SetConsoleMode(h, mode | 0x0004u);
        }
    }
}
