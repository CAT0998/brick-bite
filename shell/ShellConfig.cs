// BrickBite Shell — local configuration loader.
// Reads BrickBite.Shell.ini next to the exe (or path in BRICKBITE_SHELL_CONFIG).
// Environment variables override the file:
//   BRICKBITE_OFFICIAL_EXE, BRICKBITE_FEATURE_EXE
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BrickBite.Shell
{
    internal static class ShellConfig
    {
        public static readonly List<string> Notes = new List<string>();
        private static readonly Dictionary<string, string> values = Load();

        private static Dictionary<string, string> Load()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string fromEnv = Environment.GetEnvironmentVariable("BRICKBITE_SHELL_CONFIG");
                string path = !string.IsNullOrWhiteSpace(fromEnv) ? Environment.ExpandEnvironmentVariables(fromEnv.Trim()) : Path.Combine(baseDir, "BrickBite.Shell.ini");
                if (!File.Exists(path)) return d;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";") || (line.StartsWith("[") && line.EndsWith("]"))) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    if (val.Length >= 2 && ((val[0] == '"' && val[val.Length - 1] == '"') || (val[0] == '\'' && val[val.Length - 1] == '\''))) val = val.Substring(1, val.Length - 2);
                    val = Environment.ExpandEnvironmentVariables(val);
                    if (val.Length > 0) d[key] = val;
                }
            }
            catch (Exception ex) { Notes.Add("读取配置失败: " + ex.Message); }
            return d;
        }

        public static string Executable(string key, string fallback)
        {
            string envKey = key == "OfficialExe" ? "BRICKBITE_OFFICIAL_EXE" : key == "FeatureExe" ? "BRICKBITE_FEATURE_EXE" : "";
            string value = envKey.Length > 0 ? Environment.GetEnvironmentVariable(envKey) : null;
            string source = envKey.Length > 0 ? "环境变量 " + envKey : "";
            if (string.IsNullOrWhiteSpace(value))
            {
                source = "配置文件";
                if (!values.TryGetValue(key, out value)) { value = fallback; source = "内置默认"; }
            }
            try
            {
                value = Environment.ExpandEnvironmentVariables(value.Trim());
                if (!Path.IsPathRooted(value)) value = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, value);
                value = Path.GetFullPath(value);
            }
            catch { }
            Notes.Add(key + "=" + value + "（来源：" + source + "）");
            return value;
        }
    }
}
