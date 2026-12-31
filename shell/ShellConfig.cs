// BrickBite Shell — local configuration loader.
// Reads BrickBite.Shell.ini next to the exe (or path in BRICKBITE_SHELL_CONFIG).
// Environment variables override the file:
//   BRICKBITE_OFFICIAL_EXE, BRICKBITE_FEATURE_EXE
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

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

        public static bool Bool(string key, bool fallback)
        {
            string raw = null;
            if (key == "EnablePluginVersion") raw = Environment.GetEnvironmentVariable("BRICKBITE_ENABLE_PLUGIN_VERSION");
            if (string.IsNullOrWhiteSpace(raw)) values.TryGetValue(key, out raw);
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string v = raw.Trim().ToLowerInvariant();
            if (v == "1" || v == "true" || v == "yes" || v == "on" || v == "enabled") return true;
            if (v == "0" || v == "false" || v == "no" || v == "off" || v == "disabled") return false;
            return fallback;
        }

        public static void PersistBool(string key, bool value)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string fromEnv = Environment.GetEnvironmentVariable("BRICKBITE_SHELL_CONFIG");
            string path = !string.IsNullOrWhiteSpace(fromEnv) ? Environment.ExpandEnvironmentVariables(fromEnv.Trim()) : Path.Combine(baseDir, "BrickBite.Shell.ini");
            List<string> lines = new List<string>();
            if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path, Encoding.UTF8));
            bool replaced = false;
            string val = value ? "true" : "false";
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].TrimStart();
                if (line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0 || !string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
                lines[i] = key + "=" + val;
                replaced = true; break;
            }
            if (!replaced)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Length > 0) lines.Add("");
                lines.Add("# true = 启动带 Brick Bite 增强版的准备/预览；false = 仅启动官方原版（均在下一次干净启动生效）");
                lines.Add(key + "=" + val);
            }
            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
            values[key] = val;
        }

        // Both Bambu Studio builds read "app.single_instance" from their own profile. Enabling it
        // lets a second invocation hand a project path to the already-running process (WM_COPYDATA)
        // instead of spawning another copy. Keep every other setting byte-for-byte and refresh MD5.
        public static void EnsureSingleInstanceProfiles()
        {
            Notes.Add("官方配置单实例：" + EnsureProfile("BambuStudio"));
            Notes.Add("功能配置单实例：" + EnsureProfile("BambuStudioInternal"));
        }

        private static string EnsureProfile(string profile)
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), profile, "BambuStudio.conf");
                if (!File.Exists(path))
                {
                    // A clean installation has no Internal profile yet. Launching the feature
                    // once without a profile makes it save single_instance=false, so a later
                    // project forward starts a second full GUI instead of WM_COPYDATA to the
                    // warm instance. Seed the minimal app section for the private profile
                    // only; Bambu Studio fills all remaining defaults at first start.
                    if (!string.Equals(profile, "BambuStudioInternal", StringComparison.Ordinal))
                        return "尚未生成配置，首次启动后需重启套壳（" + path + "）";
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    // If the signed official build has already been onboarded, seed the
                    // feature's private profile from that same user's settings. A bare
                    // minimum config passes single-instance but has no chosen printer,
                    // which makes the native .65 build show its modal first-use guide
                    // over an automatically imported project. Copying only the official
                    // config (never its runtime files) keeps the profiles independent
                    // while preserving the user's existing onboarding and region choice.
                    string officialConfig = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BambuStudio", "BambuStudio.conf");
                    if (File.Exists(officialConfig))
                    {
                        byte[] officialBytes = File.ReadAllBytes(officialConfig);
                        string officialText = Encoding.UTF8.GetString(officialBytes);
                        if (Regex.IsMatch(officialText, "\"single_instance\"\\s*:\\s*true", RegexOptions.CultureInvariant))
                        {
                            File.WriteAllBytes(path, officialBytes);
                            return "首次安装已用官方用户配置初始化独立增强配置（沿用已完成的欢迎引导、语言/区域与机型，single_instance=true）";
                        }
                    }
                    string seed = "{\n    \"app\": {\n        \"single_instance\": true\n    }\n}";
                    byte[] seedHash;
                    using (MD5 md5 = MD5.Create()) seedHash = md5.ComputeHash(Encoding.UTF8.GetBytes(seed));
                    StringBuilder seedHex = new StringBuilder(seedHash.Length * 2);
                    foreach (byte b in seedHash) seedHex.Append(b.ToString("X2"));
                    string seedFile = seed.Replace("\n", "\r\n") + "\r\n# MD5 checksum " + seedHex + "\r\n";
                    File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(seedFile));
                    return "首次安装已初始化单实例配置（仅预置 single_instance=true，其余设置由 Bambu Studio 首次启动生成）";
                }
                byte[] rawBytes = File.ReadAllBytes(path);
                string raw = Encoding.UTF8.GetString(rawBytes);
                int end = raw.IndexOf("\r\n# MD5 checksum ", StringComparison.Ordinal);
                if (end < 0) end = raw.LastIndexOf("\r\n#", StringComparison.Ordinal);
                if (end <= 0) return "配置没有校验尾，未修改（" + path + "）";
                string body = raw.Substring(0, end).Replace("\r\n", "\n");
                Regex setting = new Regex("\"single_instance\"\\s*:\\s*(true|false)", RegexOptions.CultureInvariant);
                Match cur = setting.Match(body);
                bool changed = false;
                if (cur.Success)
                {
                    if (cur.Groups[1].Value == "true") return "已启用";
                    body = body.Substring(0, cur.Groups[1].Index) + "true" + body.Substring(cur.Groups[1].Index + cur.Groups[1].Length);
                    changed = true;
                }
                else
                {
                    Match app = Regex.Match(body, "\"app\"\\s*:\\s*\\{", RegexOptions.CultureInvariant);
                    if (!app.Success) return "找不到 app 段，未修改";
                    body = body.Insert(app.Index + app.Length, "\n        \"single_instance\": true,");
                    changed = true;
                }
                if (!changed) return "已启用";
                string backup = path + ".brickbite-before-single-instance.bak";
                if (!File.Exists(backup)) File.WriteAllBytes(backup, rawBytes);
                byte[] hash;
                using (MD5 md5 = MD5.Create()) hash = md5.ComputeHash(Encoding.UTF8.GetBytes(body));
                StringBuilder hex = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) hex.Append(b.ToString("X2"));
                string output = body.Replace("\n", "\r\n") + "\r\n# MD5 checksum " + hex + "\r\n";
                File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(output));
                return "已启用（仅修改 single_instance 并重算 MD5，原配置备份 " + Path.GetFileName(backup) + "）";
            }
            catch (Exception ex) { return "检查失败：" + ex.Message; }
        }
    }
}
