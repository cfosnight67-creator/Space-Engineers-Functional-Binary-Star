using System;
using System.IO;

namespace TrueBinaryStarPlugin
{
    internal static class Paths
    {
        static readonly string Folder = Environment.ExpandEnvironmentVariables(@"%APPDATA%\Pulsar\Legacy\Local\TrueBinaryStarPlugin");
        public static string Settings => Path.Combine(Folder, "settings.txt");
        public static void Write(string name, string text) { try { Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, name), text); } catch { } }
        public static void Append(string name, string text) { try { Directory.CreateDirectory(Folder); File.AppendAllText(Path.Combine(Folder, name), text + Environment.NewLine); } catch { } }
        public static void Error(string text) => Append("log.txt", DateTime.Now + " " + text);
    }
}