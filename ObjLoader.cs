using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Elektronika55
{
    // Reads the watch model (a Blender .obj) and makes two Unity meshes:
    //   Case = everything except the objects called SCREEN and FACE2 (case, strap)
    //   Dial = the object called FACE2, with picture coordinates computed from its shape
    // Blender is right-handed, Unity is left-handed: x is negated and the triangle order reversed,
    // otherwise the watch would come out as a mirror image (dial text backwards).
    internal class ObjLoader
    {
        public Mesh Case;
        public Mesh Dial;
        public Vector3 Center;     // model centre that was moved to the origin (OBJ coordinates)
        public float DialX0, DialX1, DialY0, DialY1, DialZ;   // extent of the dial object (OBJ coordinates)
        public Vector3 CaseSize;   // size of the case in model units (x = width, y = length along strap, z = depth)
        private List<Vector2> dialHull = new List<Vector2>();   // outline of the dial (OBJ x,y), counter-clockwise

        private class Part
        {
            public List<int[]> Faces = new List<int[]>(); // each face: v,vn pairs flattened (v0,n0,v1,n1,...)
        }

        public static ObjLoader Load(string[] lines)
        {
            List<Vector3> v = new List<Vector3>();
            List<Vector3> vn = new List<Vector3>();
            Dictionary<string, Part> parts = new Dictionary<string, Part>();
            List<string> order = new List<string>();
            Part cur = null;

            for (int li = 0; li < lines.Length; li++)
            {
                string line = lines[li].Trim();
                if (line.Length < 2 || line[0] == '#') continue;
                string[] p = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;

                if (p[0] == "v" && p.Length >= 4)
                    v.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
                else if (p[0] == "vn" && p.Length >= 4)
                    vn.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
                else if (p[0] == "o" || p[0] == "g")
                {
                    string name = p.Length > 1 ? p[1] : "";
                    if (!parts.TryGetValue(name, out cur))
                    {
                        cur = new Part();
                        parts[name] = cur;
                        order.Add(name);
                    }
                }
                else if (p[0] == "f" && p.Length >= 4)
                {
                    if (cur == null)
                    {
                        cur = new Part();
                        parts[""] = cur;
                        order.Add("");
                    }
                    int[] face = new int[(p.Length - 1) * 2];
                    for (int i = 1; i < p.Length; i++)
                    {
                        string[] t = p[i].Split('/');
                        int vi = int.Parse(t[0], CultureInfo.InvariantCulture);
                        int ni = (t.Length >= 3 && t[2].Length > 0) ? int.Parse(t[2], CultureInfo.InvariantCulture) : 0;
                        if (vi < 0) vi = v.Count + 1 + vi;
                        if (ni < 0) ni = vn.Count + 1 + ni;
                        face[(i - 1) * 2] = vi - 1;
                        face[(i - 1) * 2 + 1] = ni - 1;
                    }
                    cur.Faces.Add(face);
                }
            }

            // ---- sort the parts ----
            Part dialPart = null;
            List<Part> casePieces = new List<Part>();
            for (int i = 0; i < order.Count; i++)
            {
                string n = order[i];
                if (n == "FACE2") dialPart = parts[n];
                else if (n == "SCREEN") { /* not used: the LCD is drawn into the dial picture */ }
                else casePieces.Add(parts[n]);
            }
            if (casePieces.Count == 0) throw new Exception("OBJ has no case object");

            // ---- centre of the case (so that turning and sizing happen around the middle of the watch) ----
            Vector3 mn = new Vector3(1e9f, 1e9f, 1e9f), mx = new Vector3(-1e9f, -1e9f, -1e9f);
            for (int pi = 0; pi < casePieces.Count; pi++)
            {
                List<int[]> faces = casePieces[pi].Faces;
                for (int fi = 0; fi < faces.Count; fi++)
                {
                    int[] f = faces[fi];
                    for (int k = 0; k < f.Length; k += 2)
                    {
                        Vector3 q = v[f[k]];
                        mn = Vector3.Min(mn, q);
                        mx = Vector3.Max(mx, q);
                    }
                }
            }
            Vector3 center = (mn + mx) * 0.5f;

            ObjLoader r = new ObjLoader();
            r.CaseSize = mx - mn;
            r.Center = center;
            // the case surface that lies directly under the dial is never seen: leave it out, so that the
            // dial is the only surface there (nothing to flicker against, no need to float the dial)
            List<float[]> dialXs = new List<float[]>(), dialYs = new List<float[]>();
            float dialZ = 0f;
            if (dialPart != null)
            {
                float zSum = 0f; int zCount = 0;
                for (int fi = 0; fi < dialPart.Faces.Count; fi++)
                {
                    int[] f = dialPart.Faces[fi];
                    int n = f.Length / 2;
                    float[] xs = new float[n], ys = new float[n];
                    for (int k = 0; k < n; k++)
                    {
                        Vector3 q = v[f[k * 2]];
                        xs[k] = q.x; ys[k] = q.y; zSum += q.z; zCount++;
                    }
                    dialXs.Add(xs); dialYs.Add(ys);
                }
                dialZ = zSum / Mathf.Max(1, zCount);
            }
            r.DialZ = dialZ;
            r.Case = BuildCase(casePieces, v, vn, center, dialXs, dialYs, dialZ);
            r.Case.name = "E55_Case";
            if (dialPart != null)
            {
                r.Dial = BuildDial(dialPart, v, center);
                r.DialX0 = 1e9f; r.DialX1 = -1e9f; r.DialY0 = 1e9f; r.DialY1 = -1e9f;
                for (int fi = 0; fi < dialPart.Faces.Count; fi++)
                {
                    int[] f = dialPart.Faces[fi];
                    for (int k = 0; k < f.Length; k += 2)
                    {
                        Vector3 q = v[f[k]];
                        r.DialX0 = Mathf.Min(r.DialX0, q.x); r.DialX1 = Mathf.Max(r.DialX1, q.x);
                        r.DialY0 = Mathf.Min(r.DialY0, q.y); r.DialY1 = Mathf.Max(r.DialY1, q.y);
                    }
                }
                r.Dial.name = "E55_Dial";
                r.dialHull = ConvexHull(dialPart, v);
            }
            return r;
        }

        // Splits the strap off the glued mesh as sub-mesh 3 (the case stays sub-mesh 0, face 1, screen 2) and gives it picture
        // coordinates (u along the strap, v across it) for a woven texture. The strap is the closed loop under the case:
        // in OBJ space its z is below 0.60, or it lies out beyond the case ends (|y| >= 0.62) with the strap's width (|x| <= 0.29).
        // The strap vertices are copied, so the case keeps its own and nothing shares a vertex with different picture coordinates.
        // u counts the distance along the strap from just before the case end (the lug) in units of visLen: 0 there, 1 at visLen, continuing
        // beyond (the same on both sides of the case). The strap's own loop is about 0.93 in radius and starts at theta = +-2.4.
        public const float StrapVisible = 0.6f;

        // A case triangle that lies in the strap's outline right beside a lug (|x| 0.19..0.30, |y| 0.57..0.65, low, not tiny), all three corners on the
        // same side of the watch: it is the bare metal that showed as a small grey triangle at the strap's corners. Checked on the model with a
        // top view: this picks 24 triangles, 5 to 7 at each of the four corners.
        private bool CornerFill(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3[] p = new Vector3[] { a, b, c };
            float sx = Mathf.Sign(a.x), sy = Mathf.Sign(a.y + Center.y);
            for (int k = 0; k < 3; k++)
            {
                float x = Mathf.Abs(p[k].x), y = p[k].y + Center.y, z = p[k].z + Center.z;
                if (Mathf.Sign(p[k].x) != sx || Mathf.Sign(y) != sy) return false;
                if (x < 0.19f || x > 0.30f || Mathf.Abs(y) < 0.57f || Mathf.Abs(y) > 0.65f || z > 0.70f) return false;
            }
            float area = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)) * 0.5f;
            return area >= 0.00015f;
        }
        public void SplitStrap(Mesh m, float visLen)
        {
            Vector3[] ver = m.vertices;
            Vector3[] nor = m.normals;
            Vector2[] uv0 = m.uv;
            int[] t0 = m.GetTriangles(0), t1 = m.GetTriangles(1), t2 = m.GetTriangles(2);
            List<Vector3> V = new List<Vector3>(ver);
            List<Vector3> N = new List<Vector3>(nor);
            List<Vector2> U = new List<Vector2>(uv0);
            List<int> caseT = new List<int>(), strapT = new List<int>();
            Dictionary<int, int> copy = new Dictionary<int, int>();
            for (int i = 0; i + 2 < t0.Length; i += 3)
            {
                Vector3 a = ver[t0[i]], b = ver[t0[i + 1]], c = ver[t0[i + 2]];
                Vector3 mid = (a + b + c) / 3f;
                float oy = mid.y + Center.y, oz = mid.z + Center.z;
                // the 3rd part is the strap's fold beyond the case end (y 0.53 and out, below the case's top surface); the case's own end rim stays case
                bool strap = oz < 0.60f || (Mathf.Abs(oy) >= 0.62f && Mathf.Abs(mid.x) <= 0.29f) || (Mathf.Abs(oy) >= 0.53f && oz <= 0.715f && Mathf.Abs(mid.x) <= 0.25f);
                if (!strap && CornerFill(a, b, c)) strap = true;   // the small metal triangles at the four corners where the strap meets the lugs: now strap
                if (!strap) { caseT.Add(t0[i]); caseT.Add(t0[i + 1]); caseT.Add(t0[i + 2]); continue; }
                for (int k = 0; k < 3; k++)
                {
                    int vi = t0[i + k], ni;
                    if (!copy.TryGetValue(vi, out ni))
                    {
                        ni = V.Count;
                        copy[vi] = ni;
                        Vector3 q = ver[vi];
                        q.x = Mathf.Clamp(q.x, -0.275f, 0.275f);     // the model has round lumps (the strap's hinges) sticking out of the strap's sides: flattened to the strap's edge
                        V.Add(q);
                        N.Add(vi < nor.Length ? nor[vi] : Vector3.up);
                        float theta = Mathf.Atan2(q.y + Center.y, -(q.z + Center.z));   // around the loop; the seam is under the case
                        // v runs 0..1 once across the strap width (the strap is about 0.56 wide), so a stripe pattern fits it exactly
                        float along = (2.4f - Mathf.Abs(theta)) * 0.93f + 0.07f;      // +0.07: the lug's own vertices lie a little past the loop's end (down to -0.062), they must not go below 0
                        U.Add(new Vector2(along / visLen, Mathf.Clamp01((q.x + 0.28f) / 0.56f)));
                    }
                    strapT.Add(ni);
                }
            }
            m.vertices = V.ToArray();
            if (nor.Length == ver.Length) m.normals = N.ToArray();
            m.uv = U.ToArray();
            m.subMeshCount = 4;
            m.SetTriangles(caseT.ToArray(), 0);
            m.SetTriangles(t1, 1);
            m.SetTriangles(t2, 2);
            m.SetTriangles(strapT.ToArray(), 3);
            if (nor.Length != ver.Length) m.RecalculateNormals();
            SetTangents(m, V, U, strapT);
            m.RecalculateBounds();
        }

        // Tangents (the direction of u on the surface) for the strap's normal map: a mesh made in code has none, and this old Unity
        // has no call to work them out. The usual per-triangle sum; the other vertices (the case) get a plain value they never use.
        private static void SetTangents(Mesh m, List<Vector3> V, List<Vector2> U, List<int> tri)
        {
            int n = V.Count;
            Vector3[] tan = new Vector3[n], bit = new Vector3[n];
            for (int i = 0; i + 2 < tri.Count; i += 3)
            {
                int a = tri[i], b = tri[i + 1], c = tri[i + 2];
                Vector3 e1 = V[b] - V[a], e2 = V[c] - V[a];
                float du1 = U[b].x - U[a].x, dv1 = U[b].y - U[a].y, du2 = U[c].x - U[a].x, dv2 = U[c].y - U[a].y;
                float det = du1 * dv2 - du2 * dv1;
                if (Mathf.Abs(det) < 1e-9f) continue;
                float r = 1f / det;
                Vector3 s = (e1 * dv2 - e2 * dv1) * r;
                Vector3 t = (e2 * du1 - e1 * du2) * r;
                tan[a] += s; tan[b] += s; tan[c] += s;
                bit[a] += t; bit[b] += t; bit[c] += t;
            }
            Vector3[] nor = m.normals;
            Vector4[] tg = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 nn = nor[i];
                Vector3 t = tan[i] - nn * Vector3.Dot(nn, tan[i]);
                if (t.sqrMagnitude < 1e-12f) t = Vector3.Cross(nn, Vector3.up);
                if (t.sqrMagnitude < 1e-12f) t = Vector3.right;
                t.Normalize();
                float w = Vector3.Dot(Vector3.Cross(nn, t), bit[i]) < 0f ? -1f : 1f;
                tg[i] = new Vector4(t.x, t.y, t.z, w);
            }
            m.tangents = tg;
        }

        // A flat rectangle lying on the dial. u0..u1 / v0..v1 are fractions of the face picture
        // (u: 0 = left edge, 1 = right edge;  v: 0 = bottom edge, 1 = top edge). Its own picture runs 0..1.
        public Mesh MakeScreenQuad(float u0, float v0, float u1, float v1, float lift)
        {
            float xa = DialX0 + u0 * (DialX1 - DialX0), xb = DialX0 + u1 * (DialX1 - DialX0);
            float ya = DialY0 + v0 * (DialY1 - DialY0), yb = DialY0 + v1 * (DialY1 - DialY0);
            float z = DialZ + lift;
            // corners in OBJ space: bottom-left, bottom-right, top-right, top-left
            Vector3[] pos = new Vector3[]
            {
                Conv(new Vector3(xa, ya, z), Center), Conv(new Vector3(xb, ya, z), Center),
                Conv(new Vector3(xb, yb, z), Center), Conv(new Vector3(xa, yb, z), Center)
            };
            Vector2[] uv = new Vector2[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            Vector3[] nor = new Vector3[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            Mesh m = new Mesh();
            m.vertices = pos;
            m.uv = uv;
            m.normals = nor;
            // counter-clockwise from the front in OBJ space is (0,1,2)(0,2,3); reversed because of the mirror
            m.triangles = new int[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            m.name = "E55_Screen";
            return m;
        }


        // ---------------------------------------------------------------- one glued model (v0.5)
        // The dial in the .obj is several flat layers lying exactly on top of each other. Here the dial is rebuilt
        // as clean, non-overlapping pieces: the dial outline minus a rectangular hole where the LCD screen sits.
        // The screen quad fills the hole (and overlaps its edge a little, lifted by screenLift so that nothing
        // fights for the same depth). Case, face and screen are then joined into ONE mesh with three materials.
        // u/v = the screen's place as fractions of the face picture (v: 0 = bottom). inset = how much smaller the hole
        // is than the screen on every side (also as fractions).
        public Mesh BuildGlued(float su0, float sv0, float su1, float sv1, float insetU, float insetV,
                               float dialLift, float screenLift)
        {
            float w = DialX1 - DialX0, h = DialY1 - DialY0;
            float hx0 = DialX0 + (su0 + insetU) * w, hx1 = DialX0 + (su1 - insetU) * w;
            float hy0 = DialY0 + (sv0 + insetV) * h, hy1 = DialY0 + (sv1 - insetV) * h;

            List<Vector2> hull = dialHull;
            List<List<Vector2>> pieces = new List<List<Vector2>>();
            pieces.Add(ClipHalf(hull, 1, hy0, true));                  // below the hole
            pieces.Add(ClipHalf(hull, 1, hy1, false));                 // above the hole
            List<Vector2> middle = ClipHalf(ClipHalf(hull, 1, hy0, false), 1, hy1, true);
            pieces.Add(ClipHalf(middle, 0, hx0, true));                // left of the hole
            pieces.Add(ClipHalf(middle, 0, hx1, false));               // right of the hole

            List<Vector3> pos = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> tri = new List<int>();
            float z0 = DialZ + dialLift;
            for (int p = 0; p < pieces.Count; p++)
            {
                List<Vector2> poly = pieces[p];
                if (poly.Count < 3) continue;
                int first = pos.Count;
                for (int i = 0; i < poly.Count; i++)
                {
                    pos.Add(Conv(new Vector3(poly[i].x, poly[i].y, z0), Center));
                    uv.Add(new Vector2((poly[i].x - DialX0) / w, (poly[i].y - DialY0) / h));
                }
                for (int k = 1; k < poly.Count - 1; k++)
                {
                    tri.Add(first);
                    tri.Add(first + k + 1);
                    tri.Add(first + k);
                }
            }
            Vector3[] nor = new Vector3[pos.Count];
            for (int i = 0; i < nor.Length; i++) nor[i] = Vector3.forward;
            Mesh face = new Mesh();
            face.vertices = pos.ToArray();
            face.uv = uv.ToArray();
            face.normals = nor;
            face.triangles = tri.ToArray();
            face.name = "E55_Face";

            Mesh screen = MakeScreenQuad(su0, sv0, su1, sv1, dialLift + screenLift);

            Mesh all = Combine(new Mesh[] { Case, face, screen });
            all.name = "E55_Watch";
            return all;
        }

        // joins meshes into one; mesh number i becomes sub-mesh i (so it can have its own material)
        private static Mesh Combine(Mesh[] parts)
        {
            List<Vector3> pos = new List<Vector3>();
            List<Vector3> nor = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            int[] offsets = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                offsets[i] = pos.Count;
                Vector3[] pv = parts[i].vertices;
                Vector3[] pn = parts[i].normals;
                Vector2[] pu = parts[i].uv;
                pos.AddRange(pv);
                for (int k = 0; k < pv.Length; k++)
                {
                    nor.Add(k < pn.Length ? pn[k] : Vector3.forward);
                    uv.Add(k < pu.Length ? pu[k] : Vector2.zero);
                }
            }
            Mesh m = new Mesh();
            m.vertices = pos.ToArray();
            m.normals = nor.ToArray();
            m.uv = uv.ToArray();
            m.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++)
            {
                int[] t = parts[i].triangles;
                for (int k = 0; k < t.Length; k++) t[k] += offsets[i];
                m.SetTriangles(t, i);
            }
            m.RecalculateBounds();
            return m;
        }

        // keeps the part of a convex polygon on one side of the line x = val (axis 0) or y = val (axis 1)
        private static List<Vector2> ClipHalf(List<Vector2> poly, int axis, float val, bool keepLess)
        {
            List<Vector2> r = new List<Vector2>();
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % n];
                float da = (axis == 0 ? a.x : a.y) - val;
                float db = (axis == 0 ? b.x : b.y) - val;
                if (!keepLess) { da = -da; db = -db; }
                bool ina = da <= 0f, inb = db <= 0f;
                if (ina) r.Add(a);
                if (ina != inb)
                {
                    float t = da / (da - db);
                    Vector2 p = new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
                    if (axis == 0) p.x = val; else p.y = val;
                    r.Add(p);
                }
            }
            return r;
        }

        // outline (convex hull, counter-clockwise) of all points of the dial object
        private static List<Vector2> ConvexHull(Part part, List<Vector3> v)
        {
            List<Vector2> pts = new List<Vector2>();
            for (int fi = 0; fi < part.Faces.Count; fi++)
            {
                int[] f = part.Faces[fi];
                for (int k = 0; k < f.Length; k += 2) pts.Add(new Vector2(v[f[k]].x, v[f[k]].y));
            }
            pts.Sort(delegate (Vector2 a, Vector2 b)
            {
                int c = a.x.CompareTo(b.x);
                return c != 0 ? c : a.y.CompareTo(b.y);
            });
            List<Vector2> hull = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector2 p = pass == 0 ? pts[i] : pts[pts.Count - 1 - i];
                    while (hull.Count >= start + 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 1e-9f)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            return hull;
        }

        private static float Cross(Vector2 o, Vector2 a, Vector2 b)
        {
            return (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
        }

        private static float F(string s)
        {
            return float.Parse(s, CultureInfo.InvariantCulture);
        }

        // OBJ -> Unity position: negate x, move centre to the origin
        private static Vector3 Conv(Vector3 q, Vector3 c)
        {
            return new Vector3(-(q.x - c.x), q.y - c.y, q.z - c.z);
        }

        private static Mesh BuildCase(List<Part> pieces, List<Vector3> v, List<Vector3> vn, Vector3 c,
                                      List<float[]> dialXs, List<float[]> dialYs, float dialZ)
        {
            List<Vector3> pos = new List<Vector3>();
            List<Vector3> nor = new List<Vector3>();
            List<int> tri = new List<int>();
            Dictionary<long, int> map = new Dictionary<long, int>();

            for (int pi = 0; pi < pieces.Count; pi++)
            {
                List<int[]> faces = pieces[pi].Faces;
                for (int fi = 0; fi < faces.Count; fi++)
                {
                    int[] f = faces[fi];
                    int n = f.Length / 2;
                    if (dialXs.Count > 0 && HiddenUnderDial(f, v, dialXs, dialYs, dialZ)) continue;
                    int[] idx = new int[n];
                    for (int k = 0; k < n; k++)
                    {
                        int vi = f[k * 2], ni = f[k * 2 + 1];
                        long key = ((long)vi << 32) | (uint)(ni + 1);
                        int id;
                        if (!map.TryGetValue(key, out id))
                        {
                            id = pos.Count;
                            pos.Add(Conv(v[vi], c));
                            Vector3 nn = (ni >= 0 && ni < vn.Count) ? vn[ni] : Vector3.forward;
                            nor.Add(new Vector3(-nn.x, nn.y, nn.z));
                            map[key] = id;
                        }
                        idx[k] = id;
                    }
                    // fan; reversed order because of the mirror
                    for (int k = 1; k < n - 1; k++)
                    {
                        tri.Add(idx[0]);
                        tri.Add(idx[k + 1]);
                        tri.Add(idx[k]);
                    }
                }
            }

            Mesh m = new Mesh();
            m.vertices = pos.ToArray();
            m.normals = nor.ToArray();
            m.triangles = tri.ToArray();
            m.RecalculateBounds();
            return m;
        }

        // true if the middle of this face lies under the dial and close behind it
        private static bool HiddenUnderDial(int[] f, List<Vector3> v, List<float[]> dxs, List<float[]> dys, float dialZ)
        {
            int n = f.Length / 2;
            float cx = 0f, cy = 0f, cz = 0f;
            for (int k = 0; k < n; k++)
            {
                Vector3 q = v[f[k * 2]];
                cx += q.x; cy += q.y; cz += q.z;
            }
            cx /= n; cy /= n; cz /= n;
            if (cz < dialZ - 0.04f || cz > dialZ + 0.001f) return false;
            for (int i = 0; i < dxs.Count; i++)
            {
                float[] xs = dxs[i], ys = dys[i];
                bool inside = false;
                for (int a = 0, b = xs.Length - 1; a < xs.Length; b = a++)
                {
                    if (((ys[a] > cy) != (ys[b] > cy)) &&
                        (cx < (xs[b] - xs[a]) * (cy - ys[a]) / (ys[b] - ys[a]) + xs[a]))
                        inside = !inside;
                }
                if (inside) return true;
            }
            return false;
        }

        // The dial: picture coordinates are a straight linear map of the object's own x/y extent
        // (that is how it was made in Blender).
        private static Mesh BuildDial(Part part, List<Vector3> v, Vector3 c)
        {
            float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
            for (int fi = 0; fi < part.Faces.Count; fi++)
            {
                int[] f = part.Faces[fi];
                for (int k = 0; k < f.Length; k += 2)
                {
                    Vector3 q = v[f[k]];
                    x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x);
                    y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y);
                }
            }

            List<Vector3> pos = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> tri = new List<int>();
            Dictionary<int, int> map = new Dictionary<int, int>();

            for (int fi = 0; fi < part.Faces.Count; fi++)
            {
                int[] f = part.Faces[fi];
                int n = f.Length / 2;
                int[] vs = new int[n];
                for (int k = 0; k < n; k++) vs[k] = f[k * 2];

                // make sure the polygon runs counter-clockwise when seen from the front (+z in the OBJ)
                float area = 0f;
                for (int k = 0; k < n; k++)
                {
                    Vector3 a = v[vs[k]], b = v[vs[(k + 1) % n]];
                    area += a.x * b.y - b.x * a.y;
                }
                if (area < 0f) Array.Reverse(vs);

                int[] idx = new int[n];
                for (int k = 0; k < n; k++)
                {
                    int id;
                    if (!map.TryGetValue(vs[k], out id))
                    {
                        Vector3 q = v[vs[k]];
                        id = pos.Count;
                        pos.Add(Conv(q, c));
                        uv.Add(new Vector2((q.x - x0) / (x1 - x0), (q.y - y0) / (y1 - y0)));
                        map[vs[k]] = id;
                    }
                    idx[k] = id;
                }
                for (int k = 1; k < n - 1; k++)
                {
                    tri.Add(idx[0]);
                    tri.Add(idx[k + 1]);
                    tri.Add(idx[k]);
                }
            }

            Vector3[] nor = new Vector3[pos.Count];
            for (int i = 0; i < nor.Length; i++) nor[i] = Vector3.forward;

            Mesh m = new Mesh();
            m.vertices = pos.ToArray();
            m.uv = uv.ToArray();
            m.normals = nor;
            m.triangles = tri.ToArray();
            m.RecalculateBounds();
            return m;
        }
    }
}
