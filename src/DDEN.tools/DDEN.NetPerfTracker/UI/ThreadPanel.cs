using System;
using DDEN.NetPerfTracker.Core;
using DDEN.Shared;
using UnityEngine;
namespace DDEN.NetPerfTracker
{
    internal sealed partial class ThreadControls
    {
        private const float CardGap = 12, CardPadding = 14, ControlHeight = 28;
        private GUIStyle _cardTitle, _buttonText;
        private Vector2 _cardsScroll;
        private sealed class PanelCard
        {
            internal int Kind;
            internal string Title, Status, Details, Problem, Help;
            internal bool Active;
            internal Rect Bounds;
            internal float TitleHeight, StatusHeight, DetailsHeight, ProblemHeight, ControlsHeight;
        }
        public void DrawPage(Rect area)
        {
            if (area.width <= 0 || area.height <= 0) return;
            if (_cardTitle == null) _cardTitle = new GUIStyle(DdenUI.Title) { wordWrap = true };
            if (_buttonText == null) _buttonText = new GUIStyle(DdenUI.Center) { wordWrap = true };
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= _interceptionVisibleUntil) _bootstrap.Refresh();
            _interceptionVisibleUntil = now + .5;
            if (!ModuleEnabled || !_bootstrap.Mode.HasValue) _showInterception = false;
            if (_showInterception) { DrawInterceptionDirectory(area); return; }
            float width = Mathf.Max(1, area.width - 18);
            float titleHeight = TextHeight(DisplayName + " · " + Version, width, _cardTitle);
            float summaryHeight = TextHeight(Summary, width);
            string masterText = ModuleEnabled ? L("总开关：已启用") : L("总开关：已关闭");
            float masterHeight = ButtonHeight(masterText, width);
            float headerHeight = titleHeight + summaryHeight + masterHeight + 26;
            var card = InterceptionCard();
            MeasureCard(card, width);
            float height = CardPadding * 2 + card.TitleHeight + 7 + card.StatusHeight + 10
                + card.ControlsHeight + 10 + card.DetailsHeight + card.ProblemHeight;
            card.Bounds = new Rect(0, headerHeight, width, height);
            float threadY = headerHeight + height + CardGap;
            string summary = ThreadSummary();
            float bodyHeight = Mathf.Max(204, 54 + TextHeight(_sampler?.Snapshot.Error ?? "", width - CardPadding * 2));
            float threadHeight = TextHeight(L("线程观察"), width - CardPadding * 2, _cardTitle)
                + TextHeight(summary, width - CardPadding * 2) + CardPadding * 2 + 15
                + ControlHeight * 2 + 6 + (_observe.Value ? bodyHeight + 10 : 0);
            _cardsScroll = DdenUI.BeginScrollView(area, _cardsScroll, new Rect(0, 0, width, threadY + threadHeight + 8));
            try
            {
                GUI.Label(new Rect(0, 0, width, titleHeight), DisplayName + " · " + Version, _cardTitle);
                if (PanelButton(new Rect(0, titleHeight + 8, width, masterHeight), masterText, ModuleEnabled)) _enabled.Value = !ModuleEnabled;
                GUI.Label(new Rect(0, titleHeight + masterHeight + 16, width, summaryHeight), Summary, DdenUI.Wrap);
                DrawCard(card);
                DrawThreadCard(new Rect(0, threadY, width, threadHeight), summary, bodyHeight);
            }
            finally { DdenUI.EndScrollView(); }
        }
        private static float TextHeight(string text, float width, GUIStyle style = null)
        { return Mathf.Ceil((style ?? DdenUI.Wrap).CalcHeight(new GUIContent(text ?? ""), Mathf.Max(1, width))); }
        private bool PanelButton(Rect rect, string text, bool active = false)
        {
            bool clicked = DdenUI.Button(rect, "", active);
            GUI.Label(new Rect(rect.x + 4, rect.y + 3, Mathf.Max(1, rect.width - 8), rect.height - 6), text, _buttonText);
            DdenUI.Hover(rect, text);
            return clicked;
        }
        private float ButtonHeight(string text, float width) => Mathf.Max(ControlHeight, TextHeight(text, width - 8, _buttonText) + 6);
        private string SwitchLabel(string name, bool enabled) => L(name) + ": " + L(enabled ? "已启用" : "已关闭");
        private string DetailsLabel(bool expanded) => L(expanded ? "收起明细" : "展开明细");
        private void MeasureCard(PanelCard card, float width)
        {
            float inner = Mathf.Max(1, width - CardPadding * 2);
            card.TitleHeight = TextHeight(card.Title, inner, _cardTitle);
            card.StatusHeight = TextHeight(card.Status, inner);
            card.DetailsHeight = TextHeight(card.Details, inner);
            card.ProblemHeight = string.IsNullOrEmpty(card.Problem) ? 0 : 10 + TextHeight(card.Problem, inner);
            card.ControlsHeight = ControlsHeight(card.Kind, inner);
        }
        private void DrawCard(PanelCard card)
        {
            Rect rect = card.Bounds;
            DdenUI.Fill(rect, DdenUI.Panel);
            DdenUI.Fill(new Rect(rect.x, rect.y, 4, rect.height), card.Problem != null ? DdenUI.Warn : card.Active ? DdenUI.Good : DdenUI.TextDim);
            float x = rect.x + CardPadding, width = rect.width - CardPadding * 2, y = rect.y + CardPadding;
            var titleRect = new Rect(x, y, width, card.TitleHeight);
            GUI.Label(titleRect, card.Title, _cardTitle);
            if (!string.IsNullOrEmpty(card.Help)) DdenUI.Hover(titleRect, card.Help);
            y += card.TitleHeight + 7;
            GUI.Label(new Rect(x, y, width, card.StatusHeight), card.Status, DdenUI.Wrap); y += card.StatusHeight + 10;
            DrawCardControls(card.Kind, new Rect(x, y, width, card.ControlsHeight)); y += card.ControlsHeight + 10;
            GUI.Label(new Rect(x, y, width, card.DetailsHeight), card.Details, DdenUI.Wrap); y += card.DetailsHeight + 10;
            if (card.ProblemHeight > 0) GUI.Label(new Rect(x, y, width, card.ProblemHeight - 10), card.Problem, DdenUI.Wrap);
        }
        private void DrawCardControls(int kind, Rect rect) => DrawInterceptionControls(rect);
        private float ControlsHeight(int kind, float width)
        {
            if (!ModuleEnabled || !_bootstrap.Mode.HasValue) return 0;
            float half = (width - 6) / 2;
            return Mathf.Max(ButtonHeight(SwitchLabel("自动观察", _interceptObserve.Value), half), ButtonHeight(SwitchLabel("试验调度", _interceptSchedule.Value), half))
                + 6 + ButtonHeight(L("打开自动发现目录"), width);
        }
        private string ThreadSummary()
        {
            if (!_observe.Value) return L("线程观察已关闭");
            if (!ModuleEnabled) return L("等待总开关");
            return L("只读观察线程负载；对照测试时保持相同采样设置。");
        }
        private void DrawThreadCard(Rect rect, string summary, float bodyHeight)
        {
            DdenUI.Fill(rect, DdenUI.Panel);
            float x = rect.x + CardPadding, width = rect.width - CardPadding * 2, y = rect.y + CardPadding;
            float height = TextHeight(L("线程观察"), width, _cardTitle);
            GUI.Label(new Rect(x, y, width, height), L("线程观察"), _cardTitle); y += height + 7;
            height = TextHeight(summary, width);
            GUI.Label(new Rect(x, y, width, height), summary, DdenUI.Wrap); y += height + 8;
            if (PanelButton(new Rect(x, y, width, ControlHeight), L("线程观察") + ": " + L(_observe.Value ? "已启用" : "已关闭"), _observe.Value)) _observe.Value = !_observe.Value;
            y += ControlHeight + 6;
            float choiceWidth = (width - 12) / SampleChoices.Length;
            for (int i = 0; i < SampleChoices.Length; i++)
                if (PanelButton(new Rect(x + i * (choiceWidth + 6), y, choiceWidth, ControlHeight), SampleChoices[i].ToString("0.#") + "s", _sampleInterval.Value == SampleChoices[i]))
                    _sampleInterval.Value = SampleChoices[i];
            if (_observe.Value) DrawThreads(new Rect(x, y + ControlHeight + 10, width, bodyHeight));
        }
        private void DrawThreads(Rect rect)
        {
            var snapshot = _sampler?.Snapshot ?? new ThreadSnapshot();
            if (PanelButton(new Rect(rect.x, rect.y, rect.width, 24), _showAllThreads ? L("仅显示重点") : L("显示全部"), _showAllThreads)) _showAllThreads = !_showAllThreads;
            if (!ReferenceEquals(_heatSnapshot, snapshot) || _cachedShowAll != _showAllThreads)
            {
                _heatRows = ThreadHeatmap.Select(snapshot, _showAllThreads); _heatSnapshot = snapshot; _cachedShowAll = _showAllThreads;
            }
            string status = _sampler == null ? L("线程观察已关闭") : snapshot.Rows.Length == 0 ? L(snapshot.Error == null ? "正在采样线程负载…" : "线程负载采样不可用")
                : string.Format(L("显示 {0}/{1} 线程 · 活跃 {2} · 工作线程 {3} · {4:0.#}s采样"), _heatRows.Length, snapshot.Rows.Length, snapshot.Active, snapshot.Workers, _sampleInterval.Value);
            var statusRect = new Rect(rect.x, rect.y + 29, rect.width, 22);
            GUI.Label(statusRect, DdenUI.ElideToWidth(status, statusRect.width, DdenUI.Sub), DdenUI.Sub); DdenUI.Hover(statusRect, status);
            if (snapshot.Error != null)
            {
                var errorRect = new Rect(rect.x, rect.y + 54, rect.width, rect.height - 54);
                GUI.Label(errorRect, snapshot.Error, DdenUI.Wrap); DdenUI.Hover(errorRect, snapshot.Error); return;
            }
            var grid = new ThreadGrid(_heatRows.Length, rect.width, rect.height - 82);
            string hovered = null;
            for (int i = 0; i < _heatRows.Length; i++)
            {
                var row = _heatRows[i];
                var square = new Rect(rect.x + (i % grid.Columns) * (grid.Cell + grid.Gap), rect.y + 54 + (i / grid.Columns) * (grid.Cell + grid.Gap), grid.Cell, grid.Cell);
                Color color = !row.Available ? DdenUI.TextDim : row.Load < 0.5 ? Color.Lerp(DdenUI.Good, Color.yellow, (float)row.Load * 2)
                    : Color.Lerp(Color.yellow, DdenUI.Bad, (float)(row.Load - 0.5) * 2);
                DdenUI.Fill(square, color);
                if (grid.Cell >= 16 && ThreadHeatmap.IsCore(row.Role))
                {
                    if (_heatBadge == null) { _heatBadge = new GUIStyle(DdenUI.Tiny); _heatBadge.normal.textColor = new Color(.08f, .1f, .12f); }
                    GUI.Label(square, L("主"), _heatBadge);
                }
                if (Event.current == null || !square.Contains(Event.current.mousePosition)) continue;
                string name = string.IsNullOrEmpty(row.Name) ? L("系统未提供线程名") : row.Name;
                string load = row.Available ? (row.Load * 100).ToString("0.0") + "%" : L("采样不可用");
                string role = row.Role == "main" ? L("游戏主线程") : row.Role == "monitor" ? L("负载采样线程") : L("游戏线程");
                string info = "TID " + row.Id + " · " + role + " · " + name + "\n"
                    + string.Format(L("当前CPU：{0}\n近6秒采样峰值：{1:0.0}%\n百分比以一个逻辑核满载为100%。"), load, row.RecentLoad * 100);
                DdenUI.Hover(square, info);
                hovered = "TID " + row.Id + " · " + role + " · " + name + " · CPU " + load;
            }
            var legend = new Rect(rect.x, rect.y + 59 + grid.Height, rect.width, 21);
            string explanation = hovered ?? L("每格代表线程；默认显示主线程和近期CPU达到1%的其他线程。");
            GUI.Label(legend, DdenUI.ElideToWidth(explanation, legend.width, DdenUI.Sub), DdenUI.Sub); DdenUI.Hover(legend, explanation);
        }
    }
}
