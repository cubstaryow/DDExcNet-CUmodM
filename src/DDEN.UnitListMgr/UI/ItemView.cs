using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.UnitListMgr
{
    internal sealed class ItemView
    {
        private enum ViewTab { Items, Entities, Journal }
        private readonly SpawnService _service;
        private readonly string[] _slots;
        private readonly Action _saveSlots;
        private readonly Func<string> _getArmedId;
        private readonly Func<int> _getArmedCount;
        private readonly Action<string, int> _armEntity;
        private readonly Action _clearArmed;
        private List<string> _all = new List<string>(), _filtered = new List<string>();
        private List<EntityEntry> _allEntities = new List<EntityEntry>(), _filteredEntities = new List<EntityEntry>();
        private ItemSource _sources = ItemSource.All, _entitySources = ItemSource.All;
        private ItemKind _kinds;
        private EntityKind _entityKinds;
        private readonly Dictionary<string, ItemSource> _origins = new Dictionary<string, ItemSource>();
        private readonly Dictionary<string, ItemKind> _types = new Dictionary<string, ItemKind>();
        private int _languageRevision = -1;
        private bool _showFilters;
        private ViewTab _tab = ViewTab.Items;
        private bool _showErrorDetails;
        private Vector2 _errorDetailsScroll;
        private Vector2 _journalScroll, _recordScroll;
        private SpawnRecord _record;
        private string _search = "", _lastSearch, _selected, _error = "";
        private string _entitySearch = "", _lastEntitySearch, _selectedEntity, _entityCount = "1";
        private string _count = "1", _condition = "100", _rounds = "0", _battery = "";
        private bool _hasMag, _editBattery, _editLiquids;
        private ItemDefaults _spec;
        private Vector2 _listScroll, _detailScroll, _entityListScroll, _entityDetailScroll;
        private float _detailHeight = 900, _entityDetailHeight = 700;
        private readonly List<(string Id, string Amount)> _liquids = new List<(string, string)>();
        private string _picker, _pickSearch = "", _lastPickSearch;
        private int _liquidIndex, _pickerRegistryCount;
        private object _pickerRegistry;
        private string[] _pickerIds;
        private (string Id, string Title)[] _visibleChoices;
        private float _nextRefresh, _retryEmptyEntitiesAt;
        private int _knownCount = -1;
        private static string T(string zh, string en) => UnitListPlugin.T(zh, en);
        private static string Number(float value) => value.ToString("0.####", CultureInfo.InvariantCulture);
        private static bool Float(string value, out float result) => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && SpawnRules.Finite(result);
        internal ItemView(SpawnService service, string[] slots, Action saveSlots,
            Func<string> getArmedId, Func<int> getArmedCount, Action<string, int> armEntity, Action clearArmed)
        {
            _service = service;
            _slots = slots;
            _saveSlots = saveSlots;
            _getArmedId = getArmedId;
            _getArmedCount = getArmedCount;
            _armEntity = armEntity;
            _clearArmed = clearArmed;
        }

        internal void Draw(Rect area)
        {
            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 2;
                int count = Item.GlobalItems?.Count ?? 0;
                if (count != _knownCount) Refresh();
            }
            if (_languageRevision != DdenLocalization.Revision)
            {
                _languageRevision = DdenLocalization.Revision;
                _lastSearch = _lastEntitySearch = null;
                _pickerIds = null;
            }
            if (DdenUI.Button(new Rect(area.x, area.y, 92, 28), T("物品", "Items"), _tab == ViewTab.Items)) _tab = ViewTab.Items;
            if (DdenUI.Button(new Rect(area.x + 98, area.y, 120, 28), T("单位 / 生物", "Units & Hostiles"), _tab == ViewTab.Entities))
                _tab = ViewTab.Entities;
            if (DdenUI.Button(new Rect(area.x + 224, area.y, 108, 28), T("生成记录", "Spawn history"), _tab == ViewTab.Journal)) _tab = ViewTab.Journal;
            string armedId = _getArmedId?.Invoke();
            if (!string.IsNullOrWhiteSpace(armedId) && area.width > 480)
            {
                float chipX = area.x + 340;
                float chipW = area.xMax - chipX;
                string chipText = T("已武装：", "Armed: ") + Catalog.EntityName(armedId) + " ×" + (_getArmedCount?.Invoke() ?? 1);
                DdenUI.Fill(new Rect(chipX, area.y, chipW - 56, 28), new Color(0.16f, 0.24f, 0.30f, 0.85f));
                DdenUI.Frame(new Rect(chipX, area.y, chipW - 56, 28), DdenUI.Accent);
                DdenUI.Label(new Rect(chipX + 8, area.y + 3, chipW - 72, 22), DdenUI.ElideToWidth(chipText, chipW - 72), DdenUI.Sub);
                if (DdenUI.Button(new Rect(area.xMax - 52, area.y, 52, 28), T("取消", "Clear"))) _clearArmed?.Invoke();
            }
            area = new Rect(area.x, area.y + 38, area.width, Mathf.Max(40, area.height - 38));
            if (!string.IsNullOrEmpty(_service.Status))
            {
                bool failed = _service.Notice == NoticeKind.Failure;
                ResultNotice.Draw(new Rect(area.x, area.y, area.width - (failed ? 66 : 0), 30), _service.Status, _service.Notice);
                if (failed && DdenUI.Button(new Rect(area.xMax - 60, area.y, 60, 30), T("详情", "Details"), _showErrorDetails)) _showErrorDetails = !_showErrorDetails;
                area = new Rect(area.x, area.y + 38, area.width, Mathf.Max(40, area.height - 38));
                if (failed && _showErrorDetails)
                {
                    var details = new Rect(area.x, area.y, area.width, Mathf.Min(100, area.height * 0.3f));
                    var style = new GUIStyle(DdenUI.Sub) { wordWrap = true };
                    float height = Mathf.Max(details.height, style.CalcHeight(new GUIContent(_service.Status), details.width - 28));
                    _errorDetailsScroll = DdenUI.BeginScrollView(details, _errorDetailsScroll, new Rect(0, 0, details.width - 20, height));
                    try { DdenUI.Label(new Rect(4, 0, details.width - 28, height), _service.Status, style); }
                    finally { DdenUI.EndScrollView(); }
                    area = new Rect(area.x, area.y + details.height + 8, area.width, Mathf.Max(40, area.height - details.height - 8));
                }
            }
            if (_tab == ViewTab.Journal) { DrawJournal(area); return; }
            float leftWidth = Mathf.Max(160, Mathf.Min(area.width * 0.62f, area.width - 290));
            var left = new Rect(area.x, area.y, leftWidth, area.height);
            var right = new Rect(left.xMax + 12, area.y, Mathf.Max(150, area.width - leftWidth - 12), area.height);
            if (_tab == ViewTab.Entities)
            {
                if (_allEntities.Count == 0 && Time.unscaledTime >= _retryEmptyEntitiesAt) RefreshEntities();
                DrawEntityList(left);
                DdenUI.Fill(right, DdenUI.Panel);
                var evp = new Rect(right.x + 8, right.y + 8, right.width - 16, right.height - 16);
                _entityDetailScroll = DdenUI.BeginScrollView(evp, _entityDetailScroll, new Rect(0, 0, evp.width - 20, _entityDetailHeight));
                try { DrawEntityDetail(evp.width - 20); }
                finally { DdenUI.EndScrollView(); }
                return;
            }
            DrawList(left);
            DdenUI.Fill(right, DdenUI.Panel);
            var viewport = new Rect(right.x + 8, right.y + 8, right.width - 16, right.height - 16);
            _detailScroll = DdenUI.BeginScrollView(viewport, _detailScroll, new Rect(0, 0, viewport.width - 20, _detailHeight));
            try { DrawDetail(viewport.width - 20); }
            finally { DdenUI.EndScrollView(); }
        }
        private void RefreshEntities()
        {
            // The registry can still be empty while loading. Avoid Resources.LoadAll on every GUI event.
            _retryEmptyEntitiesAt = Time.unscaledTime + 5f;
            Catalog.RefreshEntities();
            _allEntities = Catalog.Entities();
            _lastEntitySearch = null;
        }
        private void Refresh()
        {
            _pickerIds = null;
            _all = Catalog.Items(); _knownCount = Item.GlobalItems?.Count ?? 0; _lastSearch = null;
            var ccl = Catalog.CclIds(); _origins.Clear(); _types.Clear();
            foreach (string id in _all)
            {
                _origins[id] = ccl.Contains(id) ? ItemSource.Ccl : NativeCatalog.Contains(id) ? ItemSource.Native : ItemSource.Other;
                _types[id] = Catalog.Kind(id);
            }
        }
        private void DrawList(Rect box)
        {
            _search = DdenUI.TextField(new Rect(box.x, box.y, box.width - 128, 27), _search);
            if (DdenUI.Button(new Rect(box.xMax - 122, box.y, 58, 27), T("筛选", "Filters"), _showFilters)) _showFilters = !_showFilters;
            if (DdenUI.Button(new Rect(box.xMax - 58, box.y, 58, 27), T("刷新", "Refresh"))) Refresh();
            float top = box.y + 35;
            if (_lastSearch != _search)
            {
                _lastSearch = _search;
                _filtered = _all.Where(id => ItemFilters.Matches(_origins[id], _types[id], _sources, _kinds)
                    && (id.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0 || Catalog.Name(id).IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                _listScroll = Vector2.zero;
            }
            DdenUI.Label(new Rect(box.x, top, box.width - 85, 22), T("物品 ", "Items ") + _filtered.Count + " / " + _all.Count, DdenUI.Sub);
            if (DdenUI.Button(new Rect(box.xMax - 80, top, 80, 22), T("重置筛选", "Reset filters"))) { _sources = ItemSource.All; _kinds = 0; _search = ""; _lastSearch = null; }
            top += 28;
            var view = new Rect(box.x, top, box.width, Mathf.Max(25, box.yMax - top));
            const float pitch = 78;
            int columns = Mathf.Max(1, (int)((view.width - 20) / 94));
            float cellWidth = (view.width - 20) / columns;
            int rows = Mathf.CeilToInt(_filtered.Count / (float)columns);
            bool gridEnabled = GUI.enabled;
            GUI.enabled = gridEnabled && !_showFilters;
            _listScroll = DdenUI.BeginScrollView(view, _listScroll, new Rect(0, 0, view.width - 20, rows * pitch));
            try
            {
                int firstRow = Mathf.Max(0, (int)(_listScroll.y / pitch));
                int end = Mathf.Min(_filtered.Count, (firstRow + Mathf.CeilToInt(view.height / pitch) + 2) * columns);
                var nameStyle = new GUIStyle(DdenUI.Sub) { alignment = TextAnchor.MiddleCenter };
                for (int i = firstRow * columns; i < end; i++)
                {
                    string id = _filtered[i];
                    var cell = new Rect(i % columns * cellWidth, i / columns * pitch, cellWidth - 4, pitch - 4);
                    bool selected = id == _selected;
                    bool hovered = cell.Contains(Event.current.mousePosition);
                    DdenUI.Fill(cell, selected || hovered ? DdenUI.PanelAlt : DdenUI.Panel);
                    DdenUI.Frame(cell, selected ? DdenUI.Accent : DdenUI.AccentDim);
                    if (selected) DdenUI.Fill(new Rect(cell.x, cell.y, 3, cell.height), DdenUI.Accent);
                    DdenUI.DrawItemIcon(new Rect(cell.center.x - 19, cell.y + 6, 38, 38), id);
                    DdenUI.Label(new Rect(cell.x + 4, cell.y + 49, cell.width - 8, 20), DdenUI.ElideToWidth(Catalog.Name(id), cell.width - 8, nameStyle), nameStyle);
                    DdenUI.Hover(cell, Catalog.Name(id) + "\n" + id);
                    if (GUI.Button(cell, GUIContent.none, GUIStyle.none)) Select(id);
                }
                if (_filtered.Count == 0) DdenUI.Label(new Rect(8, 8, view.width - 30, 55), T("没有符合条件的物品。\n可取消勾选用途，或重置筛选。", "No matching items.\nClear use filters or reset filters."), DdenUI.Sub);
            }
            finally { DdenUI.EndScrollView(); GUI.enabled = gridEnabled; }
            if (_showFilters) DrawFilterPopup(new Rect(box.x, box.y + 34, box.width, Mathf.Min(72 + Mathf.CeilToInt(9f / Mathf.Max(2, (int)((box.width - 20) / 125))) * 27, box.height - 34)));
        }
        private void DrawFilterPopup(Rect area)
        {
            DdenUI.Fill(area, DdenUI.Bg);
            DdenUI.Frame(area, DdenUI.AccentDim);
            var box = new Rect(area.x + 10, area.y + 8, area.width - 20, area.height - 16);
            float top = box.y;
                var sourceLabels = new[] { T("原版", "Vanilla"), T("CCL 注册", "CCL registered"), T("其他 / 未识别", "Other / Unknown") };
                for (int i = 0; i < 3; i++)
                {
                    ItemSource flag = (ItemSource)(1 << i);
                    var row = new Rect(box.x + i * box.width / 3, top, box.width / 3 - 4, 24);
                    bool selected = (_sources & flag) != 0;
                    bool next = DdenUI.CheckBoxLabeled(row, selected, sourceLabels[i]);
                    if (next != selected) { _sources ^= flag; _lastSearch = null; }
                }
                top += 32;
                var kindLabels = new[] { T("容器", "Containers"), T("工具", "Tools"), T("基础材料", "Materials"), T("医疗 / 药物", "Medical / Drugs"), T("食物", "Food"), T("液体", "Liquids"), T("穿戴", "Wearables"), T("功能用品", "Utility"), T("其他", "Other") };
                int filterColumns = Mathf.Max(2, (int)(box.width / 125));
                float filterWidth = box.width / filterColumns;
                for (int i = 0; i < kindLabels.Length; i++)
                {
                    ItemKind flag = (ItemKind)(1 << i);
                    var row = new Rect(box.x + i % filterColumns * filterWidth, top + i / filterColumns * 27, filterWidth - 4, 24);
                    bool selected = (_kinds & flag) != 0;
                    bool next = DdenUI.CheckBoxLabeled(row, selected, kindLabels[i]);
                    if (next != selected) { _kinds ^= flag; _lastSearch = null; }
                }
                top += Mathf.CeilToInt(kindLabels.Length / (float)filterColumns) * 27 + 4;

            if (DdenUI.Button(new Rect(box.x, top, box.width, 24), T("完成筛选", "Done"))) _showFilters = false;
            if (Event.current.type == EventType.MouseDown && !area.Contains(Event.current.mousePosition)
                && Event.current.mousePosition.y > area.y) _showFilters = false;
        }
        private void Select(string id)
        {
            _selected = id; _error = ""; _spec = null; SetPicker(null); _detailScroll = Vector2.zero;
            try { _spec = Catalog.Inspect(id); Reset(); }
            catch (Exception ex) { _error = ex.GetBaseException().Message; }
        }
        private void Reset()
        {
            if (_spec == null) return;
            _condition = Number(_spec.Condition * 100); _rounds = (_spec.Rounds ?? 0).ToString(CultureInfo.InvariantCulture);
            _battery = _spec.Battery ?? ""; _hasMag = _spec.HasMagazine; _editBattery = _editLiquids = false;
            _liquids.Clear();
            foreach (var liquid in _spec.Liquids) _liquids.Add((liquid.Id, Number(liquid.Amount)));
            _error = "";
        }
        private void DrawDetail(float width)
        {
            float y = 0;
            void Label(string text, GUIStyle style = null, float height = 23)
            {
                DdenUI.Label(new Rect(0, y, width, height), text, style ?? DdenUI.Row); y += height + 3;
            }
            void InputRow(string label, ref string text)
            {
                DdenUI.Label(new Rect(0, y, width * 0.5f, 25), label, DdenUI.Row);
                text = DdenUI.TextField(new Rect(width * 0.52f, y, width * 0.48f, 25), text); y += 31;
            }
            Label(T("物品工具", "Item tools"), DdenUI.Title);
            if (_selected == null) { Label(T("点击左侧物品查看默认属性。", "Select an item to inspect its defaults.")); return; }
            if (_spec == null) { Label(_selected); Label(_error, DdenUI.Sub, 60); return; }
            DdenUI.DrawItemIcon(new Rect(0, y, 54, 54), _selected);
            DdenUI.Label(new Rect(64, y, width - 64, 28), _spec.Name, DdenUI.Title);
            DdenUI.Label(new Rect(64, y + 28, width - 64, 22), _selected, DdenUI.Sub); y += 65;
            Label(T("默认属性", "Default properties"), DdenUI.Title);
            Label(T("耐久 / 电量：", "Condition / charge: ") + Number(_spec.Condition * 100) + "%", DdenUI.Sub);
            if (_spec.Rounds.HasValue) Label(T("默认弹药：", "Default rounds: ") + _spec.Rounds + " / " + _spec.MaxRounds, DdenUI.Sub);
            if (_spec.HasGun) Label(T("默认枪械：无弹夹，枪膛为空", "Default gun: no magazine, empty chamber"), DdenUI.Sub);
            if (_spec.HasBattery) Label(T("默认电池：", "Default battery: ") + (string.IsNullOrEmpty(_spec.Battery) ? T("无", "None") : Catalog.Name(_spec.Battery)), DdenUI.Sub);
            if (_spec.Capacity > 0)
            {
                Label(T("液体容量：", "Liquid capacity: ") + Number(_spec.Capacity), DdenUI.Sub);
                Label(T("默认内容物：", "Default contents: ") + (_spec.Liquids.Count == 0 ? T("空", "Empty")
                    : string.Join(" + ", _spec.Liquids.Select(x => Catalog.LiquidName(x.Id) + " " + Number(x.Amount)))), DdenUI.Sub, 46);
            }
            y += 5;
            if (DdenUI.Button(new Rect(0, y, width, 25), T("恢复默认属性", "Reset properties to defaults"))) Reset(); y += 34;
            InputRow(T("生成数量（1–20）", "Count (1–20)"), ref _count);
            if (_spec.Capacity <= 0) InputRow(T(_spec.HasBattery ? "电量（%）" : "耐久（%）", _spec.HasBattery ? "Charge (%)" : "Condition (%)"), ref _condition);
            if (_spec.Rounds.HasValue) InputRow(T("子弹数", "Rounds"), ref _rounds);
            if (_spec.HasGun && _spec.UsesMagazine)
            {
                _hasMag = DdenUI.CheckBoxLabeled(new Rect(0, y, width, 24), _hasMag, T("安装弹夹", "Install magazine")); y += 30;
            }
            if (_spec.HasBattery)
            {
                _editBattery = DdenUI.CheckBoxLabeled(new Rect(0, y, width, 24), _editBattery, T("自定义电池种类", "Override battery type")); y += 30;
                if (_editBattery)
                {
                    if (DdenUI.Button(new Rect(0, y, width, 25), string.IsNullOrEmpty(_battery) ? T("无电池", "No battery") : Catalog.Name(_battery)))
                        SetPicker("battery");
                    y += 31;
                }
            }
            if (_spec.Capacity > 0)
            {
                _editLiquids = DdenUI.CheckBoxLabeled(new Rect(0, y, width, 24), _editLiquids, T("编辑液体混合物", "Edit liquid mixture")); y += 30;
                if (_editLiquids)
                {
                    for (int i = 0; i < _liquids.Count; i++)
                    {
                        var entry = _liquids[i];
                        if (DdenUI.Button(new Rect(0, y, width * 0.55f, 25), Catalog.LiquidName(entry.Id))) SetPicker("liquid", i);
                        string value = DdenUI.TextField(new Rect(width * 0.57f, y, width * 0.32f - 5, 25), entry.Amount);
                        _liquids[i] = (entry.Id, value);
                        if (DdenUI.Button(new Rect(width * 0.89f, y, width * 0.11f, 25), "×")) { _liquids.RemoveAt(i); SetPicker(null); i--; }
                        y += 31;
                    }
                    if (_liquids.Count < SpawnRules.MaxLiquids && DdenUI.Button(new Rect(0, y, width, 25), T("添加液体", "Add liquid")))
                    {
                        string id = Catalog.LiquidIds().FirstOrDefault();
                        if (id != null) _liquids.Add((id, "1"));
                    }
                    y += 31;
                    Label(T("留空即为空容器；总量不得超过容量。", "Empty list means empty container; total must fit capacity."), DdenUI.Sub, 38);
                }
            }
            if (_picker != null) DrawPicker(width, ref y);
            y += 6;
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && _service.CanSubmit && SpawnService.LocalBody != null;
            try
            {
                float half = (width - 6) * 0.5f;
                if (DdenUI.Button(new Rect(0, y, half, 34), T("直接给予自身", "Give to self"), true)) Generate(true);
                if (DdenUI.Button(new Rect(half + 6, y, half, 34), T("生成到身旁", "Spawn nearby"))) Generate(false);
            }
            finally { GUI.enabled = enabled; }
            y += 41;
            if (SpawnService.IsGuest && !_service.GuestChannelReady) Label(T("客机生成所需的 CCL 请求通道尚不可用。", "The CCL request channel required for guest spawning is unavailable."), DdenUI.Sub, 42);
            if (SpawnService.MultiplayerActive) Label(T("多人：须开启主机作弊；客机另须允许客机作弊。", "MP: host cheats required; guests also need client cheats."), DdenUI.Sub, 42);

            Label(T("快捷轮盘 · 按住 ", "Quick wheel · hold ") + UnitListPlugin.QuickKeyLabel, DdenUI.Title, 27);
            Label(T("只使用默认属性，在鼠标位置生成；中心 / Esc 取消。", "Default properties only; spawns at cursor. Center / Esc cancels."), DdenUI.Sub, 42);
            for (int i = 0; i < 8; i++)
            {
                string slotLabel = FormatSlotLabel(i);
                if (DdenUI.Button(new Rect(0, y, width - 33, 25), slotLabel)) { _slots[i] = SpawnRules.EncodeSlot(_selected, false); _saveSlots(); }
                if (DdenUI.Button(new Rect(width - 28, y, 28, 25), "×")) { _slots[i] = ""; _saveSlots(); }
                y += 31;
            }
            _detailHeight = y + 10;
        }
        private string FormatSlotLabel(int index)
        {
            if (!SpawnRules.ParseSlot(_slots[index], out bool isEntity, out string targetId))
                return (index + 1) + "  " + T("空槽 · 点击分配当前", "Empty · assign selected");
            string prefix = "";
            if (isEntity)
            {
                var kind = Catalog.TryGetEntity(targetId, out var e) ? e.Kind : EntityKind.Unit;
                prefix = kind == EntityKind.Hostile ? T("[敌] ", "[H] ")
                    : kind == EntityKind.Hazard ? T("[陷] ", "[T] ")
                    : T("[单] ", "[U] ");
            }
            return (index + 1) + "  " + prefix + Catalog.DisplayName(targetId, isEntity);
        }
        private static Color EntityAccent(EntityKind kind) =>
            kind == EntityKind.Hostile ? new Color(0.92f, 0.34f, 0.30f)
            : kind == EntityKind.Hazard ? new Color(0.96f, 0.68f, 0.26f)
            : new Color(0.48f, 0.78f, 0.96f);
        private static string EntityKindLabel(EntityKind kind) =>
            kind == EntityKind.Hostile ? T("敌对目标", "Hostile")
            : kind == EntityKind.Hazard ? T("陷阱炮台", "Hazard")
            : T("单位建筑", "Unit");
        private void DrawEntityList(Rect box)
        {
            _entitySearch = DdenUI.TextField(new Rect(box.x, box.y, box.width - 64, 27), _entitySearch);
            if (DdenUI.Button(new Rect(box.xMax - 58, box.y, 58, 27), T("刷新", "Refresh"))) RefreshEntities();
            float top = box.y + 34;
            float btnW = (box.width - 12) * 0.25f;
            if (DdenUI.Button(new Rect(box.x, top, btnW, 24), T("全部", "All"), _entityKinds == 0)) { _entityKinds = 0; _lastEntitySearch = null; }
            if (DdenUI.Button(new Rect(box.x + (btnW + 4), top, btnW, 24), T("敌对目标", "Hostile"), _entityKinds == EntityKind.Hostile)) { _entityKinds = EntityKind.Hostile; _lastEntitySearch = null; }
            if (DdenUI.Button(new Rect(box.x + (btnW + 4) * 2, top, btnW, 24), T("陷阱炮台", "Hazard"), _entityKinds == EntityKind.Hazard)) { _entityKinds = EntityKind.Hazard; _lastEntitySearch = null; }
            if (DdenUI.Button(new Rect(box.x + (btnW + 4) * 3, top, btnW, 24), T("单位建筑", "Unit"), _entityKinds == EntityKind.Unit)) { _entityKinds = EntityKind.Unit; _lastEntitySearch = null; }
            top += 30;
            bool srcNat = (_entitySources & ItemSource.Native) != 0;
            bool nextNat = DdenUI.CheckBoxLabeled(new Rect(box.x, top, 86, 22), srcNat, T("原版", "Vanilla"));
            if (nextNat != srcNat) { _entitySources ^= ItemSource.Native; _lastEntitySearch = null; }
            bool srcCcl = (_entitySources & ItemSource.Ccl) != 0;
            bool nextCcl = DdenUI.CheckBoxLabeled(new Rect(box.x + 90, top, 92, 22), srcCcl, T("CCL 模组", "CCL"));
            if (nextCcl != srcCcl) { _entitySources ^= ItemSource.Ccl; _lastEntitySearch = null; }
            if (_lastEntitySearch != _entitySearch)
            {
                _lastEntitySearch = _entitySearch;
                _filteredEntities = _allEntities.Where(e =>
                    EntityFilters.Matches(e.Source, e.Kind, _entitySources, _entityKinds)
                    && (e.Id.IndexOf(_entitySearch, StringComparison.OrdinalIgnoreCase) >= 0
                        || e.Name.IndexOf(_entitySearch, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
                _entityListScroll = Vector2.zero;
            }
            DdenUI.Label(new Rect(box.x + 190, top, box.width - 190, 22), _filteredEntities.Count + " / " + _allEntities.Count, DdenUI.Sub);
            top += 28;
            var view = new Rect(box.x, top, box.width, Mathf.Max(25, box.yMax - top));
            const float pitch = 78;
            int columns = Mathf.Max(1, (int)((view.width - 20) / 94));
            float cellWidth = (view.width - 20) / columns;
            int rows = Mathf.CeilToInt(_filteredEntities.Count / (float)columns);
            _entityListScroll = DdenUI.BeginScrollView(view, _entityListScroll, new Rect(0, 0, view.width - 20, rows * pitch));
            try
            {
                int firstRow = Mathf.Max(0, (int)(_entityListScroll.y / pitch));
                int end = Mathf.Min(_filteredEntities.Count, (firstRow + Mathf.CeilToInt(view.height / pitch) + 2) * columns);
                var nameStyle = new GUIStyle(DdenUI.Sub) { alignment = TextAnchor.MiddleCenter };
                for (int i = firstRow * columns; i < end; i++)
                {
                    var e = _filteredEntities[i];
                    var cell = new Rect(i % columns * cellWidth, i / columns * pitch, cellWidth - 4, pitch - 4);
                    bool selected = string.Equals(e.Id, _selectedEntity, StringComparison.OrdinalIgnoreCase);
                    bool hovered = cell.Contains(Event.current.mousePosition);
                    Color accent = EntityAccent(e.Kind);
                    DdenUI.Fill(cell, selected || hovered ? DdenUI.PanelAlt : DdenUI.Panel);
                    DdenUI.Frame(cell, selected ? accent : DdenUI.AccentDim);
                    DdenUI.Fill(new Rect(cell.x, cell.y, selected ? 4 : 2, cell.height), accent);
                    Catalog.DrawIcon(new Rect(cell.center.x - 19, cell.y + 6, 38, 38), e.Id, true);
                    DdenUI.Label(new Rect(cell.x + 4, cell.y + 49, cell.width - 8, 20), DdenUI.ElideToWidth(e.Name, cell.width - 8, nameStyle), nameStyle);
                    DdenUI.Hover(cell, $"{e.Name}\n{e.Id} · {EntityKindLabel(e.Kind)} · HP {Number(e.Health)}");
                    if (GUI.Button(cell, GUIContent.none, GUIStyle.none)) { _selectedEntity = e.Id; _entityDetailScroll = Vector2.zero; }
                }
                if (_filteredEntities.Count == 0)
                    DdenUI.Label(new Rect(8, 8, view.width - 30, 48), T("没有符合条件的单位或敌对目标。", "No matching units or hostiles."), DdenUI.Sub);
            }
            finally { DdenUI.EndScrollView(); }
        }
        private void DrawEntityDetail(float width)
        {
            float y = 0;
            void Label(string text, GUIStyle style = null, float height = 23)
            {
                DdenUI.Label(new Rect(0, y, width, height), text, style ?? DdenUI.Row); y += height + 3;
            }
            Label(T("单位 / 敌对生成", "Unit & Hostile Spawner"), DdenUI.Title);
            if (string.IsNullOrWhiteSpace(_selectedEntity) || !Catalog.TryGetEntity(_selectedEntity, out var e))
            {
                Label(T("点击左侧单位或敌对目标，武装到快捷键后可在鼠标位置生成。", "Select a unit or hostile on the left to arm it for cursor spawning."), DdenUI.Sub, 44);
                return;
            }
            Catalog.DrawIcon(new Rect(0, y, 54, 54), e.Id, true);
            DdenUI.Label(new Rect(64, y, width - 64, 28), e.Name, DdenUI.Title);
            DdenUI.Label(new Rect(64, y + 28, width - 64, 22), e.Id, DdenUI.Sub);
            y += 64;
            Label(T("类型：", "Type: ") + EntityKindLabel(e.Kind) + " · " + (e.Source == ItemSource.Ccl ? "CCL" : T("原版", "Vanilla")), DdenUI.Sub);
            Label(T("生命值：", "HP: ") + (e.Indestructible ? T("无敌", "Indestructible") : Number(e.Health))
                + (e.RequireGround ? T(" · 需贴地", " · Ground") : ""), DdenUI.Sub);
            if (!string.IsNullOrWhiteSpace(e.Description))
            {
                var descStyle = new GUIStyle(DdenUI.Sub) { wordWrap = true };
                float dh = Mathf.Min(90, descStyle.CalcHeight(new GUIContent(e.Description), width));
                DdenUI.Label(new Rect(0, y, width, dh), e.Description, descStyle);
                y += dh + 6;
            }
            DdenUI.Label(new Rect(0, y, width * 0.55f, 25), T("单次生成数量（1–5）", "Spawn count (1–5)"), DdenUI.Row);
            _entityCount = DdenUI.TextField(new Rect(width * 0.57f, y, width * 0.43f, 25), _entityCount);
            y += 33;
            int parsedCount = int.TryParse(_entityCount, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)
                ? Math.Max(1, Math.Min(SpawnRules.MaxEntityCount, c)) : 1;
            bool isThisArmed = string.Equals(_getArmedId?.Invoke(), e.Id, StringComparison.OrdinalIgnoreCase)
                && (_getArmedCount?.Invoke() ?? 1) == parsedCount;
            if (isThisArmed)
            {
                if (DdenUI.Button(new Rect(0, y, width, 34), T($"已武装 · 点击恢复 {UnitListPlugin.QuickKeyLabel} 轮盘", $"Armed · Click to restore {UnitListPlugin.QuickKeyLabel} wheel"), true))
                    _clearArmed?.Invoke();
            }
            else
            {
                if (DdenUI.Button(new Rect(0, y, width, 34), T($"设为 {UnitListPlugin.QuickKeyLabel} 鼠标生成目标", $"Arm for {UnitListPlugin.QuickKeyLabel} cursor spawn"), true))
                    _armEntity?.Invoke(e.Id, parsedCount);
            }
            y += 40;
            Label(T($"关闭面板后直接按 {UnitListPlugin.QuickKeyLabel} 在鼠标处生成；按 Ctrl+{UnitListPlugin.QuickKeyLabel} 可随时切回九宫格轮盘。",
                $"After closing, press {UnitListPlugin.QuickKeyLabel} to spawn at cursor; press Ctrl+{UnitListPlugin.QuickKeyLabel} anytime to restore the wheel."), DdenUI.Sub, 44);
            if (SpawnService.MultiplayerActive)
                Label(T("多人：须开启主机作弊；客机另须允许客机作弊。", "MP: host cheats required; guests also need client cheats."), DdenUI.Sub, 38);

            Label(T("也可加入快捷轮盘 · 按住 ", "Or assign to quick wheel · hold ") + UnitListPlugin.QuickKeyLabel, DdenUI.Title, 27);
            for (int i = 0; i < 8; i++)
            {
                if (DdenUI.Button(new Rect(0, y, width - 33, 25), FormatSlotLabel(i))) { _slots[i] = SpawnRules.EncodeSlot(e.Id, true); _saveSlots(); }
                if (DdenUI.Button(new Rect(width - 28, y, 28, 25), "×")) { _slots[i] = ""; _saveSlots(); }
                y += 31;
            }
            _entityDetailHeight = y + 10;
        }
        private void SetPicker(string picker, int index = 0)
        {
            _picker = picker;
            _liquidIndex = index;
            _pickSearch = "";
            _pickerIds = null;
            _pickerRegistry = null;
            _visibleChoices = null;
        }

        private string ChoiceName(string id) => _picker == "battery" ? Catalog.Name(id) : Catalog.LiquidName(id);

        private void DrawPicker(float width, ref float y)
        {
            _pickSearch = DdenUI.TextField(new Rect(0, y, width - 60, 25), _pickSearch);
            if (DdenUI.Button(new Rect(width - 55, y, 55, 25), T("关闭", "Close"))) SetPicker(null);
            y += 31;
            if (_picker == null) return;
            bool battery = _picker == "battery";
            object registry = battery ? Item.GlobalItems : global::Liquids.Registry;
            int count = (battery ? Item.GlobalItems?.Count : global::Liquids.Registry?.Count) ?? 0;
            if (_pickerIds == null || _pickerRegistryCount != count || !ReferenceEquals(_pickerRegistry, registry))
            {
                _pickerIds = battery
                    ? Catalog.Batteries().Where(id => ((BatteryInfo)Item.GlobalItems[id]).maxCharge <= _spec.BatteryLimit).Prepend("").ToArray()
                    : Catalog.LiquidIds().ToArray();
                _pickerRegistryCount = count;
                _pickerRegistry = registry;
                _lastPickSearch = null;
            }
            if (_lastPickSearch != _pickSearch)
            {
                _visibleChoices = _pickerIds.Where(id => id.IndexOf(_pickSearch, StringComparison.OrdinalIgnoreCase) >= 0
                        || ChoiceName(id).IndexOf(_pickSearch, StringComparison.OrdinalIgnoreCase) >= 0)
                    .Take(24).Select(id => (id, id.Length == 0 ? T("无电池", "No battery") : ChoiceName(id) + " · " + id)).ToArray();
                _lastPickSearch = _pickSearch;
            }
            foreach (var (id, title) in _visibleChoices)
            {
                if (DdenUI.Button(new Rect(0, y, width, 24), title))
                {
                    if (_picker == "battery") _battery = id;
                    else if (_liquidIndex >= 0 && _liquidIndex < _liquids.Count) _liquids[_liquidIndex] = (id, _liquids[_liquidIndex].Amount);
                    SetPicker(null); y += 29; break;
                }
                y += 29;
            }
        }
        private void DrawJournal(Rect area)
        {
            var records = _service.Journal.Records;
            DdenUI.Label(new Rect(area.x, area.y, area.width - 90, 24), T("仅内存 · 主机记录全员 · 最多 500 条", "Memory only · host records all players · 500 entries") + " · " + records.Count, DdenUI.Sub);
            if (DdenUI.Button(new Rect(area.xMax - 78, area.y, 78, 24), T("清空记录", "Clear"))) { _service.Journal.Clear(); _record = null; }
            float detailsHeight = _record == null ? 0 : Mathf.Min(160, area.height * 0.4f);
            var view = new Rect(area.x, area.y + 30, area.width, Mathf.Max(40, area.height - 30 - detailsHeight));
            const float rowHeight = 55;
            _journalScroll = DdenUI.BeginScrollView(view, _journalScroll, new Rect(0, 0, view.width - 20, records.Count * rowHeight));
            try
            {
                int first = Mathf.Max(0, (int)(_journalScroll.y / rowHeight));
                int end = Mathf.Min(records.Count, first + Mathf.CeilToInt(view.height / rowHeight) + 2);
                for (int i = first; i < end; i++)
                {
                    var record = records[records.Count - 1 - i];
                    var row = new Rect(0, i * rowHeight, view.width - 20, rowHeight - 4);
                    DdenUI.Fill(row, ReferenceEquals(record, _record) ? DdenUI.PanelAlt : DdenUI.Panel);
                    DdenUI.Fill(new Rect(row.x, row.y, 3, row.height), record.Success ? new Color(0.3f, 0.8f, 0.5f) : DdenUI.Warn);
                    string line = record.Time.ToString("HH:mm:ss") + " · " + record.Player + " · " + record.ItemName + " · " + record.Created + "/" + record.Requested;
                    DdenUI.Label(new Rect(10, row.y + 3, row.width - 18, 23), DdenUI.ElideToWidth(line, row.width - 18), DdenUI.Row);
                    string result = record.Success ? T("成功", "Success") : T("失败 / 未完成：", "Failed / incomplete: ") + record.Detail;
                    DdenUI.Label(new Rect(10, row.y + 26, row.width - 18, 20), DdenUI.ElideToWidth(result, row.width - 18, DdenUI.Sub), DdenUI.Sub);
                    if (GUI.Button(row, GUIContent.none, GUIStyle.none)) { _record = record; _recordScroll = Vector2.zero; }
                }
            }
            finally { DdenUI.EndScrollView(); }
            if (_record == null) return;
            var details = new Rect(area.x, area.yMax - detailsHeight + 5, area.width, detailsHeight - 5);
            string text = _record.Time.ToString("yyyy-MM-dd HH:mm:ss") + " · " + _record.Player + " (#" + _record.Sender + ")\n"
                + _record.ItemName + " [" + _record.ItemId + "] · " + _record.Created + "/" + _record.Requested + " · " + _record.Mode + " (" + Number(_record.X) + ", " + Number(_record.Y) + ")\n"
                + _record.Detail + "\n" + _record.Parameters;
            var style = new GUIStyle(DdenUI.Sub) { wordWrap = true };
            float height = Mathf.Max(details.height, style.CalcHeight(new GUIContent(text), details.width - 28));
            _recordScroll = DdenUI.BeginScrollView(details, _recordScroll, new Rect(0, 0, details.width - 20, height));
            try { DdenUI.Label(new Rect(4, 0, details.width - 28, height), text, style); }
            finally { DdenUI.EndScrollView(); }
        }
        private void Generate(bool giveToSelf)
        {
            _error = "";
            var request = new SpawnRequest { RequestId = Guid.NewGuid().ToString("N"), ItemId = _selected, GiveToSelf = giveToSelf };
            if (!int.TryParse(_count, NumberStyles.Integer, CultureInfo.InvariantCulture, out request.Count)) { _error = T("数量需要整数。", "Count must be an integer."); _service.ShowFailure(_error); return; }
            if (_spec.Capacity <= 0)
            {
                if (!Float(_condition, out float percent)) { _error = T("耐久 / 电量无效。", "Invalid condition / charge."); _service.ShowFailure(_error); return; }
                if (Math.Abs(percent - _spec.Condition * 100) > 0.0001f) request.Condition = percent / 100;
            }
            if (_spec.Rounds.HasValue)
            {
                if (!int.TryParse(_rounds, out int rounds)) { _error = T("子弹数需要整数。", "Rounds must be an integer."); _service.ShowFailure(_error); return; }
                if (rounds != _spec.Rounds) request.Rounds = rounds;
            }
            if (_spec.HasGun && _spec.UsesMagazine && _hasMag != _spec.HasMagazine) request.HasMagazine = _hasMag;
            if (_editBattery) request.Battery = _battery;
            if (_editLiquids)
            {
                request.Liquids = new List<LiquidAmount>();
                foreach (var entry in _liquids)
                {
                    if (!Float(entry.Amount, out float amount)) { _error = T("液体数量无效。", "Invalid liquid amount."); _service.ShowFailure(_error); return; }
                    request.Liquids.Add(new LiquidAmount { Id = entry.Id, Amount = amount });
                }
            }
            _service.Submit(request);
        }
    }
}
