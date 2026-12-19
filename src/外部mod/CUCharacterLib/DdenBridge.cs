using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace CUCharacterLib
{
    /// <summary>
    /// DDEN CUmodM 的 L1 反射桥（零 Shared 引用）：把本插件的 ConfigFile 与显示元数据交给管理器。
    /// DDEN 启动时扫描已加载插件的 public 类型，找到本类后自动生成独立配置页。
    /// </summary>
    public static class DdenBridge
    {
        private static string _language = "zh-CN";

        public static ConfigFile DdenConfig => CharacterLibPlugin.Instance != null ? CharacterLibPlugin.Instance.Config : null;

        public static string DdenTitle => "CUCharacterLib";

        public static string DdenSummary
        {
            get
            {
                int count = CharacterRegistry.All.Count;
                bool en = _language == "en";
                if (count == 0) return en ? "No characters registered" : "未注册角色";
                return en ? (count + " character(s) registered") : ("已注册 " + count + " 个角色");
            }
        }

        public static void DdenSetLanguage(string language)
        {
            _language = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh-CN";
        }

        public static string DdenLocalize(string original, string language)
        {
            if (string.IsNullOrEmpty(original)) return original;
            bool en = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase);
            if (en)
            {
                string english;
                if (English.TryGetValue(original, out english)) return english;
                return original;
            }
            string chinese;
            if (Chinese.TryGetValue(original, out chinese)) return chinese;
            return original;
        }

        public static IDictionary<string, string> DdenConfigMetadata(ConfigEntryBase entry)
        {
            if (entry == null) return null;
            var fields = new Dictionary<string, string>();
            switch (entry.Definition.Key)
            {
                case "ShowPanel":
                    fields["label"] = "显示角色面板";
                    fields["experimental"] = "false";
                    fields["performance"] = "none";
                    fields["needsRestart"] = "false";
                    break;
                case "PanelAnchorX":
                    fields["label"] = "面板水平锚点";
                    fields["experimental"] = "false";
                    fields["performance"] = "none";
                    fields["needsRestart"] = "false";
                    break;
                case "PanelAnchorY":
                    fields["label"] = "面板垂直锚点";
                    fields["experimental"] = "false";
                    fields["performance"] = "none";
                    fields["needsRestart"] = "false";
                    break;
                case "LogMenuLayout":
                    fields["label"] = "输出菜单层级";
                    fields["experimental"] = "false";
                    fields["performance"] = "none";
                    fields["needsRestart"] = "false";
                    break;
                default:
                    return null;
            }
            return fields;
        }

        private static readonly Dictionary<string, string> English = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "显示角色面板", "Show character panel" },
            { "面板水平锚点", "Panel horizontal anchor" },
            { "面板垂直锚点", "Panel vertical anchor" },
            { "输出菜单层级", "Log menu hierarchy" },
            { "菜单", "Menu" },
            { "调试", "Debug" },
            { "在角色选择界面右侧显示自定义角色选择面板。", "Show the custom character selector panel on the right side of the character select screen." },
            { "自定义角色面板的水平锚点（0=最左，1=最右），下次进入角色选择界面生效。", "Horizontal anchor of the custom character panel (0 = left, 1 = right). Takes effect the next time the character select screen opens." },
            { "自定义角色面板的垂直锚点（0=最下，1=最上），下次进入角色选择界面生效。", "Vertical anchor of the custom character panel (0 = bottom, 1 = top). Takes effect the next time the character select screen opens." },
            { "把 CharSelect 层级写入 BepInEx 日志，便于调整界面位置。", "Write the CharSelect hierarchy to the BepInEx log to help tune the UI position." }
        };

        private static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Menu", "菜单" },
            { "Debug", "调试" },
            { "Show character panel", "显示角色面板" },
            { "Panel horizontal anchor", "面板水平锚点" },
            { "Panel vertical anchor", "面板垂直锚点" },
            { "Log menu hierarchy", "输出菜单层级" },
            { "Show the custom character selector panel on the right side of the character select screen.", "在角色选择界面右侧显示自定义角色选择面板。" },
            { "Horizontal anchor of the custom character panel (0 = left, 1 = right). Takes effect the next time the character select screen opens.", "自定义角色面板的水平锚点（0=最左，1=最右），下次进入角色选择界面生效。" },
            { "Vertical anchor of the custom character panel (0 = bottom, 1 = top). Takes effect the next time the character select screen opens.", "自定义角色面板的垂直锚点（0=最下，1=最上），下次进入角色选择界面生效。" },
            { "Write the CharSelect hierarchy to the BepInEx log to help tune the UI position.", "把 CharSelect 层级写入 BepInEx 日志，便于调整界面位置。" }
        };
    }
}
