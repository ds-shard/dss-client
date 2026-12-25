// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace GUO.Notatree.LiveMap
{
    /// <summary>
    /// The pictures the client keeps of the world map, one for each state of the land. A shard that
    /// sends its land changes the map's files as the player explores, so most sessions make a new one.
    /// The hooks are in <c>Game/UI/Gumps/WorldMapGump.cs</c>.
    /// </summary>
    internal static class MapPicture
    {
        /// <summary>Pictures kept of one map, some 12 MB each: a few shards, or a few clients of one.</summary>
        public const int Most = 4;

        /// <summary>The MD5 of a file, in the hexadecimal the pictures are named by.</summary>
        public static string Sum(Stream file) => Convert.ToHexString(MD5.HashData(file)).ToLowerInvariant();

        /// <summary>
        /// Writes a picture under its name only when it is whole, and drops the oldest of the same
        /// map. <paramref name="write"/> writes to the path it is given and says whether it could.
        /// </summary>
        public static bool Keep(string path, int map, Func<string, bool> write)
        {
            string folder = Path.GetDirectoryName(path), half = $"{path}.{Environment.ProcessId}";
            Directory.CreateDirectory(folder);
            try
            {
                if (!write(half))
                    return false;
                File.Move(half, path, overwrite: true);
            }
            finally
            {
                File.Delete(half);
            }
            foreach (FileInfo old in new DirectoryInfo(folder).GetFiles($"map{map}_*.png")
                         .Where(f => f.FullName != Path.GetFullPath(path))
                         .OrderByDescending(f => f.LastWriteTimeUtc).Skip(Most - 1))
                old.Delete();
            return true;
        }
    }
}
