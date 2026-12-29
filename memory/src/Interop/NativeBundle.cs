#if SINGLE_EXE
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace WinMemoryCleaner
{
    internal static class NativeBundle
    {
        internal static string Prepare()
        {
            var assembly = typeof(NativeBundle).Assembly;
            // UI-only releases can share the same validated DLLs.
            string bundleId;
            using (var index = assembly.GetManifestResourceStream("native.index"))
                bundleId = Digest(index);

            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinMemoryCleaner", "Native", bundleId);
            Directory.CreateDirectory(folder);
            using (var manifest = new StreamReader(assembly.GetManifestResourceStream("native.index")))
            {
                string line;
                while ((line = manifest.ReadLine()) != null)
                {
                    var parts = line.Split(' ');
                    var path = Path.Combine(folder, parts[0]);
                    if (Matches(path, parts[1]))
                        continue;

                    var temporary = path + "." + Guid.NewGuid().ToString("N");
                    try
                    {
                        using (var data = assembly.GetManifestResourceStream("native." + parts[0]))
                        using (var gzip = new GZipStream(data, CompressionMode.Decompress))
                        using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                            gzip.CopyTo(output);

                        if (!Matches(temporary, parts[1]))
                            throw new InvalidDataException(parts[0]);

                        try
                        {
                            if (File.Exists(path))
                                File.Replace(temporary, path, null);
                            else
                                File.Move(temporary, path);
                        }
                        catch (IOException)
                        {
                            if (!Matches(path, parts[1]))
                                throw;
                        }
                    }
                    finally
                    {
                        File.Delete(temporary);
                    }
                }
            }
            return folder;
        }

        private static bool Matches(string path, string expected)
        {
            if (!File.Exists(path))
                return false;

            using (var input = File.OpenRead(path))
                return Digest(input) == expected;
        }

        private static string Digest(Stream input)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
        }
    }
}
#endif
