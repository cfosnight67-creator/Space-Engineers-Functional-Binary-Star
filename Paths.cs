using System;
using System.IO;

namespace BinaryStarPlugin
{
    internal static class Paths
    {
        static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers", "BinaryStar");
        public static string Settings => Path.Combine(Dir, "star2_settings.txt");

        static readonly object _appendLock = new object();

        public static void Append(string name, string line)
        {
            try
            {
                lock (_appendLock)
                {
                    Directory.CreateDirectory(Dir);
                    File.AppendAllText(Path.Combine(Dir, name), line + Environment.NewLine);
                }
            }
            catch (Exception) { }
        }

        public static void Write(string name, string content)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, name), content);
            }
            catch (Exception) { } // logging must never crash the game
        }
    }
}
