using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DDEN.SaveEditor
{
    internal sealed partial class SaveDocument
    {
        private JObject _baseline;
        private string _sourceHash;
        internal IEnumerable<FieldRow> EditableRows => Rows.Concat(Limbs.SelectMany(l => l.Rows))
            .Concat(Items.SelectMany(i => new[] { i.Condition, i.Favourited, i.Label }.Concat(i.PropertyRows))).Where(r => r != null);
        private void SessionLoaded(string hash)
        { _baseline = (JObject)Doc.DeepClone(); _sourceHash = hash; }
        internal List<SaveChange> Changes() => _baseline == null || Doc == null ? new List<SaveChange>() : SaveChanges.Compare(_baseline, Doc);
        internal bool ValidateForSave()
        {
            var invalid = EditableRows.FirstOrDefault(r => !string.IsNullOrEmpty(r.Error));
            if (invalid != null) { SetStatus("请先修正无效输入：" + EditorLabels.Field(invalid), true); return false; }
            string propertyError = ValidateItemProperties();
            if (propertyError != null) { SetStatus(propertyError, true); return false; }
            return true;
        }
        internal void DiscardChanges()
        {
            if (_baseline == null) return;
            Doc = (JObject)_baseline.DeepClone(); Dirty = false; Rebuild();
            SetStatus("已撤销本次尚未保存的修改。", false);
        }
    }
}
