namespace DdenDualProcess;

// Checkbox semantics retain keyboard Space/Tab and accessibility checked state.
internal sealed class LanguageSwitch : CheckBox
{
    public LanguageSwitch()
    {
        AutoSize=false; Size=new Size(184,36); Cursor=Cursors.Hand;
        AccessibleName="界面语言 / Interface language";
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
    }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        float scale=DeviceDpi/96f;
        int trackWidth=(int)(46*scale), trackHeight=(int)(22*scale);
        var track=new Rectangle((Width-trackWidth)/2,(Height-trackHeight)/2,trackWidth,trackHeight);
        using var fill=new SolidBrush(Color.FromArgb(43,80,99));
        using var rim=new Pen(Color.FromArgb(112,189,218));
        e.Graphics.FillRectangle(fill,track); e.Graphics.DrawRectangle(rim,track);
        int pad=Math.Max(2,(int)(3*scale)), diameter=trackHeight-2*pad;
        using var thumb=new SolidBrush(Color.FromArgb(218,224,232));
        e.Graphics.FillEllipse(thumb,Checked?track.Right-pad-diameter:track.Left+pad,track.Top+pad,diameter,diameter);
        TextRenderer.DrawText(e.Graphics,"中文",Font,new Rectangle(0,0,track.Left-pad,Height),Checked?Color.Gray:ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.Right);
        TextRenderer.DrawText(e.Graphics,"English",Font,new Rectangle(track.Right+pad,0,Width-track.Right-pad,Height),Checked?ForeColor:Color.Gray,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
        if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,ClientRectangle);
    }
}
