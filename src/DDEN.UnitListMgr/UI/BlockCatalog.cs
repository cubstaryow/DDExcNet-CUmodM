using System;
using DDEN.Shared;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DDEN.UnitListMgr
{
    public sealed partial class UnitListPlugin
    {
        private bool _showBlocks, _panelWasVisible;
        private ushort _block;
        private string _blockSearch = "";
        private Vector2 _blockScroll;
        private readonly string[] _blockNames = new string[39];
        private WorldGeneration _catalogWorld;
        private int _catalogRevision = -1;

        private void DrawCatalog(Rect area)
        {
            float half = (area.width - 6) / 2;
            if (DdenUI.Button(new Rect(area.x, area.y, half, 27), T("物品与单位", "Items and entities"), !_showBlocks))
                _showBlocks = false;
            if (DdenUI.Button(new Rect(area.x + half + 6, area.y, half, 27), T("物块放置", "Terrain blocks"), _showBlocks))
                _showBlocks = true;
            area.yMin += 33;
            if (!_showBlocks) { _view.Draw(area); return; }
            var world = WorldGeneration.world;
            if (world == null || !world.worldExists || world.generatingWorld || world.tiles == null)
            {
                GUI.Label(area, T("请先进入游戏世界。", "Enter a world first."), DdenUI.Wrap);
                return;
            }
            if (_catalogWorld != world || _catalogRevision != DdenLocalization.Revision)
            {
                _catalogWorld = world;
                _catalogRevision = DdenLocalization.Revision;
                Array.Clear(_blockNames, 0, _blockNames.Length);
            }
            GUI.Label(new Rect(area.x, area.y, area.width, 42),
                T($"按名称或 ID 搜索。选中后关闭面板，按 {QuickKeyLabel} 放置一格，Esc 取消。",
                  $"Search by name or ID. Close the panel, press {QuickKeyLabel} to place one block. Esc cancels."), DdenUI.Wrap);
            area.yMin += 44;
            string query = DdenUI.TextField(new Rect(area.x, area.y, area.width - 110, 27), _blockSearch);
            if (query != _blockSearch) { _blockSearch = query; _blockScroll = default; }
            if (DdenUI.Button(new Rect(area.xMax - 104, area.y, 104, 27), T("取消放置", "Cancel"))) ClearArmed();
            area.yMin += 34;
            if (area.height <= 0) return;
            int rows = 0;
            for (ushort id = 1; id < _blockNames.Length && id < world.tiles.Length; id++)
            {
                if (!BlockRules.Allowed(id) || world.tiles[id] == null) continue;
                _blockNames[id] ??= "#" + id + "   " + world.GetBlockInfo(id).name;
                if (_blockNames[id].IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) rows++;
            }
            float width = area.width - 20;
            _blockScroll = DdenUI.BeginScrollView(area, _blockScroll, new Rect(0, 0, width, rows * 34));
            try
            {
                float y = 0;
                for (ushort id = 1; id < _blockNames.Length && id < world.tiles.Length; id++)
                {
                    string label = _blockNames[id];
                    if (label == null || label.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (world.tiles[id] is Tile tile && tile.sprite != null)
                        DdenUI.DrawSprite(new Rect(0, y, 28, 28), tile.sprite);
                    if (DdenUI.Button(new Rect(34, y, width - 34, 29), label, _block == id))
                    {
                        ClearArmed();
                        _block = id;
                    }
                    y += 34;
                }
            }
            finally { DdenUI.EndScrollView(); }
        }

        private void DrawBlockPreview()
        {
            if (Event.current.type != EventType.Repaint || !Application.isFocused || PauseHandler.paused) return;
            var camera = Camera.main;
            var world = WorldGeneration.world;
            if (camera == null || !camera.orthographic || world == null || !world.worldExists || world.generatingWorld) return;
            Vector2 point = camera.ScreenToWorldPoint(Input.mousePosition);
            bool valid = BlockPlacement.Target(world, point, _block, out var cell)
                && (point - (Vector2)SpawnService.LocalBody.transform.position).sqrMagnitude <= 3600
                && _service.CanSubmit && !UIUtil.IsPointerOverUIElement();
            var center = camera.WorldToScreenPoint(world.BlockToWorldPos(cell));
            float size = camera.pixelHeight / (2f * camera.orthographicSize);
            var rect = new Rect(center.x - size / 2, Screen.height - center.y - size / 2, size, size);
            var tint = valid ? Color.green : Color.red;
            DdenUI.Fill(rect, new Color(tint.r, tint.g, tint.b, .22f));
            DdenUI.Frame(rect, tint, 2);
            GUI.Label(new Rect(0, 14, Screen.width, 32), $"{_blockNames[_block]}   ·   {QuickKeyLabel} {T("放置", "Place")}   ·   Esc {T("取消", "Cancel")}", DdenUI.Center);
        }
    }
}
