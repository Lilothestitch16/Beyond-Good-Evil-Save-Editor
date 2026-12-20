using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BgeSaveEditor
{
    public enum CType { UInt, NInt, Bytes, Text, Array, Map, Tag, Simple, F16, F32, F64 }

    /// <summary>A CBOR node that remembers its exact encoding width so files round-trip byte for byte.</summary>
    public class CNode
    {
        public CType Type;
        public ulong Raw;          // UInt: value, NInt: encoded n (value = -1-n), Simple: simple value, Tag: tag number
        public double Num;         // floats
        public byte[] Bytes;
        public string Text;
        public List<CNode> Items;  // array items, or tag content (1 item)
        public List<KeyValuePair<CNode, CNode>> Pairs;

        public bool IsInt { get { return Type == CType.UInt || Type == CType.NInt; } }
        public bool IsFloat { get { return Type == CType.F16 || Type == CType.F32 || Type == CType.F64; } }
        public bool IsScalar { get { return IsInt || IsFloat || Type == CType.Text || Type == CType.Simple; } }

        public long AsLong
        {
            get
            {
                if (Type == CType.UInt) return (long)Raw;
                if (Type == CType.NInt) return -1 - (long)Raw;
                if (IsFloat) return (long)Num;
                return 0;
            }
        }
        public double AsDouble { get { return IsFloat ? Num : AsLong; } }

        public void SetLong(long v)
        {
            if (IsFloat) { Num = v; return; }
            if (v >= 0) { Type = CType.UInt; Raw = (ulong)v; }
            else { Type = CType.NInt; Raw = (ulong)(-1 - v); }
        }
        public void SetDouble(double v)
        {
            if (IsFloat) { Num = Type == CType.F32 ? (double)(float)v : v; return; }
            SetLong((long)Math.Round(v));
        }

        public CNode Get(string key)
        {
            if (Type != CType.Map) return null;
            foreach (var kv in Pairs)
                if (kv.Key.Type == CType.Text && kv.Key.Text == key) return kv.Value;
            return null;
        }
        public CNode At(int i)
        {
            if (Type != CType.Array || i < 0 || i >= Items.Count) return null;
            return Items[i];
        }
        /// <summary>Path like "Ai_Buffer/Perso_ID_Energie_max/8".</summary>
        public CNode Path(string path)
        {
            CNode n = this;
            foreach (var part in path.Split(new[] { '/' }))
            {
                if (n == null) return null;
                int idx;
                if (n.Type == CType.Array && int.TryParse(part, out idx)) n = n.At(idx);
                else n = n.Get(part);
            }
            return n;
        }

        public string ValueString()
        {
            switch (Type)
            {
                case CType.UInt:
                case CType.NInt: return AsLong.ToString();
                case CType.F16:
                case CType.F32: return ((float)Num).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                case CType.F64: return Num.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                case CType.Text: return Text;
                case CType.Simple:
                    if (Raw == 20) return "false";
                    if (Raw == 21) return "true";
                    if (Raw == 22) return "null";
                    return "simple(" + Raw + ")";
                case CType.Bytes: return "<" + Bytes.Length.ToString("N0") + " bytes>";
                case CType.Array: return "[" + Items.Count + " items]";
                case CType.Map: return "{" + Pairs.Count + " fields}";
                case CType.Tag: return "tag " + Raw;
            }
            return "";
        }

        public string TypeName()
        {
            switch (Type)
            {
                case CType.UInt:
                case CType.NInt: return "integer";
                case CType.F16: return "float16";
                case CType.F32: return "float32";
                case CType.F64: return "float64";
                case CType.Text: return "text";
                case CType.Bytes: return "binary";
                case CType.Array: return "array";
                case CType.Map: return "map";
                case CType.Simple: return "simple";
                case CType.Tag: return "tag";
            }
            return "?";
        }

        /// <summary>Parse user text into this node, keeping the node's type. Returns error text or null.</summary>
        public string TrySetFromString(string s)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            s = (s ?? "").Trim();
            if (IsInt)
            {
                long v;
                if (!long.TryParse(s, System.Globalization.NumberStyles.Integer, ci, out v))
                {
                    double d;
                    if (double.TryParse(s, System.Globalization.NumberStyles.Float, ci, out d) && d == Math.Floor(d) && Math.Abs(d) < 9.2e18) v = (long)d;
                    else return "Enter a whole number.";
                }
                if (v < int.MinValue || v > uint.MaxValue) return "Value is outside the 32-bit range the game uses.";
                SetLong(v);
                return null;
            }
            if (IsFloat)
            {
                double d;
                if (!double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, ci, out d)) return "Enter a number.";
                if (double.IsNaN(d) || double.IsInfinity(d)) return "Enter a finite number.";
                SetDouble(d);
                return null;
            }
            if (Type == CType.Text) { Text = s; return null; }
            if (Type == CType.Simple && (Raw == 20 || Raw == 21))
            {
                if (s == "true" || s == "1") { Raw = 21; return null; }
                if (s == "false" || s == "0") { Raw = 20; return null; }
                return "Enter true or false.";
            }
            return "This value can't be edited.";
        }
    }

    public static class Cbor
    {
        public static CNode Decode(byte[] data, int start, int length, out int consumed)
        {
            int pos = start;
            int end = start + length;
            var n = Read(data, ref pos, end);
            consumed = pos - start;
            return n;
        }

        static ulong ReadArg(byte[] d, ref int p, int end, int ai)
        {
            if (ai < 24) return (ulong)ai;
            int len = ai == 24 ? 1 : ai == 25 ? 2 : ai == 26 ? 4 : ai == 27 ? 8 : -1;
            if (len < 0) throw new InvalidDataException("Unsupported CBOR length encoding at offset " + p);
            if (p + len > end) throw new InvalidDataException("Unexpected end of data");
            ulong v = 0;
            for (int i = 0; i < len; i++) v = (v << 8) | d[p++];
            return v;
        }

        static CNode Read(byte[] d, ref int p, int end)
        {
            if (p >= end) throw new InvalidDataException("Unexpected end of data");
            int ib = d[p++];
            int mt = ib >> 5, ai = ib & 31;
            var n = new CNode();
            switch (mt)
            {
                case 0: n.Type = CType.UInt; n.Raw = ReadArg(d, ref p, end, ai); break;
                case 1: n.Type = CType.NInt; n.Raw = ReadArg(d, ref p, end, ai); break;
                case 2:
                case 3:
                    {
                        ulong len = ReadArg(d, ref p, end, ai);
                        if ((ulong)(end - p) < len) throw new InvalidDataException("String runs past end of data");
                        if (mt == 2) { n.Type = CType.Bytes; n.Bytes = new byte[len]; Buffer.BlockCopy(d, p, n.Bytes, 0, (int)len); }
                        else { n.Type = CType.Text; n.Text = Encoding.UTF8.GetString(d, p, (int)len); }
                        p += (int)len;
                        break;
                    }
                case 4:
                    {
                        ulong cnt = ReadArg(d, ref p, end, ai);
                        n.Type = CType.Array; n.Items = new List<CNode>((int)Math.Min(cnt, 1u << 20));
                        for (ulong i = 0; i < cnt; i++) n.Items.Add(Read(d, ref p, end));
                        break;
                    }
                case 5:
                    {
                        ulong cnt = ReadArg(d, ref p, end, ai);
                        n.Type = CType.Map; n.Pairs = new List<KeyValuePair<CNode, CNode>>((int)Math.Min(cnt, 1u << 20));
                        for (ulong i = 0; i < cnt; i++)
                        {
                            var k = Read(d, ref p, end);
                            var v = Read(d, ref p, end);
                            n.Pairs.Add(new KeyValuePair<CNode, CNode>(k, v));
                        }
                        break;
                    }
                case 6:
                    n.Type = CType.Tag; n.Raw = ReadArg(d, ref p, end, ai);
                    n.Items = new List<CNode> { Read(d, ref p, end) };
                    break;
                case 7:
                    if (ai == 25)
                    {
                        if (p + 2 > end) throw new InvalidDataException("Unexpected end of data");
                        ushort h = (ushort)((d[p] << 8) | d[p + 1]); p += 2;
                        n.Type = CType.F16; n.Num = HalfToDouble(h);
                    }
                    else if (ai == 26)
                    {
                        if (p + 4 > end) throw new InvalidDataException("Unexpected end of data");
                        var b = new byte[] { d[p + 3], d[p + 2], d[p + 1], d[p] }; p += 4;
                        n.Type = CType.F32; n.Num = BitConverter.ToSingle(b, 0);
                    }
                    else if (ai == 27)
                    {
                        if (p + 8 > end) throw new InvalidDataException("Unexpected end of data");
                        var b = new byte[8]; for (int i = 0; i < 8; i++) b[i] = d[p + 7 - i]; p += 8;
                        n.Type = CType.F64; n.Num = BitConverter.ToDouble(b, 0);
                    }
                    else if (ai < 24) { n.Type = CType.Simple; n.Raw = (ulong)ai; }
                    else if (ai == 24) { n.Type = CType.Simple; n.Raw = d[p++]; }
                    else throw new InvalidDataException("Indefinite-length CBOR is not supported (offset " + (p - 1) + ")");
                    break;
            }
            if (ai == 31) throw new InvalidDataException("Indefinite-length CBOR is not supported");
            return n;
        }

        static double HalfToDouble(ushort h)
        {
            int exp = (h >> 10) & 0x1f, mant = h & 0x3ff;
            double val;
            if (exp == 0) val = mant * Math.Pow(2, -24);
            else if (exp != 31) val = (mant + 1024) * Math.Pow(2, exp - 25);
            else val = mant == 0 ? double.PositiveInfinity : double.NaN;
            return (h & 0x8000) != 0 ? -val : val;
        }

        static ushort DoubleToHalf(double v)
        {
            float f = (float)v;
            uint x = BitConverter.ToUInt32(BitConverter.GetBytes(f), 0);
            uint sign = (x >> 16) & 0x8000;
            int exp = (int)((x >> 23) & 0xff) - 127 + 15;
            uint mant = x & 0x7fffff;
            if (exp <= 0) return (ushort)sign;
            if (exp >= 31) return (ushort)(sign | 0x7c00);
            return (ushort)(sign | ((uint)exp << 10) | (mant >> 13));
        }

        public static byte[] Encode(CNode n)
        {
            var ms = new MemoryStream();
            Write(ms, n);
            return ms.ToArray();
        }

        static void Head(Stream s, int mt, ulong v)
        {
            int m = mt << 5;
            if (v < 24) s.WriteByte((byte)(m | (int)v));
            else if (v <= 0xff) { s.WriteByte((byte)(m | 24)); s.WriteByte((byte)v); }
            else if (v <= 0xffff) { s.WriteByte((byte)(m | 25)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
            else if (v <= 0xffffffff) { s.WriteByte((byte)(m | 26)); for (int i = 3; i >= 0; i--) s.WriteByte((byte)(v >> (8 * i))); }
            else { s.WriteByte((byte)(m | 27)); for (int i = 7; i >= 0; i--) s.WriteByte((byte)(v >> (8 * i))); }
        }

        static void Write(Stream s, CNode n)
        {
            switch (n.Type)
            {
                case CType.UInt: Head(s, 0, n.Raw); break;
                case CType.NInt: Head(s, 1, n.Raw); break;
                case CType.Bytes: Head(s, 2, (ulong)n.Bytes.Length); s.Write(n.Bytes, 0, n.Bytes.Length); break;
                case CType.Text: { var b = Encoding.UTF8.GetBytes(n.Text); Head(s, 3, (ulong)b.Length); s.Write(b, 0, b.Length); break; }
                case CType.Array: Head(s, 4, (ulong)n.Items.Count); foreach (var it in n.Items) Write(s, it); break;
                case CType.Map: Head(s, 5, (ulong)n.Pairs.Count); foreach (var kv in n.Pairs) { Write(s, kv.Key); Write(s, kv.Value); } break;
                case CType.Tag: Head(s, 6, n.Raw); Write(s, n.Items[0]); break;
                case CType.Simple:
                    if (n.Raw < 24) s.WriteByte((byte)(0xe0 | (int)n.Raw));
                    else { s.WriteByte(0xf8); s.WriteByte((byte)n.Raw); }
                    break;
                case CType.F16: { ushort h = DoubleToHalf(n.Num); s.WriteByte(0xf9); s.WriteByte((byte)(h >> 8)); s.WriteByte((byte)h); break; }
                case CType.F32: { var b = BitConverter.GetBytes((float)n.Num); s.WriteByte(0xfa); for (int i = 3; i >= 0; i--) s.WriteByte(b[i]); break; }
                case CType.F64: { var b = BitConverter.GetBytes(n.Num); s.WriteByte(0xfb); for (int i = 7; i >= 0; i--) s.WriteByte(b[i]); break; }
            }
        }
    }

    /// <summary>
    /// BG&E 20th Anniversary save container:
    ///   8-byte magic | 8 hex digits (CBOR length) + '\n' | 8 hex digits (version) + '\n' | CBOR | trailing bytes ('\n')
    /// </summary>
    public class SaveFile
    {
        public static readonly byte[] Magic = { 0x63, 0x2c, 0x3f, 0xed, 0x1b, 0x46, 0xdc, 0x2e };
        public byte[] Prefix;     // magic as found
        public string Version;    // 8 hex digits as found
        public CNode Root;
        public byte[] Trailer;
        public string FilePath;

        public bool IsSlot { get { return Root != null && Root.Get("Header_MapNum") != null; } }
        public CNode Ai { get { return Root == null ? null : Root.Get("Ai_Buffer"); } }

        public static SaveFile Load(string path)
        {
            var d = File.ReadAllBytes(path);
            var sf = Parse(d);
            sf.FilePath = path;
            return sf;
        }

        public static SaveFile Parse(byte[] d)
        {
            if (d.Length < 26 || d[16] != (byte)'\n' || d[25] != (byte)'\n')
                throw new InvalidDataException("This doesn't look like a Beyond Good & Evil 20th Anniversary save (header not recognized).");
            for (int i = 0; i < 8; i++)
                if (d[i] != Magic[i]) throw new InvalidDataException("Unknown save signature. Only 20th Anniversary Edition .sav/.bak files are supported.");
            string lenHex = Encoding.ASCII.GetString(d, 8, 8);
            string ver = Encoding.ASCII.GetString(d, 17, 8);
            int len = Convert.ToInt32(lenHex, 16);
            if (26 + len > d.Length) throw new InvalidDataException("Save is truncated (header says " + len + " bytes of data).");
            int used;
            var root = Cbor.Decode(d, 26, len, out used);
            if (used != len) throw new InvalidDataException("Save data length mismatch.");
            var sf = new SaveFile();
            sf.Prefix = new byte[8]; Buffer.BlockCopy(d, 0, sf.Prefix, 0, 8);
            sf.Version = ver;
            sf.Root = root;
            sf.Trailer = new byte[d.Length - 26 - len];
            Buffer.BlockCopy(d, 26 + len, sf.Trailer, 0, sf.Trailer.Length);
            return sf;
        }

        public byte[] Serialize()
        {
            var body = Cbor.Encode(Root);
            var ms = new MemoryStream();
            ms.Write(Prefix, 0, 8);
            var h = Encoding.ASCII.GetBytes(body.Length.ToString("x8") + "\n" + Version + "\n");
            ms.Write(h, 0, h.Length);
            ms.Write(body, 0, body.Length);
            ms.Write(Trailer, 0, Trailer.Length);
            return ms.ToArray();
        }
    }
}
