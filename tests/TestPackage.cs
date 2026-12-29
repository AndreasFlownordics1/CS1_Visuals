using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CS1Visuals
{
    /// <summary>Writes a file like the game's Theme Editor does, with a map theme whose textures have one color each.</summary>
    public class TestPackage
    {
        private readonly List<string> _names = new List<string>(), _sums = new List<string>();
        private readonly List<int> _kinds = new List<int>();
        private readonly List<byte[]> _parts = new List<byte[]>();
        private readonly MemoryStream _fields = new MemoryStream();
        private int _count;
        /// <summary>What the file calls itself. For a file from the Workshop it is the number of the item.</summary>
        public string Package = "123456";

        private static void Text(BinaryWriter w, string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            int n = b.Length;
            while (n > 127) { w.Write((byte)(n & 127 | 128)); n >>= 7; }
            w.Write((byte)n);
            w.Write(b);
        }

        /// <param name="levels">How many copies, each half as wide as the one before. 0 means down to one pixel.</param>
        public TestPackage Texture(string field, int width, int height, bool alpha, bool linear, int levels, int red, int green, int blue, int opacity)
        {
            string sum = Picture(field + "Texture", alpha ? "DXT5" : "DXT1", width, height, linear, levels, red, green, blue, opacity);
            Text(Field("ColossalFramework.Packaging.Package+Asset, ColossalManaged", field), sum);
            return this;
        }

        /// <summary>The finer copy of a texture. Nothing in the theme points to it, because the game cannot read it.</summary>
        public TestPackage Finer(string field, int width, int height, bool linear, int red, int green, int blue, int opacity)
        {
            Picture(field + "Texture BC7", "DX10", width, height, linear, 0, red, green, blue, opacity);
            return this;
        }

        private string Picture(string name, string packing, int width, int height, bool linear, int levels, int red, int green, int blue, int opacity)
        {
            int all = 1;
            while (Math.Max(width, height) >> all > 0) all++;
            if (levels == 0) levels = all;
            MemoryStream m = new MemoryStream();
            BinaryWriter w = new BinaryWriter(m);
            w.Write((byte)0);
            Text(w, "UnityEngine.Texture2D, UnityEngine, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null");
            Text(w, name);
            w.Write(linear);
            w.Write(4);
            byte[] dds = new byte[packing == "DX10" ? 148 : 128];
            Encoding.ASCII.GetBytes("DDS ").CopyTo(dds, 0);
            BitConverter.GetBytes(height).CopyTo(dds, 12);
            BitConverter.GetBytes(width).CopyTo(dds, 16);
            BitConverter.GetBytes(levels).CopyTo(dds, 28);
            Encoding.ASCII.GetBytes(packing).CopyTo(dds, 84);
            MemoryStream blocks = new MemoryStream();
            byte[] block;
            if (packing == "DX10")
            {
                dds[128] = 98;
                // Both ends of the line through the colors are the same, with seven bits for each color and the last one shared.
                block = new byte[16];
                block[0] = 64;
                int[] ends = { red, red, green, green, blue, blue, opacity, opacity };
                for (int i = 0; i < 56; i++) if ((ends[i / 7] >> 1 + i % 7 & 1) != 0) block[7 + i >> 3] |= (byte)(1 << (7 + i & 7));
            }
            else
            {
                ushort color = (ushort)(red * 31 / 255 << 11 | green * 63 / 255 << 5 | blue * 31 / 255);
                block = new byte[] { (byte)opacity, (byte)opacity, 0, 0, 0, 0, 0, 0, (byte)color, (byte)(color >> 8), (byte)color, (byte)(color >> 8), 0, 0, 0, 0 };
            }
            int skip = packing == "DXT1" ? 8 : 0;
            for (int i = 0; i < levels; i++)
                for (int k = (Math.Max(1, width >> i) + 3) / 4 * ((Math.Max(1, height >> i) + 3) / 4); k > 0; k--) blocks.Write(block, skip, 16 - skip);
            w.Write(dds.Length + (int)blocks.Length);
            w.Write(dds);
            w.Write(blocks.ToArray());
            string sum = (_sums.Count + 1).ToString("x32");
            Part(name, sum, 3, m.ToArray());
            return sum;
        }

        private void Part(string name, string sum, int kind, byte[] data) { _names.Add(name); _sums.Add(sum); _kinds.Add(kind); _parts.Add(data); }

        private BinaryWriter Field(string type, string name)
        {
            BinaryWriter w = new BinaryWriter(_fields);
            w.Write((byte)0);
            Text(w, type + ", Version=2.0.0.0, Culture=neutral");
            Text(w, name);
            _count++;
            return w;
        }

        public TestPackage Word(string field, string value) { Text(Field("System.String, mscorlib", field), value); return this; }
        public TestPackage Number(string field, float value) { Field("System.Single, mscorlib", field).Write(value); return this; }
        public TestPackage Numbers(string field, params float[] values)
        {
            BinaryWriter w = Field(values.Length == 4 ? "UnityEngine.Color, UnityEngine" : "UnityEngine.Vector3, UnityEngine", field);
            foreach (float v in values) w.Write(v);
            return this;
        }

        /// <summary>A field without a value, a list of mods and other things that must be read past.</summary>
        public TestPackage Clutter()
        {
            _fields.WriteByte(1);
            _count++;
            BinaryWriter w = Field("ModInfo[], Assembly-CSharp", "mods");
            w.Write(2);
            foreach (string mod in new string[] { "UnlimitedMoney", "450877484" }) { Text(w, mod); w.Write(ulong.MaxValue); }
            Field("System.Boolean, mscorlib", "grassDetailEnabled").Write(true);
            Field("System.Int32, mscorlib", "rainProbabilityDay").Write(20);
            Text(Field("System.DateTime, mscorlib", "timeStamp"), "2019-08-01T21:30:24.0893513+02:00");
            return this;
        }

        /// <summary>Something whose length nobody knows. What comes after it cannot be read.</summary>
        public TestPackage Unknown() { Field("DisasterSettings[], Assembly-CSharp", "disasters").Write(123456789); return this; }

        /// <param name="name">What the file calls the theme. The theme can have another name for itself.</param>
        public void Save(string path, string name, bool theme)
        {
            MemoryStream m = new MemoryStream();
            BinaryWriter w = new BinaryWriter(m);
            w.Write((byte)0);
            Text(w, "MapThemeMetaData, Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null");
            Text(w, name);
            w.Write(_count);
            w.Write(_fields.ToArray());
            if (theme) Part(name, "ffffffffffffffffffffffffffffffff", 106, m.ToArray());

            MemoryStream table = new MemoryStream();
            BinaryWriter t = new BinaryWriter(table);
            long at = 0;
            for (int i = 0; i < _parts.Count; i++)
            {
                Text(t, _names[i]);
                Text(t, _sums[i]);
                t.Write(_kinds[i]);
                t.Write(at);
                t.Write((long)_parts[i].Length);
                at += _parts[i].Length;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (BinaryWriter o = new BinaryWriter(File.Create(path)))
            {
                o.Write(Encoding.ASCII.GetBytes("CRAP"));
                o.Write((ushort)6);
                Text(o, Package);
                Text(o, "");
                o.Write(1);
                Text(o, name);
                o.Write(_parts.Count);
                o.Write(o.BaseStream.Position + 8 + table.Length);
                o.Write(table.ToArray());
                foreach (byte[] p in _parts) o.Write(p);
            }
        }
    }
}
