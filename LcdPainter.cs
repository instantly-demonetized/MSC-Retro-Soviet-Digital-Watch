using System;
using UnityEngine;

namespace Elektronika55
{
    // Draws the liquid-crystal digits into the small SCREEN picture (the grey glass only).
    // The dial print (face) is a separate, never-changing picture.
    //
    // v0.4 speed-up: every segment / sign is drawn ONCE when the mod starts into a little "stamp"
    // (a tiny grey-level picture). Showing a digit later only copies the stamps of its lit segments,
    // so a redraw costs a few thousand simple operations instead of millions.
    //
    // All layout numbers are "design" numbers measured on the first 1262 x 1150 dial picture.
    // Tx/Ty/Sz turn them into pixels of the screen picture (cut out of the 1024 x 933 face picture,
    // optionally at half size = screenScale 0.5).
    // y is measured from the TOP of the picture; the picture is stored upside down in memory, Stamp() handles that.
    internal class LcdPainter
    {
        // design -> face-picture pixels
        private const float S = 0.8114f;
        private const float OX = -2.4f;

        // the part of the face picture (1024 x 933) that is cut out as the screen
        public const int GlassX0 = 150, GlassY0 = 352, GlassW = 734, GlassH = 316;

        // big digits H1 H2 : M1 M2 (design numbers)
        private static readonly int[] BigX = { 238, 374, 553, 712 };
        private const int BigTop = 626, BigW = 88, BigH = 172, BigT = 22;
        private const float BigShear = 0.07f;

        // small digits
        private static readonly int[] SecX = { 861, 965 };
        private const int SecTop = 668, SecW = 62, SecH = 126, SecT = 16;

        // colon dots (centres) and size
        private const int ColonX1 = 514, ColonY1 = 680, ColonX2 = 508, ColonY2 = 756, ColonSize = 13;

        // weekday underline: centres x = 288 + 80.5 * i  (Mon..Sun)
        private const float DayX0 = 288f, DayStep = 80.5f;
        private const int DayY = 585, DayW = 44, DayH = 5;

        // date digits, top right
        private static readonly int[] DateX = { 867, 974 };
        private const int DateTop = 458, DateW = 60, DateH = 105, DateT = 15;

        // pointer triangles under the printed icons: bell, runner, T
        private static readonly int[] PointerX = { 536, 665, 794 };
        private const int PointerTop = 452;


        private const float Gap = 3f;

        private static readonly int[] DigitMask = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
        public const int Dash = 0x40;
        public const int Blank = 0;

        // a ready-drawn piece: coverage 0..255 for every pixel of its box (X0/Y0 = where the box starts)
        private class Stampable
        {
            public int X0, Y0, W, H;
            public byte[] Cov;
        }

        private readonly float Q;          // size of the screen picture compared with the glass cut-out (1 or 0.5)
        private readonly int W, H;
        private readonly Color32[] basePix;
        private readonly Color32[] work;
        private const int InkR = 24, InkG = 28, InkB = 26;
        private const float Opacity = 0.93f;

        // flicker effects: ink strength (1 = normal, lower = the digits go pale against the glass) and glitched digits (0 = off)
        private int fadeI = 256;
        public float Fade { set { fadeI = value >= 1f ? 256 : (value <= 0f ? 0 : (int)(value * 256f)); } }
        private int glitch, gstate;
        private int glitchPct = 45;
        public int Glitch { set { glitch = value; gstate = value * 7919 + 13; } }
        public int GlitchPercent { set { glitchPct = value; } }
        private bool lit;
        private Color32[] litPix;
        // backlight on: the glass edges get a slight green tint (made once, on first use)
        public bool Lit { set { lit = value; } }
        private int Rnd() { gstate = unchecked(gstate * 1103515245 + 12345); return (gstate >> 16) & 0x7fff; }

        private Stampable[] bigSeg, smallSeg, dateSeg;     // 7 segments each (a b c d e f g)
        private Stampable colon, bell;
        private Stampable[] weekday = new Stampable[7];
        private Stampable[] pointer = new Stampable[3];

        public int Width { get { return W; } }
        public int Height { get { return H; } }
        public Color32[] Work { get { return work; } }

        // face = pixels of the whole face picture
        public LcdPainter(Color32[] face, int faceW, int faceH, bool flatGlass, float screenScale)
        {
            Q = screenScale < 0.75f ? 0.5f : 1f;

            // cut the glass out of the face picture (full size first)
            int w0 = GlassW, h0 = GlassH;
            Color32[] full = new Color32[w0 * h0];
            for (int y = 0; y < h0; y++)
            {
                int fy = GlassY0 + y;
                int srcRow = (faceH - 1 - fy) * faceW;
                int dstRow = (h0 - 1 - y) * w0;
                for (int x = 0; x < w0; x++)
                {
                    int fx = GlassX0 + x;
                    Color32 c = new Color32(0, 0, 0, 255);
                    if (fx >= 0 && fx < faceW && fy >= 0 && fy < faceH) { c = face[srcRow + fx]; c.a = 255; }
                    full[dstRow + x] = c;
                }
            }
            if (flatGlass) FlattenGlass(full, w0, h0);

            if (Q < 1f)
            {
                // half size: average every 2 x 2 block
                W = w0 / 2; H = h0 / 2;
                basePix = new Color32[W * H];
                for (int y = 0; y < H; y++)
                {
                    for (int x = 0; x < W; x++)
                    {
                        Color32 a = full[(2 * y) * w0 + 2 * x], b = full[(2 * y) * w0 + 2 * x + 1];
                        Color32 c = full[(2 * y + 1) * w0 + 2 * x], d = full[(2 * y + 1) * w0 + 2 * x + 1];
                        basePix[y * W + x] = new Color32(
                            (byte)((a.r + b.r + c.r + d.r + 2) / 4),
                            (byte)((a.g + b.g + c.g + d.g + 2) / 4),
                            (byte)((a.b + b.b + c.b + d.b + 2) / 4), 255);
                    }
                }
            }
            else
            {
                W = w0; H = h0;
                basePix = full;
            }
            work = new Color32[basePix.Length];
            Array.Copy(basePix, work, basePix.Length);

            BuildStamps();
        }

        // The photo of the glass is blotchy; that grain is what shimmers. Replace the glass by one flat colour
        // (soft edge towards the black frame) and keep only the printed weekday letters from the photo.
        // (works on the full-size cut-out)
        private static void FlattenGlass(Color32[] px, int W, int H)
        {
            int[] dist = new int[W * H];
            float[] lum = new float[W * H];
            const int Big = 100000;

            for (int y = 0; y < H; y++)
            {
                int row = (H - 1 - y) * W;
                for (int x = 0; x < W; x++)
                {
                    Color32 c = px[row + x];
                    float l = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                    lum[y * W + x] = l;
                    dist[y * W + x] = (l > 45f) ? Big : 0;     // dark = frame / shadow, not glass
                }
            }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x, d = dist[i];
                    if (x == 0 || y == 0) { dist[i] = Mathf.Min(d, 1); continue; }
                    d = Mathf.Min(d, Mathf.Min(dist[i - 1], dist[i - W]) + 1);
                    dist[i] = d;
                }
            for (int y = H - 1; y >= 0; y--)
                for (int x = W - 1; x >= 0; x--)
                {
                    int i = y * W + x, d = dist[i];
                    if (x == W - 1 || y == H - 1) { dist[i] = Mathf.Min(d, 1); continue; }
                    d = Mathf.Min(d, Mathf.Min(dist[i + 1], dist[i + W]) + 1);
                    dist[i] = d;
                }

            float interior = 40f * S;
            double sr = 0, sg = 0, sb = 0; int n = 0;
            for (int y = 0; y < H; y++)
            {
                int row = (H - 1 - y) * W;
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (dist[i] > interior && lum[i] > 70f)
                    {
                        Color32 c = px[row + x];
                        sr += c.r; sg += c.g; sb += c.b; n++;
                    }
                }
            }
            if (n < 1000) return;   // this picture is different from what was expected: leave it alone
            float fr = (float)(sr / n), fg = (float)(sg / n), fb = (float)(sb / n);
            float flatLum = 0.299f * fr + 0.587f * fg + 0.114f * fb;

            // printed weekday letters (design x 255..830, y 520..595), in full-size cut-out pixels
            int lx0 = (int)(255f * S + OX - GlassX0), lx1 = (int)(830f * S + OX - GlassX0);
            int ly0 = (int)(520f * S - GlassY0), ly1 = (int)(595f * S - GlassY0);
            float edge0 = 6f * S, edgeLen = 22f * S;

            for (int y = 0; y < H; y++)
            {
                int row = (H - 1 - y) * W;
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float w = Mathf.Clamp01((dist[i] - edge0) / edgeLen);
                    if (w <= 0f) continue;
                    if (y >= ly0 && y <= ly1 && x >= lx0 && x <= lx1 && lum[i] < flatLum - 12f) continue;   // a letter
                    Color32 c = px[row + x];
                    c.r = (byte)(c.r + (fr - c.r) * w);
                    c.g = (byte)(c.g + (fg - c.g) * w);
                    c.b = (byte)(c.b + (fb - c.b) * w);
                    px[row + x] = c;
                }
            }
        }

        // design -> screen-picture pixels
        private float Tx(float dx) { return (dx * S + OX - GlassX0) * Q; }
        private float Ty(float dy) { return (dy * S - GlassY0) * Q; }
        private float Sz(float d) { return d * S * Q; }

        // put the clean glass back
        public void ClearGlass()
        {
            if (lit)
            {
                if (litPix == null) MakeLitPix();
                Array.Copy(litPix, work, litPix.Length);
            }
            else Array.Copy(basePix, work, basePix.Length);
        }

        private void MakeLitPix()
        {
            litPix = new Color32[basePix.Length];
            float edge = Mathf.Max(6f, 0.14f * Mathf.Min(W, H));
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float d = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y));
                    float k = Mathf.Clamp01(1f - d / edge);
                    k = k * k * 0.30f;                                  // at most 30 % towards the green, right at the border
                    Color32 c = basePix[y * W + x];
                    c.r = (byte)(c.r + (150 - c.r) * k);
                    c.g = (byte)(c.g + (235 - c.g) * k);
                    c.b = (byte)(c.b + (120 - c.b) * k);
                    litPix[y * W + x] = c;
                }
        }

        // ---- making the stamps (once, at start) -------------------------------------------

        private void BuildStamps()
        {
            bigSeg = BuildSegments(BigW, BigH, BigT, BigShear);
            smallSeg = BuildSegments(SecW, SecH, SecT, BigShear);
            dateSeg = BuildSegments(DateW, DateH, DateT, BigShear);

            colon = BuildShapes(new float[][] {
                Box(ColonX1 - ColonSize / 2f, ColonY1 - ColonSize / 2f, ColonSize, ColonSize),
                Box(ColonX2 - ColonSize / 2f, ColonY2 - ColonSize / 2f, ColonSize, ColonSize) });

            for (int i = 0; i < 7; i++)
            {
                float cx = DayX0 + DayStep * i;
                weekday[i] = BuildShapes(new float[][] { Box(cx - DayW / 2f, DayY - DayH / 2f, DayW, DayH) });
            }
            for (int i = 0; i < 3; i++)
            {
                float cx = PointerX[i], y = PointerTop;
                pointer[i] = BuildShapes(new float[][] { new float[] { cx, y, cx + 19f, y + 22f, cx - 19f, y + 22f } });
            }
            bell = BuildShapes(new float[][] {
                Box(418f, 461f, 14f, 9f),
                new float[] { 415f, 472f, 435f, 472f, 446f, 488f, 452f, 506f, 460f, 512f, 460f, 518f,
                              390f, 518f, 390f, 512f, 398f, 506f, 404f, 488f },
                Box(419f, 519f, 12f, 5f) });
        }

        // a polygon as x,y,x,y... (design numbers)
        private static float[] Box(float x, float y, float w, float h)
        {
            return new float[] { x, y, x + w, y, x + w, y + h, x, y + h };
        }

        // signs: coverage of the union of some polygons, positions are absolute in the screen picture
        private Stampable BuildShapes(float[][] polys)
        {
            int n = polys.Length;
            float[][] xs = new float[n][], ys = new float[n][];
            float minX = 1e9f, maxX = -1e9f, minY = 1e9f, maxY = -1e9f;
            for (int p = 0; p < n; p++)
            {
                int m = polys[p].Length / 2;
                xs[p] = new float[m]; ys[p] = new float[m];
                for (int i = 0; i < m; i++)
                {
                    xs[p][i] = Tx(polys[p][i * 2]); ys[p][i] = Ty(polys[p][i * 2 + 1]);
                    minX = Mathf.Min(minX, xs[p][i]); maxX = Mathf.Max(maxX, xs[p][i]);
                    minY = Mathf.Min(minY, ys[p][i]); maxY = Mathf.Max(maxY, ys[p][i]);
                }
            }
            int x0 = (int)Mathf.Floor(minX), x1 = (int)Mathf.Ceil(maxX);
            int y0 = (int)Mathf.Floor(minY), y1 = (int)Mathf.Ceil(maxY);
            Stampable s = new Stampable();
            s.X0 = x0; s.Y0 = y0; s.W = Mathf.Max(1, x1 - x0); s.H = Mathf.Max(1, y1 - y0);
            s.Cov = new byte[s.W * s.H];
            for (int py = 0; py < s.H; py++)
            {
                for (int px = 0; px < s.W; px++)
                {
                    int hit = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        float sx = x0 + px + 0.25f + 0.5f * (k & 1);
                        float sy = y0 + py + 0.25f + 0.5f * (k >> 1);
                        for (int p = 0; p < n; p++)
                        {
                            if (PointInPoly(xs[p], ys[p], sx, sy)) { hit++; break; }
                        }
                    }
                    s.Cov[py * s.W + px] = (byte)(Opacity * 255f * hit / 4f + 0.5f);
                }
            }
            return s;
        }

        // the 7 segments of one digit size. Each stamp is positioned relative to the digit's top-left corner.
        private Stampable[] BuildSegments(int dw, int dh, int dt, float shear)
        {
            float w = Sz(dw), h = Sz(dh), t = Sz(dt), gap = Sz(Gap);
            int bx0 = -2, bx1 = (int)(w + shear * h) + 4;
            int by0 = -2, by1 = (int)h + 3;
            int bw = bx1 - bx0, bh = by1 - by0;
            Stampable[] set = new Stampable[7];
            for (int seg = 0; seg < 7; seg++)
            {
                int mask = 1 << seg;
                byte[] cov = new byte[bw * bh];
                int minX = bw, maxX = -1, minY = bh, maxY = -1;
                for (int py = 0; py < bh; py++)
                {
                    for (int px = 0; px < bw; px++)
                    {
                        int hit = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            float sx = bx0 + px + 0.25f + 0.5f * (k & 1);
                            float sy = by0 + py + 0.25f + 0.5f * (k >> 1);
                            float lx = sx - shear * (h - sy);
                            if (InsideAny(lx, sy, w, h, t, gap, mask)) hit++;
                        }
                        if (hit == 0) continue;
                        cov[py * bw + px] = (byte)(Opacity * 255f * hit / 4f + 0.5f);
                        if (px < minX) minX = px; if (px > maxX) maxX = px;
                        if (py < minY) minY = py; if (py > maxY) maxY = py;
                    }
                }
                Stampable s = new Stampable();
                if (maxX < 0) { s.X0 = 0; s.Y0 = 0; s.W = 1; s.H = 1; s.Cov = new byte[1]; }
                else
                {
                    s.X0 = bx0 + minX; s.Y0 = by0 + minY; s.W = maxX - minX + 1; s.H = maxY - minY + 1;
                    s.Cov = new byte[s.W * s.H];
                    for (int y = 0; y < s.H; y++)
                        Array.Copy(cov, (minY + y) * bw + minX, s.Cov, y * s.W, s.W);
                }
                set[seg] = s;
            }
            return set;
        }

        // ---- public drawing calls (same as before; each is now only a few stamp copies) -----

        // negative number = leave that pair of digits blank
        public void DrawBigTime(int hours, int minutes)
        {
            if (hours >= 0)
            {
                DrawDigit(bigSeg, BigX[0], BigTop, DigitMask[hours / 10 % 10], true);
                DrawDigit(bigSeg, BigX[1], BigTop, DigitMask[hours % 10], false);
            }
            if (minutes >= 0)
            {
                DrawDigit(bigSeg, BigX[2], BigTop, DigitMask[minutes / 10 % 10], false);
                DrawDigit(bigSeg, BigX[3], BigTop, DigitMask[minutes % 10], false);
            }
        }

        // small digit in slot 0 or 1. value 0..9, -1 = blank, -2 = dash
        public void DrawSmall(int slot, int value)
        {
            int mask = value >= 0 ? DigitMask[value % 10] : (value == -2 ? Dash : Blank);
            DrawDigit(smallSeg, SecX[slot], SecTop, mask, false);
        }

        // value 0..99, or -1 for "--"
        public void DrawSeconds(int seconds)
        {
            if (seconds < 0) { DrawSmall(0, -2); DrawSmall(1, -2); }
            else { DrawSmall(0, seconds / 10 % 10); DrawSmall(1, seconds % 10); }
        }

        // day of month 1..31 (no leading zero)
        public void DrawDate(int dayOfMonth)
        {
            if (dayOfMonth < 1) return;
            if (dayOfMonth >= 10) DrawDigit(dateSeg, DateX[0], DateTop, DigitMask[dayOfMonth / 10 % 10], false);
            DrawDigit(dateSeg, DateX[1], DateTop, DigitMask[dayOfMonth % 10], false);
        }

        public void DrawColon() { Stamp(colon, 0, 0); }

        // day: 1 = Monday ... 7 = Sunday; anything else draws nothing
        public void DrawWeekday(int day)
        {
            if (day < 1 || day > 7) return;
            Stamp(weekday[day - 1], 0, 0);
        }

        // little triangle under the bell (0), runner (1) or T (2) icon
        public void DrawPointer(int which)
        {
            if (which < 0 || which > 2) return;
            Stamp(pointer[which], 0, 0);
        }

        // alarm-on sign (a bell)
        public void DrawBell() { Stamp(bell, 0, 0); }

        // ---- internals ------------------------------------------------------------------------

        private void DrawDigit(Stampable[] set, int dx0, int dyTop, int mask, bool leading)
        {
            if (mask == 0) return;
            if (glitch != 0 && Rnd() % 100 < glitchPct)    // a glitched digit: a segment missing, an extra one, a wrong digit or a random bit of one
            {
                int r = Rnd() % 5;
                if (r == 0) mask &= ~(1 << (Rnd() % 7));
                else if (r == 1) mask = DigitMask[leading ? Rnd() % 3 : Rnd() % 10];      // the leading hour digit can only be 0, 1 or 2
                else if (r == 2) { if (leading) mask = DigitMask[Rnd() % 3]; else mask |= 1 << (Rnd() % 7); }
                else if (r == 3) mask &= Rnd();
                else mask = glitchPct > 70 ? 0 : (mask & (Rnd() | Rnd()));              // blank or nearly gone (strong settings)
            }
            int ox = Mathf.RoundToInt(Tx(dx0)), oy = Mathf.RoundToInt(Ty(dyTop));
            for (int seg = 0; seg < 7; seg++)
            {
                if ((mask & (1 << seg)) != 0) Stamp(set[seg], ox, oy);
            }
        }

        private void Stamp(Stampable s, int ox, int oy)
        {
            if (s == null) return;
            int px0 = ox + s.X0, py0 = oy + s.Y0;
            for (int ty = 0; ty < s.H; ty++)
            {
                int py = py0 + ty;
                if (py < 0 || py >= H) continue;
                int row = (H - 1 - py) * W;
                int crow = ty * s.W;
                for (int tx = 0; tx < s.W; tx++)
                {
                    int a = s.Cov[crow + tx];
                    if (fadeI < 256) a = (a * fadeI) >> 8;
                    if (a == 0) continue;
                    int px = px0 + tx;
                    if (px < 0 || px >= W) continue;
                    Color32 d = work[row + px];
                    d.r = (byte)(d.r + ((InkR - d.r) * a) / 255);
                    d.g = (byte)(d.g + ((InkG - d.g) * a) / 255);
                    d.b = (byte)(d.b + ((InkB - d.b) * a) / 255);
                    work[row + px] = d;
                }
            }
        }

        private static bool PointInPoly(float[] xs, float[] ys, float x, float y)
        {
            bool inside = false;
            int n = xs.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                if (((ys[i] > y) != (ys[j] > y)) &&
                    (x < (xs[j] - xs[i]) * (y - ys[i]) / (ys[j] - ys[i]) + xs[i]))
                    inside = !inside;
            }
            return inside;
        }

        // lx, ly = position inside the digit cell (left/top = 0), w/h = cell size, t = stroke thickness
        private static bool InsideAny(float lx, float ly, float w, float h, float t, float gap, int mask)
        {
            float hl = (w - t) / 2f - gap;                 // half length of a horizontal segment's centre line
            float half = t / 2f;

            if ((mask & 1) != 0 && HorizontalHit(lx - w / 2f, ly - half, half, hl)) return true;          // a
            if ((mask & 64) != 0 && HorizontalHit(lx - w / 2f, ly - h / 2f, half, hl)) return true;       // g
            if ((mask & 8) != 0 && HorizontalHit(lx - w / 2f, ly - (h - half), half, hl)) return true;    // d

            float upperY = (half + h / 2f) / 2f;
            float lowerY = (h / 2f + (h - half)) / 2f;
            float vlen = (h / 2f - half) / 2f - gap;
            float left = half, right = w - half;

            if ((mask & 32) != 0 && VerticalHit(lx - left, ly - upperY, half, vlen)) return true;   // f
            if ((mask & 2) != 0 && VerticalHit(lx - right, ly - upperY, half, vlen)) return true;   // b
            if ((mask & 16) != 0 && VerticalHit(lx - left, ly - lowerY, half, vlen)) return true;   // e
            if ((mask & 4) != 0 && VerticalHit(lx - right, ly - lowerY, half, vlen)) return true;   // c
            return false;
        }

        private static bool HorizontalHit(float dx, float dy, float half, float len)
        {
            float ady = Mathf.Abs(dy);
            if (ady > half) return false;
            return Mathf.Abs(dx) <= len - ady;
        }

        private static bool VerticalHit(float dx, float dy, float half, float len)
        {
            float adx = Mathf.Abs(dx);
            if (adx > half) return false;
            return Mathf.Abs(dy) <= len - adx;
        }
    }
}
