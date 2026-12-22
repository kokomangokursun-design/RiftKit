using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Serialization;

namespace RiftKit {
    public class Sight {
        public int Size, Gap, Weight, Alpha, RGB;
        public bool Dot, Edge;
        public Sight() { }
        public Sight(int size, int gap, int weight, int color, bool dot = false, bool outline = true) {
            Size = size;
            Gap = gap;
            Weight = weight;
            RGB = color;
            Dot = dot;
            Edge = outline;
            Alpha = 100;
        }
        public bool Valid() => Size >= 1 && Size <= 24 && Gap >= 0 && Gap <= 18 && Weight >= 1 && Weight <= 8 && Alpha >= 10 && Alpha <= 100;
        public static Sight[] Defaults() => new[] {
            new Sight(9, 4, 3, 0x30D158, true), new Sight(3, 0, 2, 0x6ED6FF),
            new Sight(9, 0, 2, 0xFFFFFF, true), new Sight(7, 3, 2, 0xFF375F),
            new Sight(9, 3, 3, 0x6ED6FF), new Sight(8, 0, 2, 0x30D158),
            new Sight(6, 5, 2, 0xBF5AF2), new Sight(8, 4, 2, 0xFF375F, true),
            new Sight(6, 3, 2, 0x6ED6FF, true), new Sight(8, 3, 2, 0xFFFFFF),
            new Sight(10, 4, 2, 0x30D158), new Sight(5, 2, 2, 0xFF2D92, true)
        };
        public static readonly string[] Names = { "Pulse", "Pixel", "Halo", "Delta", "Vertex", "Prisme", "Focus", "Nova", "Orbital", "Scout", "Radar", "Glitch" };
    }

    public class Options {
        public Sight[] Sights = Sight.Defaults();
        public int Selected = 0, Filter = 1, Tint = 0x64D7FF, Opacity = 0, Region = 0;
        public int VibranceLevel = 70;
        public bool DisplayConsent;
        public int CustomLevel = 72, CustomColor = 0x49BCFF, CustomOpacity = 0;
        public int LOD = 16;
        public bool Compat = true;
        public bool Smooth = true;
        public bool Overlay, Colors, Wifi, Hotkeys = true, Tray = true, Consent;
        public bool Valid() => Sights != null && Sights.Length == 12 && Sights.All(x => x != null && x.Valid()) &&
            Selected >= 0 && Selected < 12 && Opacity >= 0 && Opacity <= 35 && VibranceLevel >= 0 && VibranceLevel <= 100 &&
            CustomLevel >= 0 && CustomLevel <= 100 && CustomOpacity >= 0 && CustomOpacity <= 35 && LOD >= 0 && LOD <= 64 && Filter >= -1 && Filter < 6 &&
            Region >= 0 && Region < Network.Servers.Length;
        public static string Folder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Donnees-V4");
        public static string Location => Path.Combine(Folder, "Preferences.xml");
        static string Legacy(string name) => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
        public static Options Load() {
            if (!File.Exists(Location)) {
                var result = new Options();
                var previous = new[] { "Donnees-V3", "Donnees-V2", "Donnees" }.Select(n => Path.Combine(Legacy(n), "Preferences.xml")).FirstOrDefault(File.Exists);
                if (previous != null) {
                    try {
                        var old = Storage.Parse<Options>(previous);
                        if (old.Valid()) {
                            result.Sights = old.Sights;
                            result.Selected = old.Selected;
                            result.Region = old.Region;
                            result.Filter = old.Filter;
                            result.Tint = old.Tint == 0xFF9B4B ? result.Tint : old.Tint;
                            result.VibranceLevel = old.VibranceLevel;
                            result.Opacity = old.Opacity;
                            result.CustomLevel = old.CustomLevel;
                            result.CustomColor = old.CustomColor;
                            result.CustomOpacity = old.CustomOpacity;
                            result.Tray = old.Tray;
                            result.Hotkeys = old.Hotkeys;
                            if (previous.Contains("Donnees-V3")) {
                                result.LOD = old.LOD;
                                result.Smooth = old.Smooth;
                                result.Compat = old.Compat;
                            }
                        }
                    } catch (Exception) { }
                }
                try { ImportRestorePoints(); } catch (Exception) { }
                try { TextureProfile.MigrateOrigin(); } catch (Exception) { }
                return result;
            }
            var settings = Storage.Parse<Options>(Location);
            if (!settings.Valid()) throw new InvalidDataException("Préférences non reconnues.");
            try { TextureProfile.MigrateOrigin(); } catch (Exception) { }
            return settings;
        }
        // Reprend les points de retour de la V3 pour pouvoir revenir aux réglages d’origine depuis la V4.
        static void ImportRestorePoints() {
            var old = Legacy("Donnees-V3");
            if (!Directory.Exists(old)) return;
            Directory.CreateDirectory(Folder);
            foreach (var name in new[] { "Fortnite-NVIDIA.xml", "Retour-vibrance.xml" }) {
                var source = Path.Combine(old, name);
                var target = Path.Combine(Folder, name);
                if (File.Exists(source) && !File.Exists(target)) File.Copy(source, target);
            }
            var oldHistory = Path.Combine(old, "Historique");
            if (!Directory.Exists(oldHistory)) return;
            var newHistory = Path.Combine(Folder, "Historique");
            Directory.CreateDirectory(newHistory);
            foreach (var file in Directory.GetFiles(oldHistory, "*.xml")) {
                var target = Path.Combine(newHistory, Path.GetFileName(file));
                if (!File.Exists(target)) File.Copy(file, target);
            }
        }
        public void Save() {
            Directory.CreateDirectory(Folder);
            Storage.Commit(Location, Storage.Encode(this));
        }
    }

    static class Storage {
        public static T Parse<T>(string file) {
            var rules = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 200000 };
            using var xml = XmlReader.Create(file, rules);
            return (T)new XmlSerializer(typeof(T)).Deserialize(xml);
        }
        public static byte[] Encode<T>(T data) {
            using var buffer = new MemoryStream();
            new XmlSerializer(typeof(T)).Serialize(buffer, data);
            return buffer.ToArray();
        }
        public static void Commit(string path, byte[] contents, byte[] expected = null) {
            var stage = path + ".rk-" + Guid.NewGuid().ToString("N");
            try {
                File.WriteAllBytes(stage, contents);
                if (expected != null && (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(expected)))
                    throw new IOException("Le fichier a changé. Relis les réglages avant de continuer.");
                if (File.Exists(path)) File.Replace(stage, path, null);
                else File.Move(stage, path);
            } finally {
                if (File.Exists(stage)) File.Delete(stage);
            }
        }
    }

    public class Change {
        public string Key, Before, After;
        public Change() { }
        public Change(string key, string before, string after) {
            Key = key;
            Before = before;
            After = after;
        }
    }
    public class Backup {
        public string Label;
        public DateTime Created;
        public Change[] Changes;
        [XmlIgnore] public string FileName;
        public static string Folder => Path.Combine(Options.Folder, "Historique");
        public static List<Backup> List() {
            var items = new List<Backup>();
            if (!Directory.Exists(Folder)) return items;
            foreach (var name in Directory.GetFiles(Folder, "*.xml").OrderByDescending(k => k)) {
                var b = Storage.Parse<Backup>(name);
                b.FileName = name;
                if (b.Changes == null || b.Changes.Length == 0 || b.Changes.Any(c => !Video.SafeChange(c)))
                    throw new InvalidDataException("Une sauvegarde de réglages est illisible.");
                items.Add(b);
            }
            return items;
        }
        public void Write() {
            Directory.CreateDirectory(Folder);
            FileName = Path.Combine(Folder, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + ".xml");
            Storage.Commit(FileName, Storage.Encode(this));
        }
    }
    sealed class Potato {
        internal static readonly string[] Modes = { "Minimal", "Modéré", "FPS Max" };
        internal static readonly int[] Rates = { 0, 60, 120, 144, 165, 180, 240, 360 };
        public int Level = 1, Rate = -1;
        public bool Windowed, Counter = true, Performance, StableGround;
        public Dictionary<string, string> Values() {
            var pairs = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            pairs["bUseVSync"] = pairs["bMotionBlur"] = pairs["bShowGrass"] = "False";
            pairs["bRayTracing"] = "False";
            pairs["bUseNanite"] = StableGround ? "True" : "False";
            pairs["sg.TextureQuality"] = "0";
            if (StableGround) pairs["PreferredFeatureLevel"] = "sm6";
            else if (Performance) pairs["PreferredFeatureLevel"] = "es31";
            pairs["bShowFPS"] = Counter.ToString();
            if (Level == 2) pairs["FortAntiAliasingMethod"] = "Disabled";
            if (Windowed) pairs["FullscreenMode"] = pairs["LastConfirmedFullscreenMode"] = "1";
            if (Rate >= 0) pairs["FrameRateLimit"] = Rate.ToString(CultureInfo.InvariantCulture) + ".000000";
            foreach (string name in Video.Groups) {
                if (Level < 2 && (name == "Texture" || name == "ViewDistance")) continue;
                if (Level == 0 && (name == "AntiAliasing" || name == "Effects" || name == "Shading" || name == "Landscape")) continue;
                pairs["sg." + name + "Quality"] = "0";
            }
            return pairs;
        }
    }

    // Only existing, uniquely identified video keys are writable. All other bytes are retained.
    sealed class Video {
        public static readonly string[] Groups = { "ViewDistance", "AntiAliasing", "Shadow", "GlobalIllumination", "Reflection", "PostProcess", "Texture", "Effects", "Foliage", "Shading", "Landscape" };
        public static readonly string Location = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"FortniteGame\Saved\Config\WindowsClient\GameUserSettings.ini");
        static readonly string Game = "/Script/FortniteGame.FortGameUserSettings";
        static readonly HashSet<string> Allowed = new HashSet<string>(new Potato { Level=2, Rate=0, Windowed=true, Performance=true }.Values().Keys, StringComparer.OrdinalIgnoreCase);
        static readonly Regex Token = new Regex(@"^[a-zA-Z0-9_.:+\-]{1,80}\z", RegexOptions.CultureInvariant);
        public static bool SafeChange(Change c) => c != null && c.Key != null && Allowed.Contains(c.Key) && Token.IsMatch(c.Before ?? "") && Token.IsMatch(c.After ?? "");
        readonly byte[] original;
        readonly Encoding encoding;
        readonly int skip;
        readonly string raw;
        readonly Dictionary<string, Group> entries = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
        public string Value(string key) => entries.TryGetValue(key, out var match) ? match.Value : null;
        public int Count => entries.Count;
        public static Video Read() {
            if (!File.Exists(Location)) throw new FileNotFoundException("Lance Fortnite une première fois, puis ferme le jeu.");
            if (new FileInfo(Location).Length > 8000000) throw new InvalidDataException("Fichier de réglages trop volumineux.");
            return new Video(File.ReadAllBytes(Location));
        }
        public Video(byte[] bytes) {
            original = bytes;
            encoding = new UTF8Encoding(false, true);
            if (bytes.Take(3).SequenceEqual(new byte[]{239,187,191})) skip = 3;
            else if (bytes.Take(2).SequenceEqual(new byte[]{255,254})) {
                encoding = new UnicodeEncoding(false, false, true);
                skip = 2;
            } else if (bytes.Take(2).SequenceEqual(new byte[]{254,255})) {
                encoding = new UnicodeEncoding(true, false, true);
                skip = 2;
            }
            raw = encoding.GetString(bytes, skip, bytes.Length - skip);
            string section = "";
            var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match row in Regex.Matches(raw, @"(?m)^[ \t]*(?:\[([^\]\r\n]+)\]|([\w.]+)[ \t]*=[ \t]*([^ \t;#\r\n]+))")) {
                if (row.Groups[1].Success) {
                    section = row.Groups[1].Value;
                    continue;
                }
                string key = row.Groups[2].Value;
                if (!Allowed.Contains(key)) continue;
                var expected = key.StartsWith("sg.", StringComparison.OrdinalIgnoreCase) ? "ScalabilityGroups" :
                    key.Equals("PreferredFeatureLevel",StringComparison.OrdinalIgnoreCase) ? "D3DRHIPreference" : Game;
                if (!section.Equals(expected, StringComparison.OrdinalIgnoreCase)) continue;
                if (entries.ContainsKey(key) || !Token.IsMatch(row.Groups[3].Value)) ambiguous.Add(key);
                entries[key] = row.Groups[3];
            }
            foreach (var key in ambiguous) entries.Remove(key);
            if (!entries.Keys.Any(Allowed.Contains)) throw new InvalidDataException("Format de réglages non reconnu.");
        }
        static bool Same(string a, string b) {
            if (string.Equals(a,b,StringComparison.OrdinalIgnoreCase)) return true;
            return decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out var x) &&
                   decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out var y) && x == y;
        }
        public Change[] Plan(Dictionary<string,string> values) {
            return values.Where(p => entries.ContainsKey(p.Key) && !Same(Value(p.Key), p.Value))
                .Select(p => new Change(p.Key, Value(p.Key), p.Value)).ToArray();
        }
        public Change[] Undo(Backup b) {
            if (b.Changes.Any(c => !SafeChange(c) || !entries.ContainsKey(c.Key)))
                throw new InvalidDataException("Le format des réglages a changé. Aucune écriture.");
            return Plan(b.Changes.ToDictionary(c => c.Key, c => c.Before));
        }
        public byte[] Render(Change[] changes) {
            var buffer = new StringBuilder(raw);
            if (changes.Any(c => !SafeChange(c) || !entries.ContainsKey(c.Key) || Value(c.Key) != c.Before))
                throw new InvalidDataException("Réglage non valide.");
            foreach (var change in changes.OrderByDescending(c => entries[c.Key].Index)) {
                var token = entries[change.Key];
                buffer.Remove(token.Index,token.Length).Insert(token.Index,change.After);
            }
            return original.Take(skip).Concat(encoding.GetBytes(buffer.ToString())).ToArray();
        }
        public void Commit(Change[] changes, string title, Backup undo = null) {
            var changed = Render(changes);
            if (GameWindow.Running()) throw new IOException("Ferme Fortnite avant de modifier sa configuration.");
            if ((File.GetAttributes(Location) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("Configuration en lecture seule ou redirigée. Aucun changement.");
            Backup snapshot = null;
            if (undo == null) {
                snapshot = new Backup { Created=DateTime.Now, Label=title, Changes=changes };
                snapshot.Write();
            }
            try {
                if (changes.Length > 0) Storage.Commit(Location, changed, original);
            } catch {
                if (snapshot != null) File.Delete(snapshot.FileName);
                throw;
            }
            if (undo != null) File.Delete(undo.FileName);
        }
    }
}
