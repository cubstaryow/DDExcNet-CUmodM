using System;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.SteamBridge
{
    public sealed partial class BridgePlugin
    {
        private Vector2 _panelScroll;
        private GUIStyle _panelTitle;
        private static float TextHeight(string text, float width) => Mathf.Max(20, DdenUI.Wrap.CalcHeight(new GUIContent(text), Mathf.Max(1, width)));
        public void DrawPage(Rect area)
        {
            if (area.width < 50 || area.height < 20) return;
            _panelTitle ??= new GUIStyle(DdenUI.Title) { wordWrap = true };
            float width = Mathf.Max(1, area.width - 18), inner = Mathf.Max(1, width - 28);
            bool server = _role.Value == "Server", active = Active, lobby = Gateway?.LobbyReady == true;
            string state = _problem != null ? DDEN.ExAPP.ExText.Get("需要处理") : lobby ? DDEN.ExAPP.ExText.Get("Steam 房间已开启") : ServerActive ? DDEN.ExAPP.ExText.Get("专服桥接已开启") : active ? DDEN.ExAPP.ExText.Get("连接中") : DDEN.ExAPP.ExText.Get("尚未开启");
            Color accent = _problem != null ? DdenUI.Warn : active ? DdenUI.Good : DdenUI.Accent;
            string summary = Summary;
            string role = (server ? DDEN.ExAPP.ExText.Get("此进程：专用服务器") : DDEN.ExAPP.ExText.Get("此进程：游玩与 Steam 转发")) + DDEN.ExAPP.ExText.Get("\n本机连接：127.0.0.1:") + Port;
            string operation = server ? DDEN.ExAPP.ExText.Get("专服桥接由文件管理器配置后自动开启。模拟、开始游戏和过层均在此进程进行。")
                : DDEN.ExAPP.ExText.Get("先启动专服，再连接本机专服并开启转发。房间就绪后，可通过 Steam 邀请朋友。");
            string stopHelp = server ? DDEN.ExAPP.ExText.Get("停止桥接前，请先退出专服联机。") : DDEN.ExAPP.ExText.Get("关闭转发会让你退出专服，并断开转接的朋友；专服进程继续运行。");
            string help = server ? DDEN.ExAPP.ExText.Get("朋友 → 本机游玩端的 Steam 房间 → 此专服\n配对设置由服务器管理器维护；规则与存档保留在专服。")
                : DDEN.ExAPP.ExText.Get("朋友继续使用原有 MP，通过 Steam 邀请加入。\n本机和朋友均按 SteamID 保存角色，优先显示 MP 自定义名称，其次 Steam 名称；旧 NAME_ 存档不自动迁移。\n开始、过层和规则配置仍在专服窗口操作。");
            float header = Mathf.Max(26, _panelTitle.CalcHeight(new GUIContent(DDEN.ExAPP.ExText.Get("Steam 转接 · ") + Version), width)) + 12;
            float summaryH = TextHeight(summary, inner), roleH = TextHeight(role, inner), operationH = TextHeight(operation, inner), stopH = TextHeight(stopHelp, inner), helpH = TextHeight(help, inner);
            float stateH = 28 + 28 + 8 + summaryH + 10 + roleH;
            bool stacked = inner < 440;
            float buttonsH = !server && stacked ? 72 : 32;
            string visibilityNote = DDEN.ExAPP.ExText.Get("房间权限：") + LobbyPolicy.Label(Visibility) + DDEN.ExAPP.ExText.Get(" · 切换影响后续加入，已连接玩家保留");
            float visibilityH = server ? 0 : TextHeight(visibilityNote, inner) + 48;
            float actionH = 28 + 28 + operationH + 12 + visibilityH + buttonsH + 12 + 32 + 8 + stopH;
            float helpCardH = 28 + 28 + helpH;
            int action = 0;
            _panelScroll = DdenUI.BeginScrollView(area, _panelScroll, new Rect(0, 0, width, header + stateH + actionH + helpCardH + 32));
            try
            {
                GUI.Label(new Rect(0, 0, width, header - 12), DDEN.ExAPP.ExText.Get("Steam 转接 · ") + Version, _panelTitle);
                float y = header;
                Card(new Rect(0, y, width, stateH), DDEN.ExAPP.ExText.Get("连接状态 · ") + state, accent);
                GUI.Label(new Rect(14, y + 48, inner, summaryH), summary, DdenUI.Wrap);
                GUI.Label(new Rect(14, y + 58 + summaryH, inner, roleH), role, DdenUI.Wrap);
                y += stateH + 12;
                Card(new Rect(0, y, width, actionH), DDEN.ExAPP.ExText.Get("连接与邀请"), DdenUI.Accent);
                GUI.Label(new Rect(14, y + 44, inner, operationH), operation, DdenUI.Wrap);
                float by = y + 44 + operationH + 12;
                if (!server)
                {
                    float noteH = visibilityH - 48;
                    GUI.Label(new Rect(14, by, inner, noteH), visibilityNote, DdenUI.Wrap);
                    float choiceWidth = (inner - 16) / 3;
                    for (int i = 0; i < 3; i++)
                    {
                        var mode = (LobbyVisibility)i;
                        if (PanelButton(new Rect(14 + i * (choiceWidth + 8), by + noteH + 6, choiceWidth, 32), LobbyPolicy.Label(mode), true, mode == Visibility)) action = 4 + i;
                    }
                    by += visibilityH;
                }
                float mainWidth = server || stacked ? inner : (inner - 10) * .58f;
                string connectLabel = server ? active ? DDEN.ExAPP.ExText.Get("专服桥接已开启") : DDEN.ExAPP.ExText.Get("开启专服桥接") : active ? lobby ? DDEN.ExAPP.ExText.Get("转发已开启") : DDEN.ExAPP.ExText.Get("正在连接…") : DDEN.ExAPP.ExText.Get("连接专服并开启转发");
                if (PanelButton(new Rect(14, by, mainWidth, 32), connectLabel, !active && Ready, true)) action = 1;
                if (!server && PanelButton(new Rect(stacked ? 14 : 24 + mainWidth, stacked ? by + 40 : by, stacked ? inner : inner - mainWidth - 10, 32), DDEN.ExAPP.ExText.Get("邀请 Steam 好友"), lobby, false)) action = 2;
                float stopY = by + buttonsH + 12;
                if (PanelButton(new Rect(14, stopY, Mathf.Min(inner, 190), 32), DDEN.ExAPP.ExText.Get("关闭转接"), active, false, true)) action = 3;
                GUI.Label(new Rect(14, stopY + 40, inner, stopH), stopHelp, DdenUI.Wrap);
                y += actionH + 12;
                Card(new Rect(0, y, width, helpCardH), DDEN.ExAPP.ExText.Get("分工与使用"), DdenUI.TextDim);
                GUI.Label(new Rect(14, y + 44, inner, helpH), help, DdenUI.Wrap);
            }
            finally { DdenUI.EndScrollView(); }
            try
            {
                if (action == 1) StartBridge();
                else if (action == 2) Gateway?.Invite();
                else if (action == 3)
                {
                    if (ServerActive && Mp.Running) _problem = DDEN.ExAPP.ExText.Get("请先退出专服联机，再关闭专服桥接。");
                    else { StopBridge(); _problem = null; }
                }
                else if (action >= 4)
                {
                    var mode = (LobbyVisibility)(action - 4);
                    Gateway?.SetVisibility(mode); _visibility.Value = mode;
                }
            }
            catch (Exception error) { Fail(error); }
        }
        private static void Card(Rect rect, string title, Color accent)
        {
            DdenUI.Fill(rect, DdenUI.Panel); DdenUI.Frame(rect, DdenUI.AccentDim);
            DdenUI.Fill(new Rect(rect.x, rect.y, 3, rect.height), accent);
            GUI.Label(new Rect(rect.x + 14, rect.y + 12, rect.width - 28, 26), title, DdenUI.Title);
        }
        private static bool PanelButton(Rect rect, string label, bool enabled, bool primary, bool stop = false)
        {
            bool oldEnabled = GUI.enabled; Color oldColor = GUI.color;
            try
            {
                GUI.enabled = oldEnabled && enabled;
                if (!enabled) GUI.color = oldColor * new Color(.55f, .55f, .55f, 1);
                bool clicked = DdenUI.Button(rect, label, primary && enabled);
                if (stop && enabled) DdenUI.Frame(rect, DdenUI.Warn);
                return clicked;
            }
            finally { GUI.enabled = oldEnabled; GUI.color = oldColor; }
        }
    }
}
