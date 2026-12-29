using System;
using System.Collections.Generic;
using System.IO;
using ColossalFramework.Importers;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The sky pictures on this PC, and a small copy of each for its card in the panel. The files are large, so both are made beside the game,
    /// and the copies are kept in a folder for the next time.
    /// </summary>
    public class SkyCards
    {
        private const int Wide = 240, High = 102, Workers = 2, Format = 1, Head = 12;

        // Kept until the game closes. The thread that searches puts a new list here when it is complete.
        private static volatile List<SkyFile> _found;
        private static Job _search;
        private static FolderWatch _watch;

        private class Place
        {
            public SkyFile File;
            /// <summary>Done also when there is nothing to show. Drawn only when the picture is that of File.</summary>
            public bool Started, Done, Drawn;
            public Texture2D Picture;
        }

        /// <summary>Makes one card at a time.</summary>
        private class Worker
        {
            public Job Job;
            public SkyFile File;
            public readonly byte[] Card = new byte[Head + Wide * High * 3], Pixels = new byte[Wide * High * 3];
        }

        private readonly Place[] _places;
        private readonly Worker[] _workers = new Worker[Workers];
        private readonly string _kept;
        private List<SkyFile> _listed;

        /// <param name="count">How many cards there are at a time.</param>
        /// <param name="kept">The folder for the small copies.</param>
        public SkyCards(int count, string kept)
        {
            _kept = kept;
            _places = new Place[count];
            for (int i = 0; i < count; i++)
            {
                Texture2D t = new Texture2D(Wide, High, TextureFormat.RGB24, true);
                t.wrapMode = TextureWrapMode.Clamp;
                t.filterMode = FilterMode.Trilinear;
                _places[i] = new Place { Picture = t };
            }
            for (int i = 0; i < Workers; i++) _workers[i] = new Worker();
        }

        /// <summary>All pictures: skies, then clouds, each sorted by name. Null until the first search is over.</summary>
        public static List<SkyFile> Found { get { return _found; } }

        /// <summary>Looks for pictures the first time, which takes a moment, and later whenever something has come or gone. The player can have added some.</summary>
        public static void Search(string[] packs, string own)
        {
            if (_search != null && !_search.Done) return;
            if (_watch == null)
            {
                List<string> folders = new List<string>(packs);
                folders.Add(own);
                folders.Add(Path.Combine(own, SkyFiles.CloudFolder));
                _watch = new FolderWatch(folders.ToArray());
            }
            else if (!_watch.Changed(Time.realtimeSinceStartup)) return;
            _search = new Job(delegate
            {
                List<SkyFile> all = null, before = _found;
                try { all = SkyFiles.Find(packs, own, Mod.Log); }
                finally { if (before == null || all != null && !SkyFiles.Same(all, before)) _found = all ?? new List<SkyFile>(); }
            });
        }

        public Texture2D Picture(int place) { return _places[place].Picture; }
        /// <summary>False while the picture is still that of something else.</summary>
        public bool Ready(int place) { return _places[place].Drawn; }

        /// <summary>True until everything that was asked for is there.</summary>
        public bool Busy { get { return _found == null || Array.Exists(_places, delegate(Place p) { return p.File != null && !p.Done; }); } }

        /// <param name="file">What to show there, or null for nothing.</param>
        public void Show(int place, SkyFile file)
        {
            Place p = _places[place];
            if (file == p.File || file != null && p.File != null && file.Key == p.File.Key) return;
            p.File = file;
            p.Started = p.Done = p.Drawn = false;
        }

        /// <summary>Call in every frame while the cards are on the screen. Returns true when there is a new list of pictures.</summary>
        public bool EveryFrame()
        {
            foreach (Worker w in _workers)
            {
                if (w.Job != null)
                {
                    if (!w.Job.Done) continue;
                    Finish(w);
                }
                Place next = Array.Find(_places, delegate(Place p) { return p.File != null && !p.Started; });
                if (next == null) continue;
                next.Started = true;
                Worker worker = w;
                w.File = next.File;
                w.Job = new Job(delegate { Make(worker, _kept); });
            }
            bool news = _found != _listed;
            _listed = _found;
            return news;
        }

        private void Finish(Worker w)
        {
            Exception problem = w.Job.Problem;
            w.Job = null;
            // A card less is no reason to give up the rest.
            if (problem != null) Mod.Log("There is no small copy of the sky picture " + w.File.Key + ". " + problem.Message);
            // Something else may have been asked for since.
            foreach (Place p in _places)
            {
                if (p.File == null || p.File.Key != w.File.Key) continue;
                p.Done = true;
                if (problem != null) continue;
                Color32[] colors = new Color32[Wide * High];
                for (int i = 0; i < colors.Length; i++) colors[i] = new Color32(w.Pixels[3 * i], w.Pixels[3 * i + 1], w.Pixels[3 * i + 2], 255);
                p.Picture.SetPixels32(colors);
                p.Picture.Apply(true);
                p.Drawn = true;
            }
        }

        // The rest runs beside the game.

        private static void Make(Worker w, string folder)
        {
            string kept = Path.Combine(folder, Named(w.File.Key) + ".card");
            long stamp = Stamp(w.File);
            if (File.Exists(kept))
            {
                byte[] old = File.ReadAllBytes(kept);
                if (old.Length == w.Card.Length && BitConverter.ToInt64(old, 0) == stamp && BitConverter.ToInt32(old, 8) == Format)
                {
                    Buffer.BlockCopy(old, Head, w.Pixels, 0, w.Pixels.Length);
                    return;
                }
            }
            Sample(w.File).Draw(w.File.Clouds, w.Pixels, Wide, High);
            Buffer.BlockCopy(BitConverter.GetBytes(stamp), 0, w.Card, 0, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(Format), 0, w.Card, 8, 4);
            Buffer.BlockCopy(w.Pixels, 0, w.Card, Head, w.Pixels.Length);
            // Without the folder it only takes longer the next time.
            try { Directory.CreateDirectory(folder); File.WriteAllBytes(kept, w.Card); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Reads a picture and shrinks it. The game's own class for pictures does the work, outside the memory of the game's code.</summary>
        private static SkySample Sample(SkyFile f)
        {
            byte[] all = null;
            int wide = 0, high = 0;
            SkyLayout layout = SkyLayout.Cross;
            for (int i = 0; i < f.Files.Length; i++)
            {
                Image image = new Image(f.Files[i]);
                try
                {
                    SkyLayout? found = SkyFiles.LayoutOf(image.width, image.height, f.Files.Length);
                    if (found == null) throw new FormatException("It is " + image.width + " x " + image.height + " pixels, and that is no picture of a whole sky.");
                    layout = found.Value;
                    wide = layout == SkyLayout.Sides ? 256 : 1024;
                    high = layout == SkyLayout.Cross ? 768 : layout == SkyLayout.Around ? 512 : 256;
                    image.Resize(wide, high);
                    if (image.format != TextureFormat.RGB24) image.Convert(TextureFormat.RGB24);
                    byte[] one = image.GetPixels();
                    if (one.Length != wide * high * 3) throw new FormatException("The game cannot read this kind of file.");
                    if (all == null) all = new byte[one.Length * f.Files.Length];
                    Buffer.BlockCopy(one, 0, all, i * one.Length, one.Length);
                }
                finally { image.Clear(); }
            }
            return new SkySample(layout, all, wide, high);
        }

        /// <summary>A file name for a key, which can hold signs that a file name must not have.</summary>
        private static string Named(string key)
        {
            ulong hash = 14695981039346656037;
            foreach (char c in key) hash = (hash ^ c) * 1099511628211;
            return hash.ToString("x16");
        }

        /// <summary>Another number when a file is replaced.</summary>
        private static long Stamp(SkyFile f)
        {
            long all = 17;
            foreach (string file in f.Files)
            {
                FileInfo i = new FileInfo(file);
                all = (all * 31 + i.Length) * 31 + i.LastWriteTimeUtc.Ticks;
            }
            return all;
        }
    }
}
