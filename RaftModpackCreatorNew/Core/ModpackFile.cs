using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ModpacksMod
{
    /// <summary>Reads and writes modpack files. A modpack is a normal .rmod file with a modpack.json inside.</summary>
    public static class ModpackFile
    {
        const string ContentsName = "modpack.json";
        const string ModInfoName = "modinfo.json";
        const string IncludedFolder = "mods/";
        const string LegacyListName = "data.txt";
        const string LegacyCodeName = "Modpacks.cs";
        const int Format = 2;

        /// <summary>Without this, texts in the settings of mods that look like a date are changed when they are read.</summary>
        public static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings { DateParseHandling = DateParseHandling.None };

        class Contents
        {
            [JsonProperty("format")] public int Format = ModpackFile.Format;
            [JsonProperty("sharing")] public string Sharing = "download";
            [JsonProperty("mods")] public List<ModEntry> Mods = new List<ModEntry>();
        }

        /// <summary>Reads a modpack, or returns null if the file is a normal mod.</summary>
        /// <exception cref="InvalidDataException">The file can't be read. The message can be shown to the player.</exception>
        public static Modpack Read(string path)
        {
            Modpack modpack;
            try
            {
                using (var zip = ZipFile.OpenRead(path))
                    modpack = Read(name => ReadEntry(zip, name), () => ReadLegacyIncludedMods(zip));
            }
            catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException || e is ArgumentException)
            {
                // The table of contents is at the end of the file, so an interrupted upload or download loses it.
                // The mod list is at the start and can often still be read.
                var files = ReadStart(path);
                modpack = Read(name => files.TryGetValue(name.ToLowerInvariant(), out var data) ? data : null, null);
                if (modpack == null)
                    throw new InvalidDataException("This file is damaged. Try downloading it again.", e);
                modpack.IsDamaged = true;
                foreach (var mod in modpack.Mods)
                    mod.File = null;
            }

            if (modpack != null)
                modpack.FilePath = path;
            return modpack;
        }

        static Modpack Read(Func<string, byte[]> read, Func<List<ModEntry>> readLegacyIncludedMods)
        {
            var contentsData = read(ContentsName);
            var legacyData = contentsData == null && read(LegacyCodeName) != null ? read(LegacyListName) : null;
            if (contentsData == null && legacyData == null)
                return null;

            var info = ParseObject(read(ModInfoName));
            var modpack = new Modpack
            {
                Slug = (string)info["slug"],
                Name = (string)info["name"] ?? "",
                Author = (string)info["author"] ?? "",
                Description = (string)info["description"] ?? "",
                Version = (string)info["version"] ?? "1.0"
            };

            if (contentsData != null)
            {
                Contents contents;
                try
                {
                    contents = JsonConvert.DeserializeObject<Contents>(Decode(contentsData), JsonSettings) ?? new Contents();
                }
                catch (JsonException e)
                {
                    throw new InvalidDataException("The mod list in this modpack can't be read.", e);
                }

                if (contents.Format > Format)
                    throw new InvalidDataException("This modpack was made with a newer version of the Modpacks mod. Update Modpacks to use it.");
                modpack.Sharing = contents.Sharing == "included" ? Sharing.Included : Sharing.Download;
                modpack.Mods = contents.Mods ?? new List<ModEntry>();
            }
            else
            {
                modpack.IsLegacy = true;
                modpack.Mods = ReadLegacyList(legacyData);
                var included = readLegacyIncludedMods == null ? new List<ModEntry>() : readLegacyIncludedMods();
                foreach (var mod in included)
                {
                    var listed = modpack.Mods.Find(m => Slugs.Same(m.Slug, mod.Slug));
                    if (listed == null)
                        modpack.Mods.Add(mod);
                    else
                    {
                        listed.Name = mod.Name;
                        listed.File = mod.File;
                        listed.Permanent = mod.Permanent;
                    }
                }

                if (included.Count > 0)
                    modpack.Sharing = Sharing.Included;
            }

            modpack.Mods = modpack.Mods
                .Where(m => m != null && Slugs.IsValid(m.Slug) && !Slugs.Same(m.Slug, Slugs.ThisMod))
                .GroupBy(m => m.Slug).Select(g => g.First()).ToList();
            modpack.SharesSettings = modpack.Mods.Any(m => m.Settings != null);
            if (!Slugs.IsValid(modpack.Slug))
                modpack.Slug = "modpack-" + Slugs.FromName(modpack.Name + " " + modpack.Author);
            return modpack;
        }

        /// <summary>
        /// Writes the modpack to <paramref name="path"/>. The old file is only replaced once the new one is complete.
        /// </summary>
        /// <param name="template">Extra files every modpack gets: the starter code, icon and banner.</param>
        /// <param name="getModFile">Returns the content of a mod that has to be included.</param>
        public static void Write(Modpack modpack, string path, IDictionary<string, byte[]> template, Func<ModEntry, byte[]> getModFile)
        {
            var temporary = path + ".tmp";
            var mods = modpack.Mods.Select(m => m.Clone()).ToList();
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.ReadWrite))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    var files = new List<KeyValuePair<string, byte[]>>();
                    foreach (var mod in mods)
                    {
                        mod.File = null;
                        mod.Sha256 = null;
                        var data = modpack.Sharing == Sharing.Included ? getModFile(mod) : null;
                        if (data == null)
                            continue;
                        mod.File = IncludedFolder + mod.Slug + ".rmod";
                        mod.Sha256 = Sha256(data);
                        files.Add(new KeyValuePair<string, byte[]>(mod.File, data));
                    }

                    // The list goes first, so it survives if the file gets cut off.
                    WriteEntry(zip, ModInfoName, Encode(CreateModInfo(modpack, template).ToString()));
                    WriteEntry(zip, ContentsName, Encode(JsonConvert.SerializeObject(new Contents
                    {
                        Sharing = modpack.Sharing == Sharing.Included ? "included" : "download",
                        Mods = mods
                    }, Formatting.Indented)));
                    foreach (var file in template)
                        WriteEntry(zip, file.Key, file.Value);
                    foreach (var file in files)
                        WriteEntry(zip, file.Key, file.Value);
                }

                if (File.Exists(path))
                    File.Delete(path);
                File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }

            modpack.Mods = mods;
            modpack.FilePath = path;
            modpack.IsLegacy = false;
            modpack.IsDamaged = false;
        }

        /// <summary>Returns a mod that is inside the modpack file, or null if it isn't there or was changed.</summary>
        public static byte[] ReadIncludedMod(Modpack modpack, ModEntry mod)
        {
            if (mod.File == null || modpack.FilePath == null || !File.Exists(modpack.FilePath))
                return null;
            try
            {
                using (var zip = ZipFile.OpenRead(modpack.FilePath))
                {
                    var data = ReadEntry(zip, mod.File);
                    return data != null && (mod.Sha256 == null || Slugs.Same(Sha256(data), mod.Sha256)) ? data : null;
                }
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }

        /// <summary>Reads slug, name and version of a mod file, or returns null if it isn't a usable mod.</summary>
        public static ModEntry ReadModInfo(byte[] modFile)
        {
            try
            {
                using (var zip = new ZipArchive(new MemoryStream(modFile), ZipArchiveMode.Read))
                {
                    var data = ReadEntry(zip, ModInfoName);
                    if (data == null)
                        return null;
                    var info = ParseObject(data);
                    var slug = (string)info["slug"];
                    if (string.IsNullOrEmpty(slug))
                        slug = Slugs.FromUpdateUrl((string)info["updateUrl"]);
                    return new ModEntry
                    {
                        Slug = slug,
                        Name = (string)info["name"],
                        Version = (string)info["version"] ?? "",
                        Permanent = (bool?)info["isModPermanent"] ?? false
                    };
                }
            }
            catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException || e is FormatException || e is ArgumentException)
            {
                return null;
            }
        }

        public static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }

        static JObject CreateModInfo(Modpack modpack, IDictionary<string, byte[]> template)
        {
            return new JObject
            {
                ["name"] = modpack.Name,
                ["slug"] = modpack.Slug,
                ["author"] = modpack.Author,
                ["description"] = modpack.Description,
                ["version"] = modpack.Version,
                ["license"] = "",
                ["icon"] = template.ContainsKey("icon.png") ? "icon.png" : "",
                ["banner"] = template.ContainsKey("banner.jpg") ? "banner.jpg" : "",
                ["gameVersion"] = "1.0",
                ["updateUrl"] = "",
                ["isModPermanent"] = false,
                ["requiredByAllPlayers"] = false,
                ["excludedFiles"] = new JArray()
            };
        }

        static List<ModEntry> ReadLegacyList(byte[] data)
        {
            return Decode(data).Split('\n')
                .Select(line => line.Trim().ToLowerInvariant())
                .Where(line => line.Length > 0)
                .Select(slug => new ModEntry { Slug = slug })
                .ToList();
        }

        // Version stays empty: these mods can be years old, so the newest version from RaftModding is the better choice.
        static List<ModEntry> ReadLegacyIncludedMods(ZipArchive zip)
        {
            var mods = new List<ModEntry>();
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith("Mods/", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".rmod", StringComparison.OrdinalIgnoreCase))
                    continue;
                var mod = ReadModInfo(ReadAll(entry));
                if (mod == null || !Slugs.IsValid(mod.Slug))
                    continue;
                mod.Version = "";
                mod.File = name;
                mods.Add(mod);
            }

            return mods;
        }

        static JObject ParseObject(byte[] json)
        {
            if (json == null)
                return new JObject();
            try
            {
                return JObject.Parse(Decode(json));
            }
            catch (JsonException e)
            {
                throw new InvalidDataException("The modinfo.json in this file can't be read.", e);
            }
        }

        static byte[] ReadEntry(ZipArchive zip, string name)
        {
            // 1.3 wrote backslashes into its zip files.
            var entry = zip.Entries.FirstOrDefault(e => Slugs.Same(e.FullName.Replace('\\', '/'), name));
            return entry == null ? null : ReadAll(entry);
        }

        static byte[] ReadAll(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }

        static void WriteEntry(ZipArchive zip, string name, byte[] data)
        {
            // Mods are already compressed.
            var level = name.EndsWith(".rmod") ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
            using (var stream = zip.CreateEntry(name, level).Open())
                stream.Write(data, 0, data.Length);
        }

        /// <summary>Reads the small files at the start of a zip file whose end is missing.</summary>
        static Dictionary<string, byte[]> ReadStart(string path)
        {
            const uint entrySignature = 0x04034b50;
            const uint maxSize = 4 * 1024 * 1024;
            var files = new Dictionary<string, byte[]>();
            using (var reader = new BinaryReader(File.OpenRead(path)))
            {
                try
                {
                    while (reader.ReadUInt32() == entrySignature)
                    {
                        reader.ReadUInt16();
                        var flags = reader.ReadUInt16();
                        var method = reader.ReadUInt16();
                        reader.ReadBytes(8);
                        var compressedSize = reader.ReadUInt32();
                        reader.ReadUInt32();
                        var nameLength = reader.ReadUInt16();
                        var extraLength = reader.ReadUInt16();
                        var name = Encoding.UTF8.GetString(reader.ReadBytes(nameLength)).Replace('\\', '/').ToLowerInvariant();
                        reader.ReadBytes(extraLength);

                        var sizeUnknown = (flags & 8) != 0;
                        if (sizeUnknown || method != 0 && method != 8)
                            break;
                        if (compressedSize > maxSize)
                        {
                            reader.BaseStream.Seek(compressedSize, SeekOrigin.Current);
                            continue;
                        }

                        var data = reader.ReadBytes((int)compressedSize);
                        if (data.Length < compressedSize)
                            break;
                        files[name] = method == 0 ? data : Inflate(data);
                    }
                }
                catch (Exception e) when (e is EndOfStreamException || e is InvalidDataException)
                {
                    // Reached the damaged part. Whatever was read before it is fine.
                }
            }

            return files;
        }

        static byte[] Inflate(byte[] data)
        {
            using (var stream = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress))
            using (var result = new MemoryStream())
            {
                stream.CopyTo(result);
                return result.ToArray();
            }
        }

        static string Decode(byte[] data)
        {
            return Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        }

        static byte[] Encode(string text)
        {
            return new UTF8Encoding(false).GetBytes(text);
        }
    }
}
