using System;

namespace Elektronika55
{
    // Plays a melody written as a note table, in the sound of a cheap digital watch: short square pulses (up to 8 voices at once)
    // through a bit-crusher, a band-pass, a small distortion and an EQ. The sound is made sample by sample when the alarm rings;
    // nothing is stored on disk. Everything is plain arithmetic, no Unity calls, so it is safe to run in small slices.
    internal sealed class MelodySynth
    {
        private const int SR = 22050;
        private const int Voices = 8;
        private const double Duty = 0.386026;
        private const double Rate = 9799.716;                  // sample rate of the bit-crusher
        private const double Shape = 0.483652, BpfF = 987.581, BpfQ = 1.08002, Gain = 11.55177, Bias = 0.0371207;
        private const double CabLp = 5244.49, PeqG = 0.111327, ShelfG = -2.7266;
        private const int Bits = 5;

        private sealed class Bq
        {
            private double b0, b1, b2, a1, a2, z1, z2;
            public Bq(double nb0, double nb1, double nb2, double a0, double na1, double na2)
            {
                b0 = nb0 / a0; b1 = nb1 / a0; b2 = nb2 / a0; a1 = na1 / a0; a2 = na2 / a0;
            }
            public double P(double x)
            {
                double y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
        }

        private static Bq Lpf(double f, double q)
        {
            double w = 2.0 * Math.PI * f / SR, al = Math.Sin(w) / (2.0 * q), c = Math.Cos(w);
            return new Bq((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al);
        }
        private static Bq Hpf(double f, double q)
        {
            double w = 2.0 * Math.PI * f / SR, al = Math.Sin(w) / (2.0 * q), c = Math.Cos(w);
            return new Bq((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al);
        }
        private static Bq Bpf(double f, double q)
        {
            double w = 2.0 * Math.PI * f / SR, al = Math.Sin(w) / (2.0 * q), c = Math.Cos(w);
            return new Bq(al, 0, -al, 1 + al, -2 * c, 1 - al);
        }
        private static Bq Peq(double f, double g, double q)
        {
            double A = Math.Pow(10.0, g / 40.0), w = 2.0 * Math.PI * f / SR, al = Math.Sin(w) / (2.0 * q), c = Math.Cos(w);
            return new Bq(1 + al * A, -2 * c, 1 - al * A, 1 + al / A, -2 * c, 1 - al / A);
        }
        private static Bq HShelf(double f, double g, double q)
        {
            double A = Math.Pow(10.0, g / 40.0), w = 2.0 * Math.PI * f / SR, al = Math.Sin(w) / (2.0 * q), c = Math.Cos(w), s = 2.0 * Math.Sqrt(A) * al;
            return new Bq(A * ((A + 1) + (A - 1) * c + s), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - s),
                          (A + 1) - (A - 1) * c + s, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - s);
        }

        // note table: 4 numbers per note = start (ms), end (ms), pitch + 256 * velocity, 1 when the note is cut short by a later one
        private readonly int[] notes;
        private readonly int count;
        private readonly int[] startSample;
        private readonly bool loop;
        private readonly int loopLen;
        private readonly double pk, bpPeak, outGain;

        private int next, pos;
        private readonly bool[] on = new bool[Voices];
        private readonly double[] ph = new double[Voices], inc = new double[Voices], amp = new double[Voices], decay = new double[Voices], vel = new double[Voices];
        private readonly int[] k = new int[Voices], sustain = new int[Voices];

        private double lpB0, lpA1, lpX1, lpY1;
        private double acc, held;
        private readonly double mu, logMu, qLevels, gTotal, tanhBias;
        private readonly Bq bp1, bp2, hp, lp, peq, shelf;

        public int Length { get { return loopLen; } }
        public bool Loops { get { return loop; } }

        public MelodySynth(int[] table, bool loops, int lengthSamples, double crushPeak, double bandPeak, double outputGain)
        {
            notes = table; count = table.Length / 4; loop = loops; loopLen = lengthSamples;
            pk = crushPeak; bpPeak = bandPeak; outGain = outputGain;
            startSample = new int[count];
            for (int i = 0; i < count; i++) startSample[i] = (int)(table[i * 4] * (double)SR / 1000.0);
            double fc = 0.75 * Rate / 2.0, K = Math.Tan(Math.PI * fc / SR);
            lpB0 = K / (1.0 + K); lpA1 = (K - 1.0) / (1.0 + K);
            mu = 1.0 + Shape * 60.0; logMu = Math.Log(1.0 + mu); qLevels = Math.Pow(2.0, Bits - 1);
            gTotal = 1.0 + Gain; tanhBias = Math.Tanh(Bias);
            bp1 = Bpf(BpfF, BpfQ); bp2 = Bpf(BpfF, BpfQ);
            hp = Hpf(100.0, 0.70710678); lp = Lpf(Math.Min(CabLp, SR / 2.0 * 0.95), 0.70710678);
            peq = Peq(700.0, PeqG, 0.7); shelf = HShelf(2780.0, ShelfG, 0.71);
        }

        // the next sample
        private double Next()
        {
            if (loop && pos >= loopLen) { pos = 0; next = 0; }
            while (next < count && startSample[next] <= pos)
            {
                int i = next; next++;
                int slot = 0;
                for (int j = 0; j < Voices; j++) if (!on[j]) { slot = j; break; }
                double rel = notes[i * 4 + 3] != 0 ? 0.01 : 0.02;
                double te = (notes[i * 4 + 1] - startSample[i] * 1000.0 / SR) / 1000.0;
                int pitch = notes[i * 4 + 2] & 255;
                int v = notes[i * 4 + 2] >> 8;
                on[slot] = true; ph[slot] = 0.0;
                inc[slot] = 440.0 * Math.Pow(2.0, (pitch + 12 - 69) / 12.0) / SR;
                k[slot] = 0; sustain[slot] = (int)(te * SR); amp[slot] = 1.0;
                decay[slot] = Math.Pow(10.0, -3.0 / (rel * SR)); vel[slot] = v / 127.0;
            }
            double y = 0.0;
            for (int j = 0; j < Voices; j++)
            {
                if (!on[j]) continue;
                int kk = k[j];
                if (kk >= sustain[j])
                {
                    amp[j] *= decay[j];
                    if (amp[j] < 1e-4) { on[j] = false; continue; }
                }
                double a = amp[j];
                if (kk < 12) a *= kk / 11.0;
                y += (ph[j] < Duty ? 1.0 : -1.0) * a * vel[j];
                ph[j] += inc[j];
                if (ph[j] >= 1.0) ph[j] -= 1.0;
                k[j] = kk + 1;
            }
            y *= 0.24;
            pos++;

            // bit-crusher: soft low-pass, hold at Rate, then a mu-law quantiser
            double lpOut = lpB0 * y + lpB0 * lpX1 - lpA1 * lpY1;
            lpX1 = y; lpY1 = lpOut;
            acc += Rate / SR;
            if (acc >= 1.0)
            {
                acc -= 1.0;
                double u = lpOut / pk;
                if (u > 1.0) u = 1.0; else if (u < -1.0) u = -1.0;
                double c = Math.Log(1.0 + mu * Math.Abs(u)) / logMu;
                if (u < 0) c = -c;
                double q = Math.Round(c * qLevels) / qLevels;
                double e = (Math.Exp(Math.Abs(q) * logMu) - 1.0) / mu;
                held = (q < 0 ? -e : e) * pk;
            }
            // band-pass x2, small distortion, speaker EQ
            double x = bp2.P(bp1.P(held));
            double z = Math.Tanh(gTotal * (x / bpPeak * 0.5) + Bias) - tanhBias;
            z = shelf.P(peq.P(lp.P(hp.P(z))));
            return z * outGain;
        }

        public void Fill(float[] dst, int offset, int n)
        {
            for (int i = 0; i < n; i++) dst[offset + i] = (float)Next();
        }

        public void Skip(int n)
        {
            for (int i = 0; i < n; i++) Next();
        }
    }
}
