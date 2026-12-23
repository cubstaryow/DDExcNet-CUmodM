using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using UnityEngine;

namespace DDEN.Shared
{
    public static partial class DdenUI
    {
        // IMGUI redraws several times per frame. Only the focused entry owns a draft.
        private static ConfigEntryBase _numberEntry;
        private static string _numberDraft;

        public static void ConfigNumberField(Rect field, ConfigEntryBase entry, object value)
        {
            string control = "dden.number." + RuntimeHelpers.GetHashCode(entry);
            bool editing = ReferenceEquals(_numberEntry, entry);
            string before = editing && GUI.GetNameOfFocusedControl() == control
                ? _numberDraft
                : value is float f ? f.ToString("0.###", CultureInfo.InvariantCulture)
                : ((int)value).ToString(CultureInfo.InvariantCulture);

            GUI.SetNextControlName(control);
            string text = TextField(field, before);
            if (GUI.GetNameOfFocusedControl() == control)
            {
                _numberEntry = entry;
                _numberDraft = text;
            }
            else if (editing)
            {
                _numberEntry = null;
                _numberDraft = null;
            }

            // Never write a formatted or incomplete value back on repaint.
            if (text == before) return;
            if (value is int integer)
            {
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int next)
                    && next != integer) entry.BoxedValue = next;
            }
            else if ((float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                || float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out number))
                && !float.IsNaN(number) && !float.IsInfinity(number) && number != (float)value)
                entry.BoxedValue = number;
        }
    }
}
