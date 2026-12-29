using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace NcreToolbox
{
    public class ExtractedFile
    {
        public string OriginalPath;
        public string FileName;
        public byte[] Data;
    }

    // Pure-C# GZip + MS-NRBF (BinaryFormatter) extractor for Resour/*Ans/* and *Que/* files.
    // Fixed: RT_CLASS_WITH_ID cached types/adds, RT_BINARY_ARRAY single type info + LowerBounds,
    // Decimal (code 5) as LengthPrefixedString, Char (code 3) as UTF-8, Null (code 17) as 0 bytes.
    public static class NrbfExtractor
    {
        private const byte RT_HEADER = 0;
        private const byte RT_CLASS_WITH_ID = 1;
        private const byte RT_SYS_CLASS_WITH_MEMBERS = 2;
        private const byte RT_CLASS_WITH_MEMBERS = 3;
        private const byte RT_SYS_CLASS_WITH_MEMBERS_AND_TYPES = 4;
        private const byte RT_CLASS_WITH_MEMBERS_AND_TYPES = 5;
        private const byte RT_OBJECT_STRING = 6;
        private const byte RT_BINARY_ARRAY = 7;
        private const byte RT_PRIM_TYPED = 8;
        private const byte RT_MEMBER_REF = 9;
        private const byte RT_NULL = 10;
        private const byte RT_END = 11;
        private const byte RT_LIBRARY = 12;
        private const byte RT_NULL256 = 13;
        private const byte RT_NULLMULT = 14;
        private const byte RT_ARRAY_PRIM = 15;
        private const byte RT_ARRAY_OBJ = 16;
        private const byte RT_ARRAY_STR = 17;

        private const byte BT_PRIM = 0;
        private const byte BT_STRING = 1;
        private const byte BT_OBJECT = 2;
        private const byte BT_SYSCLASS = 3;
        private const byte BT_CLASS = 4;
        private const byte BT_OBJARR = 5;
        private const byte BT_STRARR = 6;
        private const byte BT_PRIMARR = 7;

        private sealed class RefObj { public int Id; public RefObj(int id) { Id = id; } }
        private sealed class NullRun { public int Count; public NullRun(int n) { Count = n; } }
        private sealed class EndMarker { }
        private sealed class ClassMeta
        {
            public string Name;
            public string[] Members;
            public byte[] Types;
            public object[] Adds;
        }

        public static List<ExtractedFile> ExtractFromFile(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            byte[] data = raw;
            if (raw.Length >= 2 && raw[0] == 0x1F && raw[1] == 0x8B)
            {
                using (var msIn = new MemoryStream(raw))
                using (var gz = new GZipStream(msIn, CompressionMode.Decompress))
                using (var msOut = new MemoryStream())
                {
                    gz.CopyTo(msOut);
                    data = msOut.ToArray();
                }
            }
            return new Parser(data).ParseAll();
        }

        private sealed class Parser
        {
            private readonly byte[] _d;
            private int _p;
            private readonly Dictionary<int, object> _byId = new Dictionary<int, object>();
            private readonly Dictionary<int, ClassMeta> _meta = new Dictionary<int, ClassMeta>();

            public Parser(byte[] d) { _d = d; }

            private byte U8() { return _d[_p++]; }
            private int I32() { int v = BitConverter.ToInt32(_d, _p); _p += 4; return v; }

            private int Read7Bit()
            {
                int val = 0, shift = 0;
                while (true)
                {
                    byte b = _d[_p++];
                    val |= (b & 0x7F) << shift;
                    if ((b & 0x80) == 0) return val;
                    shift += 7;
                }
            }

            private string ReadString()
            {
                int n = Read7Bit();
                string s = Encoding.UTF8.GetString(_d, _p, n);
                _p += n;
                return s;
            }

            private void ReadClassInfo(out int oid, out string name, out string[] members)
            {
                oid = I32();
                name = ReadString();
                int n = I32();
                members = new string[n];
                for (int i = 0; i < n; i++) members[i] = ReadString();
            }

            private void ReadMemberTypeInfo(int count, out byte[] types, out object[] adds)
            {
                types = new byte[count];
                adds = new object[count];
                for (int i = 0; i < count; i++) types[i] = U8();
                for (int i = 0; i < count; i++)
                {
                    byte t = types[i];
                    if (t == BT_PRIM || t == BT_PRIMARR) adds[i] = U8();
                    else if (t == BT_SYSCLASS || t == BT_CLASS) adds[i] = ReadString();
                }
            }

            private static int PrimSize(byte pt)
            {
                // MS-NRBF PrimitiveTypeEnumeration (4 is unused; 5 Decimal & 18 String are length-prefixed strings; 17 Null is 0 bytes)
                switch (pt)
                {
                    case 1: return 1;  // Boolean
                    case 2: return 1;  // Byte
                    case 6: return 8;  // Double
                    case 7: return 2;  // Int16
                    case 8: return 4;  // Int32
                    case 9: return 8;  // Int64
                    case 10: return 1; // SByte
                    case 11: return 4; // Single
                    case 12: return 8; // TimeSpan
                    case 13: return 8; // DateTime
                    case 14: return 2; // UInt16
                    case 15: return 4; // UInt32
                    case 16: return 8; // UInt64
                    default: return 0;
                }
            }

            private void SkipUtf8Char()
            {
                byte b = _d[_p++];
                if ((b & 0x80) == 0) return;
                if ((b & 0xE0) == 0xC0) _p += 1;
                else if ((b & 0xF0) == 0xE0) _p += 2;
                else if ((b & 0xF8) == 0xF0) _p += 3;
            }

            private object ReadPrim(byte pt)
            {
                if (pt == 17) return null;          // Null (0 bytes)
                if (pt == 3) { SkipUtf8Char(); return null; } // Char is variable-length UTF-8 (1-4 bytes)
                if (pt == 5 || pt == 18) return ReadString(); // Decimal (5) & String (18) are LengthPrefixedString
                if (pt == 8) return I32();
                int sz = PrimSize(pt);
                _p += sz;
                return null;
            }

            private object ReadValue(byte bt, object ai)
            {
                if (bt == BT_PRIM) return ReadPrim((byte)ai);
                return ReadRecord();
            }

            private object ReadPrimArray(int len, byte pt)
            {
                if (pt == 2) // Byte[]
                {
                    byte[] buf = new byte[len];
                    Buffer.BlockCopy(_d, _p, buf, 0, len);
                    _p += len;
                    return buf;
                }
                if (pt == 3)
                {
                    for (int i = 0; i < len; i++) SkipUtf8Char();
                    return null;
                }
                if (pt == 5 || pt == 18)
                {
                    for (int i = 0; i < len; i++) ReadString();
                    return null;
                }
                int sz = PrimSize(pt);
                _p += len * sz;
                return null;
            }

            private List<object> ReadElements(int len, Func<object> reader)
            {
                var list = new List<object>(len);
                while (list.Count < len)
                {
                    object v = reader();
                    var nr = v as NullRun;
                    if (nr != null)
                    {
                        for (int i = 0; i < nr.Count; i++) list.Add(null);
                    }
                    else
                    {
                        list.Add(v);
                    }
                }
                return list;
            }

            private Dictionary<string, object> ReadClassBody(int oid, string name, string[] members, byte[] types, object[] adds)
            {
                var obj = new Dictionary<string, object>();
                obj["__type__"] = name;
                for (int i = 0; i < members.Length; i++)
                {
                    obj[members[i]] = (types == null) ? ReadRecord() : ReadValue(types[i], adds[i]);
                }
                _byId[oid] = obj;
                return obj;
            }

            private object ReadRecord()
            {
                byte rt = U8();
                switch (rt)
                {
                    case RT_HEADER:
                        I32(); I32(); I32(); I32();
                        return ReadRecord();
                    case RT_LIBRARY:
                        I32(); ReadString();
                        return ReadRecord();
                    case RT_CLASS_WITH_ID:
                    {
                        int oid = I32();
                        int metaId = I32();
                        ClassMeta cm;
                        if (!_meta.TryGetValue(metaId, out cm))
                            throw new InvalidDataException("Missing ClassMeta id=" + metaId + " for RT_CLASS_WITH_ID");
                        // CRITICAL FIX: preserve cached Types and Adds from the original class definition!
                        return ReadClassBody(oid, cm.Name, cm.Members, cm.Types, cm.Adds);
                    }
                    case RT_SYS_CLASS_WITH_MEMBERS:
                    case RT_CLASS_WITH_MEMBERS:
                    case RT_SYS_CLASS_WITH_MEMBERS_AND_TYPES:
                    case RT_CLASS_WITH_MEMBERS_AND_TYPES:
                    {
                        int oid; string name; string[] members;
                        ReadClassInfo(out oid, out name, out members);
                        byte[] types = null; object[] adds = null;
                        if (rt == RT_SYS_CLASS_WITH_MEMBERS_AND_TYPES || rt == RT_CLASS_WITH_MEMBERS_AND_TYPES)
                            ReadMemberTypeInfo(members.Length, out types, out adds);
                        if (rt == RT_CLASS_WITH_MEMBERS || rt == RT_CLASS_WITH_MEMBERS_AND_TYPES)
                            I32(); // LibraryId
                        _meta[oid] = new ClassMeta { Name = name, Members = members, Types = types, Adds = adds };
                        return ReadClassBody(oid, name, members, types, adds);
                    }
                    case RT_OBJECT_STRING:
                    {
                        int oid = I32();
                        string s = ReadString();
                        _byId[oid] = s;
                        return s;
                    }
                    case RT_BINARY_ARRAY:
                    {
                        int oid = I32();
                        byte arrType = U8();
                        int rank = I32();
                        int total = 1;
                        for (int i = 0; i < rank; i++) total *= I32();
                        // LowerBounds only exist for SingleOffset(3), JaggedOffset(4), RectangularOffset(5)
                        if (arrType == 3 || arrType == 4 || arrType == 5)
                            for (int i = 0; i < rank; i++) I32();
                        // CRITICAL FIX: BinaryArray has EXACTLY ONE TypeEnum + optional AdditionalTypeInfo (NOT rank of them!)
                        byte[] types; object[] adds;
                        ReadMemberTypeInfo(1, out types, out adds);
                        var elems = ReadElements(total, () => ReadValue(types[0], adds[0]));
                        _byId[oid] = elems;
                        return elems;
                    }
                    case RT_PRIM_TYPED:
                        return ReadPrim(U8());
                    case RT_MEMBER_REF:
                        return new RefObj(I32());
                    case RT_NULL:
                        return null;
                    case RT_END:
                        return new EndMarker();
                    case RT_NULL256:
                        return new NullRun(U8());
                    case RT_NULLMULT:
                        return new NullRun(I32());
                    case RT_ARRAY_PRIM:
                    {
                        int oid = I32();
                        int len = I32();
                        byte pt = U8();
                        object arr = ReadPrimArray(len, pt);
                        _byId[oid] = arr;
                        return arr;
                    }
                    case RT_ARRAY_OBJ:
                    case RT_ARRAY_STR:
                    {
                        int oid = I32();
                        int len = I32();
                        var elems = ReadElements(len, ReadRecord);
                        _byId[oid] = elems;
                        return elems;
                    }
                    default:
                        throw new InvalidDataException("Unknown NRBF record type: " + rt + " at 0x" + (_p - 1).ToString("X"));
                }
            }

            public List<ExtractedFile> ParseAll()
            {
                var recs = new List<object>();
                while (_p < _d.Length)
                {
                    object r = ReadRecord();
                    if (r is EndMarker) break;
                    recs.Add(r);
                }

                var result = new List<ExtractedFile>();
                var seen = new HashSet<object>();
                foreach (var r in recs) Walk(r, seen, result);
                return result;
            }

            private object Deref(object v)
            {
                var rf = v as RefObj;
                if (rf != null)
                {
                    object target;
                    return _byId.TryGetValue(rf.Id, out target) ? Deref(target) : null;
                }
                return v;
            }

            private void Walk(object v, HashSet<object> seen, List<ExtractedFile> outList)
            {
                v = Deref(v);
                if (v == null || v is string || v is byte[] || v.GetType().IsValueType) return;
                if (!seen.Add(v)) return;

                var dict = v as Dictionary<string, object>;
                if (dict != null)
                {
                    object bufObj;
                    if (dict.TryGetValue("fileBuffer", out bufObj))
                    {
                        byte[] buf = Deref(bufObj) as byte[];
                        object fnObj;
                        string fn = dict.TryGetValue("fileName", out fnObj) ? (Deref(fnObj) as string ?? "") : "";
                        if (buf != null)
                        {
                            string baseName = fn;
                            int idx = baseName.LastIndexOfAny(new[] { '\\', '/' });
                            if (idx >= 0) baseName = baseName.Substring(idx + 1);
                            if (string.IsNullOrEmpty(baseName)) baseName = "answer.bin";
                            outList.Add(new ExtractedFile { OriginalPath = fn, FileName = baseName, Data = buf });
                        }
                    }
                    foreach (var kv in dict)
                    {
                        if (kv.Key != "__type__") Walk(kv.Value, seen, outList);
                    }
                    return;
                }

                var list = v as List<object>;
                if (list != null)
                {
                    foreach (var item in list) Walk(item, seen, outList);
                }
            }
        }
    }
}
