using System;
using System.ComponentModel;
using System.Reflection;
using BepInEx.Configuration;
using UnityEngine;

namespace DDEN.Shared
{
    public static partial class DdenUI
    {
        private static ConfigEntryBase _dropdownEntry;
        private static Rect _dropdownScreenRect;
        private static object[] _dropdownOptions;
        private static string[] _dropdownLabels;
        private static int _dropdownSelected;
        private static bool _dropdownSeenThisFrame;

        public static bool DropdownOpen => _dropdownEntry != null;

        public static void CloseDropdown()
        {
            _dropdownEntry = null;
            _dropdownOptions = null;
            _dropdownLabels = null;
            _dropdownSelected = -1;
            _dropdownSeenThisFrame = false;
        }

        internal static bool TryGetDropdownOptions(ConfigEntryBase entry, IDdenConfigPolicy policy, out object[] options, out string[] labels)
        {
            options = null;
            labels = null;
            if (entry == null) return false;

            Type settingType = entry.SettingType;
            if (settingType != null && settingType.IsEnum)
            {
                Array values = Enum.GetValues(settingType);
                options = new object[values.Length];
                labels = new string[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    object item = values.GetValue(i);
                    options[i] = item;
                    string raw = EnumDescription(settingType, item) ?? Convert.ToString(item) ?? string.Empty;
                    labels[i] = LocalizeOptionLabel(entry, raw, policy);
                }
                return options.Length > 0;
            }

            AcceptableValueBase acceptable = entry.Description?.AcceptableValues;
            if (acceptable != null)
            {
                PropertyInfo prop = acceptable.GetType().GetProperty("AcceptableValues", BindingFlags.Instance | BindingFlags.Public);
                if (prop?.GetValue(acceptable, null) is Array list && list.Length > 0)
                {
                    options = new object[list.Length];
                    labels = new string[list.Length];
                    for (int i = 0; i < list.Length; i++)
                    {
                        object item = list.GetValue(i);
                        options[i] = item;
                        labels[i] = LocalizeOptionLabel(entry, Convert.ToString(item) ?? string.Empty, policy);
                    }
                    return true;
                }
            }

            return false;
        }

        private static string EnumDescription(Type enumType, object value)
        {
            if (enumType == null || value == null) return null;
            string name = Enum.GetName(enumType, value);
            if (string.IsNullOrEmpty(name)) return null;
            FieldInfo field = enumType.GetField(name);
            var attr = field?.GetCustomAttribute<DescriptionAttribute>();
            return string.IsNullOrEmpty(attr?.Description) ? name : attr.Description;
        }

        private static string LocalizeOptionLabel(ConfigEntryBase entry, string raw, IDdenConfigPolicy policy)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string translated = DdenLocalization.ConfigText(entry, raw, policy);
            if (!string.Equals(translated, raw, StringComparison.Ordinal)) return translated;

            int sep = raw.IndexOf(" / ", StringComparison.Ordinal);
            if (sep > 0)
            {
                return DdenLocalization.Language == DdenLanguage.English
                    ? raw.Substring(sep + 3).Trim()
                    : raw.Substring(0, sep).Trim();
            }
            return raw;
        }

        internal static void DrawDropdownTrigger(Rect field, ConfigEntryBase entry, object currentValue, object[] options, string[] labels, bool interactive)
        {
            int selected = -1;
            for (int i = 0; i < options.Length; i++)
            {
                if (Equals(options[i], currentValue)) { selected = i; break; }
            }
            string caption = selected >= 0 ? labels[selected] : (Convert.ToString(currentValue) ?? string.Empty);

            if (!interactive)
            {
                Fill(field, new Color(0f, 0f, 0f, 0.22f));
                Frame(field, new Color(1f, 1f, 1f, 0.08f));
                GUI.Label(new Rect(field.x + 6f, field.y, Mathf.Max(0f, field.width - 12f), field.height),
                    ElideToWidth(caption, field.width - 12f, DisabledRow), DisabledRow);
                return;
            }

            bool open = ReferenceEquals(_dropdownEntry, entry);
            if (open)
            {
                _dropdownSeenThisFrame = true;
                _dropdownScreenRect = ScreenRect(field);
                _dropdownOptions = options;
                _dropdownLabels = labels;
                _dropdownSelected = selected;
            }

            Fill(field, FieldBg);
            Frame(field, open ? Accent : Hairline);
            bool hovered = false;
            try { hovered = ScrollPointerVisible() && field.Contains(Event.current.mousePosition); }
            catch { /* ignored */ }
            if (hovered) Fill(field, new Color(1f, 1f, 1f, 0.05f));

            float arrowW = 16f;
            float textW = Mathf.Max(0f, field.width - arrowW - 8f);
            GUI.Label(new Rect(field.x + 6f, field.y, textW, field.height),
                ElideToWidth(caption, textW, Row), Row);
            GUI.Label(new Rect(field.xMax - arrowW - 2f, field.y, arrowW, field.height),
                open ? "▴" : "▾", open ? Row : Sub);

            if (ScrollPointerVisible() && GUI.Button(field, GUIContent.none, GUIStyle.none))
            {
                if (open) CloseDropdown();
                else
                {
                    _dropdownEntry = entry;
                    _dropdownScreenRect = ScreenRect(field);
                    _dropdownOptions = options;
                    _dropdownLabels = labels;
                    _dropdownSelected = selected;
                    _dropdownSeenThisFrame = true;
                }
            }
        }

        internal static bool DrawDropdownOverlay(Rect bounds)
        {
            if (_dropdownEntry == null) return false;
            if (!_dropdownSeenThisFrame || _dropdownOptions == null || _dropdownLabels == null || _dropdownOptions.Length == 0)
            {
                CloseDropdown();
                return false;
            }

            Vector2 topLeft = GUIUtility.ScreenToGUIPoint(new Vector2(_dropdownScreenRect.xMin, _dropdownScreenRect.yMin));
            Vector2 bottomRight = GUIUtility.ScreenToGUIPoint(new Vector2(_dropdownScreenRect.xMax, _dropdownScreenRect.yMax));
            var anchor = Rect.MinMaxRect(
                Mathf.Min(topLeft.x, bottomRight.x),
                Mathf.Min(topLeft.y, bottomRight.y),
                Mathf.Max(topLeft.x, bottomRight.x),
                Mathf.Max(topLeft.y, bottomRight.y));

            float maxLabelW = 0f;
            for (int i = 0; i < _dropdownLabels.Length; i++)
            {
                maxLabelW = Mathf.Max(maxLabelW, Row.CalcSize(new GUIContent(_dropdownLabels[i] ?? string.Empty)).x);
            }

            const float itemH = 22f;
            Rect popup = ComputeDropdownPopup(anchor, bounds, maxLabelW + 26f, _dropdownOptions.Length, itemH);

            Fill(popup, new Color(0.06f, 0.08f, 0.11f, 0.98f));
            Frame(popup, Accent);

            Event e = Event.current;
            Vector2 mp = e != null ? e.mousePosition : new Vector2(-9999f, -9999f);

            for (int i = 0; i < _dropdownOptions.Length; i++)
            {
                var rowRect = new Rect(popup.x + 2f, popup.y + 2f + i * itemH, Mathf.Max(1f, popup.width - 4f), itemH);
                bool selected = i == _dropdownSelected;
                bool hovered = rowRect.Contains(mp);

                if (hovered) Fill(rowRect, PanelAlt);
                else if (selected) Fill(rowRect, new Color(Accent.r, Accent.g, Accent.b, 0.18f));
                if (selected) Fill(new Rect(rowRect.x, rowRect.y + 2f, 2f, itemH - 4f), Accent);

                GUI.Label(new Rect(rowRect.x + 7f, rowRect.y, Mathf.Max(0f, rowRect.width - 10f), rowRect.height),
                    ElideToWidth(_dropdownLabels[i], Mathf.Max(10f, rowRect.width - 10f), Row), Row);

                if (e != null && e.type == EventType.MouseDown && e.button == 0 && hovered)
                {
                    try { _dropdownEntry.BoxedValue = _dropdownOptions[i]; }
                    catch (Exception ex) { Log.Warn("设置下拉配置失败：" + ex.Message); }
                    CloseDropdown();
                    e.Use();
                    return true;
                }
            }

            if (e != null)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    CloseDropdown();
                    e.Use();
                    return true;
                }
                if (e.type == EventType.MouseDown && !popup.Contains(mp) && !anchor.Contains(mp))
                {
                    CloseDropdown();
                    return false;
                }
                if (popup.Contains(mp)) return true;
            }

            return false;
        }

        internal static Rect ComputeDropdownPopup(Rect anchor, Rect bounds, float desiredWidth, int optionCount, float itemHeight = 22f)
        {
            float maxWidth = Mathf.Max(anchor.width, bounds.width - 12f);
            float width = Mathf.Clamp(Mathf.Max(anchor.width, desiredWidth), anchor.width, maxWidth);
            float height = Mathf.Max(itemHeight, optionCount * itemHeight + 4f);

            float x = Mathf.Clamp(anchor.xMax - width, bounds.x + 4f, Mathf.Max(bounds.x + 4f, bounds.xMax - width - 4f));
            float y = anchor.yMax + 2f;
            if (y + height > bounds.yMax - 4f && anchor.yMin - height - 2f >= bounds.y + 4f)
            {
                y = anchor.yMin - height - 2f;
            }
            y = Mathf.Clamp(y, bounds.y + 4f, Mathf.Max(bounds.y + 4f, bounds.yMax - height - 4f));
            return new Rect(x, y, width, height);
        }
    }
}
