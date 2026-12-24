// BrickBite Shell — extension points for future enhanced features and toolpath algorithms.
// The shell owns process lifecycle, visibility and project transport. A new algorithm added to
// the enhanced feature build registers one descriptor here; it does not alter the original or
// the import/export pipeline. EntryWorkspaces declares which native workspaces need the enhanced
// build; all other workspaces continue to use the signed original.
using System;
using System.Collections.Generic;

namespace BrickBite.Shell
{
    internal sealed class EnhancedFeatureDefinition
    {
        public string Id;
        public string DisplayName;
        public string[] EntryWorkspaces;
        public string Summary;
        public bool Enabled;
        public string OutputKind = "sliced-gcode-3mf";
    }

    internal static class FeatureRegistry
    {
        private static readonly List<EnhancedFeatureDefinition> features = CreateDefaults();

        private static List<EnhancedFeatureDefinition> CreateDefaults()
        {
            List<EnhancedFeatureDefinition> list = new List<EnhancedFeatureDefinition>();
            // v1: brick-wall toolpath plugin. Future extrusion/toolpath algorithms register here.
            list.Add(new EnhancedFeatureDefinition
            {
                Id = "brick-bite.wall-bite",
                DisplayName = "Brick Bite",
                EntryWorkspaces = new[] { "准备", "预览" },
                Summary = "砖砌咬合首圈线宽交替与相邻层半砖偏移",
                Enabled = true,
                OutputKind = "sliced-gcode-3mf"
            });
            return list;
        }

        public static List<EnhancedFeatureDefinition> All { get { return features; } }

        public static string EnabledNames()
        {
            List<string> names = new List<string>();
            foreach (EnhancedFeatureDefinition f in features) if (f.Enabled) names.Add(f.DisplayName);
            return names.Count == 0 ? "未命名增强" : string.Join(" + ", names.ToArray());
        }

        public static bool OwnsWorkspace(string title)
        {
            foreach (EnhancedFeatureDefinition f in features)
            {
                if (!f.Enabled || f.EntryWorkspaces == null) continue;
                foreach (string w in f.EntryWorkspaces) if (w == title) return true;
            }
            return false;
        }

        // Reserved for a future per-feature algorithm slot / settings provider. New algorithms can
        // be surfaced here without changing visibility or synchronization logic.
        public static string DescribeEnabled()
        {
            List<string> items = new List<string>();
            foreach (EnhancedFeatureDefinition f in features) if (f.Enabled) items.Add(f.DisplayName + "（" + f.Id + "，" + f.Summary + "，输出 " + f.OutputKind + "）");
            return string.Join("；", items.ToArray());
        }
    }
}
