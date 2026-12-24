// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;

namespace GUO.Notatree.LiveMap
{
    /// <summary>
    /// The folder a client keeps its copy of a shard's maps in, for itself alone while it runs
    /// (dss-client#42). A client draws from what it read of the copy when it entered, and tells
    /// the shard what the files hold now, so two clients of one computer in one folder would each
    /// take the other's land for its own and go on drawing the old. The hook is in
    /// <c>Game/UltimaLive.cs</c>, where the shard names the folder.
    /// </summary>
    internal static class OwnCopy
    {
        /// <summary>The file in a folder that the client using it holds open.</summary>
        public const string LockName = "in-use";

        /// <summary>Copies one computer keeps of a shard's maps, some 240 MB each.</summary>
        public const int Most = 8;

        private static readonly Dictionary<string, (string Folder, FileStream Lock)> _held = new();

        /// <summary>
        /// <paramref name="folder"/>, or the first of <c>folder-2</c>, <c>folder-3</c>... that no
        /// other client uses. It stays this client's until it ends, however often it enters. Null
        /// stays null, and a folder that cannot be made is handed back for the caller to fail on.
        /// </summary>
        public static string Claim(string folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return folder;
            }

            if (_held.TryGetValue(folder, out var held))
            {
                return held.Folder;
            }

            for (int n = 1; n <= Most; n++)
            {
                string mine = n == 1 ? folder : $"{folder}-{n}";

                try
                {
                    Directory.CreateDirectory(mine);
                    string path = Path.Combine(mine, LockName);
                    _held[folder] = (mine, new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));

                    return mine;
                }
                catch (IOException)
                {
                    // Another client's.
                }
                catch (UnauthorizedAccessException)
                {
                    break;
                }
            }

            return folder;
        }

        /// <summary>Gives every folder back, as the end of the client does.</summary>
        public static void ReleaseAll()
        {
            foreach (var (_, held) in _held)
            {
                held.Lock.Dispose();
            }

            _held.Clear();
        }
    }
}
