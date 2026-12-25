using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IpScanner
{
    /// <summary>
    /// Vlastní názvy a obrázky zařízení. Ukládají se do zarizeni.txt (klíč, název, soubor obrázku oddělené tabulátorem),
    /// obrázky jako PNG do podsložky obrazky.
    /// </summary>
    static class Labels
    {
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kami-Scanner");
        static readonly string File_ = Path.Combine(Dir, "zarizeni.txt"), Pictures = Path.Combine(Dir, "obrazky");
        static readonly object Lock = new object();
        static Dictionary<string, string[]> items; // klíč → { název, soubor obrázku }

        static Dictionary<string, string[]> Items
        {
            get
            {
                if (items != null) return items;
                var d = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (File.Exists(File_))
                        foreach (string line in File.ReadAllLines(File_, Encoding.UTF8))
                        {
                            string[] p = line.Split('\t');
                            if (p.Length >= 3 && p[0] != "") d[p[0]] = new[] { p[1], p[2] };
                        }
                }
                catch (IOException) { } // poškozený nebo zamčený soubor: program poběží bez vlastních názvů
                return items = d;
            }
        }

        public static string Name(string key)
        {
            lock (Lock)
            {
                string[] v;
                return Items.TryGetValue(key, out v) ? v[0] : "";
            }
        }

        /// <summary>Cesta k obrázku zařízení, nebo null.</summary>
        public static string Picture(string key)
        {
            lock (Lock)
            {
                string[] v;
                if (!Items.TryGetValue(key, out v) || v[1] == "") return null;
                string path = Path.Combine(Pictures, v[1]);
                return File.Exists(path) ? path : null;
            }
        }

        /// <summary>Uloží vlastní název; prázdný vrátí zjištěný.</summary>
        public static void SetName(string key, string name)
        {
            name = System.Text.RegularExpressions.Regex.Replace(name ?? "", @"[\p{C}\s]+", " ").Trim();
            if (name.Length > 60) name = name.Substring(0, 60);
            lock (Lock)
            {
                string[] v = Get(key);
                v[0] = name;
                Save();
            }
        }

        /// <summary>Zmenší obrázek ze souboru, uloží ho jako PNG a přiřadí zařízení.</summary>
        public static void SetPicture(string key, string source)
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri(source);
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            img.EndInit();

            // Kratší strana nejvýš 256 bodů; víc se nikde nezobrazí a soubory zůstanou malé
            double scale = Math.Min(1, 256.0 / Math.Min(img.PixelWidth, img.PixelHeight));
            BitmapSource small = scale < 1 ? (BitmapSource)new TransformedBitmap(img, new ScaleTransform(scale, scale)) : img;
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(small));

            // Nový název souboru při každé změně, aby se nezobrazoval starý obrázek z mezipaměti
            string file = Safe(key) + "-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".png";
            Directory.CreateDirectory(Pictures);
            using (FileStream f = File.Create(Path.Combine(Pictures, file))) png.Save(f);
            lock (Lock)
            {
                string[] v = Get(key);
                string old = v[1];
                v[1] = file;
                Save();
                Delete(old);
            }
        }

        public static void RemovePicture(string key)
        {
            lock (Lock)
            {
                string[] v = Get(key);
                string old = v[1];
                v[1] = "";
                Save();
                Delete(old);
            }
        }

        /// <summary>Obrázek pro zobrazení, nebo null. Soubor nezůstane zamčený.</summary>
        public static ImageSource Load(string key, int size)
        {
            string path = Picture(key);
            if (path == null) return null;
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = new Uri(path);
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelWidth = size;
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch (Exception) { return null; } // poškozený soubor: zobrazí se běžná ikona
        }

        static string[] Get(string key)
        {
            string[] v;
            if (!Items.TryGetValue(key, out v)) Items[key] = v = new[] { "", "" };
            return v;
        }

        static void Save()
        {
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, string[]> e in Items)
                if (e.Value[0] != "" || e.Value[1] != "") sb.Append(e.Key).Append('\t').Append(e.Value[0]).Append('\t').Append(e.Value[1]).Append("\r\n");
            Directory.CreateDirectory(Dir);
            string tmp = File_ + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(File_)) File.Replace(tmp, File_, null);
            else File.Move(tmp, File_);
        }

        static void Delete(string file)
        {
            if (file == "") return;
            try { File.Delete(Path.Combine(Pictures, file)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        static string Safe(string key)
        {
            var sb = new StringBuilder();
            foreach (char c in key) sb.Append(char.IsLetterOrDigit(c) || c == '.' ? c : '-');
            return sb.ToString();
        }
    }
}
