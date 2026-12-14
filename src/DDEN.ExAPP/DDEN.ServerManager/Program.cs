using System.Diagnostics;
using System.Text.Json;
namespace DdenDualProcess;
internal static class Program
{
    [STAThread] private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize(); using var form = new Launcher();
        if (args.Length == 2 && args[0] == "--preview")
        {
            form.Show(); Application.DoEvents(); using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size)); bitmap.Save(args[1]); return;
        }
        Application.Run(form);
    }
}
internal sealed class Launcher : Form
{
    private static readonly Color Background = Color.FromArgb(25,29,37), Surface = Color.FromArgb(33,39,49), Border = Color.FromArgb(56,72,87), Accent = Color.FromArgb(112,189,218), Ink = Color.FromArgb(218,224,232), Muted = Color.FromArgb(151,164,181);
    private readonly TextBox _game = new() { Dock = DockStyle.Fill }, _root = new() { Dock = DockStyle.Fill };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly Label _status = Label(DDEN.ExAPP.ExText.Get("等待操作"), Accent);
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 5, Style = ProgressBarStyle.Marquee, Visible = false };
    private readonly List<Control> _inputs = new();
    private bool _busy;
    private Session? _serverSession;
    private static string Settings => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DDEN", "ServerManager", "paths.json");
    public Launcher()
    {
        Text = DDEN.ExAPP.ExText.Get("DDEN · 专服文件管理"); ClientSize = new Size(1100,760); MinimumSize = new Size(1100,760);
        Font = new Font("Microsoft YaHei UI", 10); BackColor = Background; ForeColor = Ink;
        AutoScaleMode = AutoScaleMode.Dpi; StartPosition = FormStartPosition.CenterScreen; DoubleBuffered = true;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 6 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach (int h in new[] {76,172,126,112}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36)); Controls.Add(layout);
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount=2, RowCount=1, Margin=Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,190));
        var titles = new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, WrapContents=false, Margin=Padding.Empty };
        var language = new LanguageSwitch { Checked=DDEN.ExAPP.ExText.English(), Anchor=AnchorStyles.Top|AnchorStyles.Right, Margin=new Padding(0,4,0,0) };
        language.CheckedChanged += (_,_) =>
        {
            bool english=language.Checked; DDEN.ExAPP.ExText.English=()=>english;
            void RefreshText(Control c)
            {
                if(c is not TextBox && c is not ComboBox) c.Text=DDEN.ExAPP.ExText.Get(DDEN.ExAPP.ExText.Original(c.Text));
                foreach(Control child in c.Controls) RefreshText(child);
            }
            RefreshText(this);
        };
        header.Controls.Add(titles,0,0); header.Controls.Add(language,1,0);
        var title = Label(DDEN.ExAPP.ExText.Get("DDEN   /   专服文件管理"), Ink); title.Font = new Font(Font.FontFamily,17,FontStyle.Bold);
        titles.Controls.Add(title); titles.Controls.Add(Label(DDEN.ExAPP.ExText.Get("SERVER FILES    ·    1.0.2-beta    ·    本机独立专服"), Muted)); layout.Controls.Add(header,0,0);
        var paths = Card(DDEN.ExAPP.ExText.Get("01   文件位置"), DDEN.ExAPP.ExText.Get("从游玩客户端读取游戏与模组，服务器使用独立目录。"),3);
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,148)); table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,74));
        AddPath(table,0,DDEN.ExAPP.ExText.Get("客户端目录"),_game); AddPath(table,1,DDEN.ExAPP.ExText.Get("专服工作目录"),_root); paths.Controls.Add(table,0,2); layout.Controls.Add(paths,0,1);
        var actions = Card(DDEN.ExAPP.ExText.Get("02   专服文件与启动"), DDEN.ExAPP.ExText.Get("严格对齐游戏／模组文件，多余与旧版文件移入历史；保留配置和存档。"),3);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        var create = Button(DDEN.ExAPP.ExText.Get("建立专服文件"),true); var sync = Button(DDEN.ExAPP.ExText.Get("同步客户端更新"),false); var open = Button(DDEN.ExAPP.ExText.Get("打开服务器目录"),false);
        var start = Button(DDEN.ExAPP.ExText.Get("启动服务器"), true);
        var kill = Button(DDEN.ExAPP.ExText.Get("强制结束专服"), false);
        kill.ForeColor = Color.FromArgb(242,152,135);
        buttons.Controls.AddRange(new Control[] {create,sync,start,open,kill}); actions.Controls.Add(buttons,0,2); layout.Controls.Add(actions,0,2);
        _inputs.Add(kill);
        kill.Click += async (_,_) =>
        {
            if (_busy || string.IsNullOrWhiteSpace(_root.Text)) return;
            string root = _root.Text;
            if (MessageBox.Show(this,DDEN.ExAPP.ExText.Get("强制结束不会保存当前进度，所有玩家会断开。\n目标：") + Path.Combine(root,"server") + DDEN.ExAPP.ExText.Get("\n确定强制结束？"),
                DDEN.ExAPP.ExText.Get("强制结束专服"),MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                _busy=true; foreach(var c in _inputs)c.Enabled=false;
                int count=await Task.Run(()=>BridgeSetup.KillServer(root));
                Log(count==0 ? DDEN.ExAPP.ExText.Get("未找到该目录的专服进程。") : DDEN.ExAPP.ExText.Get("已强制结束专服进程：")+count);
                _status.Text=count==0 ? DDEN.ExAPP.ExText.Get("未找到运行中的专服") : DDEN.ExAPP.ExText.Get("专服已强制结束");
            }
            catch(Exception e){Log(e.Message);}
            finally{_busy=false;foreach(var c in _inputs)c.Enabled=true;}
        };
        _inputs.Add(start);
        start.Click += (_,_) =>
        {
            if (_busy) return;
            try
            {
                if (Session.Alive(_serverSession?.Server)) throw new IOException(DDEN.ExAPP.ExText.Get("服务器进程已启动，请等待加载；退出请使用专服窗口。"));
                if (string.IsNullOrWhiteSpace(_game.Text) || string.IsNullOrWhiteSpace(_root.Text)) throw new IOException(DDEN.ExAPP.ExText.Get("请先选择客户端与专服工作目录。"));
                _serverSession = new Session(_game.Text,_root.Text,7790,Path.Combine(AppContext.BaseDirectory,"DDEN.DualProcess.Isolation.dll"));
                BridgeSetup.RefreshSupport(_serverSession.Folder("server"), AppContext.BaseDirectory);
                _serverSession.StartServer();
                _status.Text=DDEN.ExAPP.ExText.Get("服务器进程已启动 · 正在加载");
                Log(DDEN.ExAPP.ExText.Get("专服进程已启动，等待加载完成后，在游戏内连接本机专服并开启 Steam 转发。"));
            }
            catch(Exception e){Log(e.Message);}
        };
        create.Click += async (_,_) => await Run(false); sync.Click += async (_,_) => await Run(true);
        open.Click += (_,_) => { try { string p = Path.Combine(_root.Text,"server"); if (Directory.Exists(p)) Process.Start(new ProcessStartInfo(p) {UseShellExecute=true}); else Log(DDEN.ExAPP.ExText.Get("请先建立专服文件。")); } catch (Exception e) { Log(e.Message); } };
        var steam = Card(DDEN.ExAPP.ExText.Get("Steam 转接   ·   实验功能"), DDEN.ExAPP.ExText.Get("关闭两端游戏后配置。你的游戏管理器内提供连接本机专服并开启转发按钮。"),3);
        var setup = Button(DDEN.ExAPP.ExText.Get("配置专服与本机转发端"), false); steam.Controls.Add(setup,0,2); layout.Controls.Add(steam,0,3); _inputs.Add(setup);
        setup.Click += async (_,_) =>
        {
            if (_busy) return;
            try
            {
                string game=_game.Text, root=_root.Text;
                _busy=true; foreach(var c in _inputs)c.Enabled=false;
                await Task.Run(()=>BridgeSetup.Install(game,root,AppContext.BaseDirectory,true));
                Log(DDEN.ExAPP.ExText.Get("配对配置完成。点击启动服务器；正常启动你的客户端，在 DDEN 管理器中开启 Steam 转接。"));
            }
            catch(Exception e){Log(e.Message);}
            finally{_busy=false;foreach(var c in _inputs)c.Enabled=true;}
        };
        var logs = Card(DDEN.ExAPP.ExText.Get("操作记录"), DDEN.ExAPP.ExText.Get("更新前请退出专服，等待客户端更新完成。原客户端仅被读取。"),3);
        _log.BackColor = Background; _log.ForeColor = Ink; _log.BorderStyle = BorderStyle.None; _log.Margin = new Padding(0,8,0,0);
        logs.Controls.Add(_log,0,2); layout.Controls.Add(logs,0,4);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute,26)); footer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        footer.Controls.Add(_status); footer.Controls.Add(_progress); layout.Controls.Add(footer,0,5);
        _inputs.AddRange(new Control[] {_game,_root,create,sync,open});
        try { if (File.Exists(Settings)) { var v = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Settings)); if (v?.Length == 2) { _game.Text=v[0]; _root.Text=v[1]; } } } catch (Exception e) { Log(e.Message); }
        FormClosing += (_,e) => { if (_busy) { e.Cancel=true; Log(DDEN.ExAPP.ExText.Get("正在处理文件，请等待完成后关闭。")); } };
    }
    private static Label Label(string text, Color color) => new() {Text=text,ForeColor=color,AutoSize=true,Dock=DockStyle.Fill,Margin=new Padding(0,0,0,5)};
    private static TableLayoutPanel Card(string title,string subtitle,int rows)
    {
        var card = new TableLayoutPanel {Dock=DockStyle.Fill,BackColor=Surface,Padding=new Padding(14,10,14,8),Margin=new Padding(0,0,0,10),ColumnCount=1,RowCount=rows};
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); card.RowStyles.Add(new RowStyle(SizeType.Absolute,25)); card.RowStyles.Add(new RowStyle(SizeType.Absolute,25));
        if (rows==3) card.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        card.Controls.Add(Label(title,Accent),0,0); card.Controls.Add(Label(subtitle,Muted),0,1);
        card.Paint += (_,e) => {using var pen=new Pen(Border); e.Graphics.DrawRectangle(pen,0,0,card.Width-1,card.Height-1);}; return card;
    }
    private static Button Button(string text,bool primary) => new() {Text=text,AutoSize=true,Height=33,MinimumSize=new Size(126,33),FlatStyle=FlatStyle.Flat,BackColor=primary?Color.FromArgb(43,80,99):Surface,ForeColor=Ink,Margin=new Padding(0,0,10,0),Cursor=Cursors.Hand};
    private void AddPath(TableLayoutPanel table,int row,string title,TextBox input)
    {
        input.BackColor=Background; input.ForeColor=Ink; input.BorderStyle=BorderStyle.FixedSingle;
        table.RowStyles.Add(new RowStyle(SizeType.Percent,50)); table.Controls.Add(Label(title,Ink),0,row); table.Controls.Add(input,1,row);
        var browse=Button(DDEN.ExAPP.ExText.Get("选择"),false); browse.MinimumSize=new Size(60,28); browse.Dock=DockStyle.Fill;
        table.Controls.Add(browse,2,row); _inputs.Add(browse);
        browse.Click += (_,_) =>
        {
            using var dialog=new FolderBrowserDialog {Description=input==_root?DDEN.ExAPP.ExText.Get("选择已有专服工作目录；首次建立请选择父目录，将自动新建 DDEN-Server。"):DDEN.ExAPP.ExText.Get("选择包含 CasualtiesUnknown.exe 的客户端目录")};
            if (dialog.ShowDialog(this)!=DialogResult.OK) return;
            input.Text=input==_root&&!File.Exists(Path.Combine(dialog.SelectedPath,"prepared.txt"))?Path.Combine(dialog.SelectedPath,"DDEN-Server"):dialog.SelectedPath;
        };
    }
    private async Task Run(bool sync)
    {
        if (_busy) return;
        try
        {
            if (string.IsNullOrWhiteSpace(_game.Text)||string.IsNullOrWhiteSpace(_root.Text)) throw new IOException(DDEN.ExAPP.ExText.Get("请先选择客户端与专服工作目录。"));
            var service=new ServerFiles(_game.Text,_root.Text,Path.Combine(AppContext.BaseDirectory,"DDEN.DualProcess.Isolation.dll"));
            _busy=true; foreach(var c in _inputs)c.Enabled=false; _progress.Visible=true; _status.Text=sync?DDEN.ExAPP.ExText.Get("正在同步客户端更新…"):DDEN.ExAPP.ExText.Get("正在建立专服文件…");
            var progress=new Progress<string>(Log);
            string source=_game.Text, destination=_root.Text;
            await Task.Run(()=>{if(sync)service.Sync(s=>((IProgress<string>)progress).Report(s));else service.Create(s=>((IProgress<string>)progress).Report(s));
                BridgeSetup.Install(source,destination,AppContext.BaseDirectory,false);});
            Directory.CreateDirectory(Path.GetDirectoryName(Settings)!); File.WriteAllText(Settings,JsonSerializer.Serialize(new[]{_game.Text,_root.Text})); _status.Text=DDEN.ExAPP.ExText.Get("完成 · 服务器配置与存档保持独立");
        }
        catch(Exception e){_status.Text=DDEN.ExAPP.ExText.Get("操作未完成 · 请查看记录");Log(e.Message);}
        finally{_busy=false;foreach(var c in _inputs)c.Enabled=true;_progress.Visible=false;}
    }
    private void Log(string message){if(_log.TextLength>32000)_log.Clear();_log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+message+Environment.NewLine);}
}
