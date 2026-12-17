using System;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;

static class Ui
{
    public static readonly Color Ink=ColorTranslator.FromHtml("#253B36"), Muted=ColorTranslator.FromHtml("#667672"),
        Accent=ColorTranslator.FromHtml("#1B6E66"), Danger=ColorTranslator.FromHtml("#B42318"),
        Paper=ColorTranslator.FromHtml("#F3F6F2"), Leaf=ColorTranslator.FromHtml("#E1F1E9");
    public static readonly Font Body=new Font("Microsoft YaHei UI",10), Heading=new Font(Body.FontFamily,17,FontStyle.Bold),
        Small=new Font(Body.FontFamily,9), Subheading=new Font(Body.FontFamily,13,FontStyle.Bold);
    static readonly Icon Mark=Icon.ExtractAssociatedIcon(Application.ExecutablePath);

    public static void Apply(Form window)
    {
        window.Icon=Mark; window.Font=Body; window.ForeColor=Ink; window.BackColor=Color.White;
    }
    // Keep native button text, keyboard focus and mouse states; only mask the corners.
    static void Soften(Control c,int radius)
    {
        c.Paint+=delegate(object sender,PaintEventArgs e) {
            int w=c.Width-1,h=c.Height-1,d=Math.Min(radius*2,Math.Min(w,h));
            if(d<2 || c.Parent==null) return;
            using(var mask=new GraphicsPath())
            using(var background=new SolidBrush(c.Parent.BackColor)) {
                mask.AddRectangle(new Rectangle(-2,-2,w+5,h+5));
                mask.AddArc(0,0,d,d,180,90); mask.AddArc(w-d,0,d,d,270,90);
                mask.AddArc(w-d,h-d,d,d,0,90); mask.AddArc(0,h-d,d,d,90,90);
                mask.CloseFigure();
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                e.Graphics.FillPath(background,mask);
            }
        };
        c.Resize+=delegate { c.Invalidate(); };
    }
    public static void Field(Control parent,TextBox text)
    {
        Soften(parent,14);
        parent.BackColor=text.BackColor=Paper;
        parent.Controls.Add(text);
        text.GotFocus+=delegate { parent.BackColor=text.BackColor=Color.FromArgb(234,244,238); };
        text.LostFocus+=delegate { parent.BackColor=text.BackColor=Paper; };
        parent.Click+=delegate { if(text.Visible) text.Focus(); };
    }
    public static Button ActionButton(string text, int left, int top, int width, bool primary=false)
    {
        var b=new Button { Text=text, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand,
            BackColor=primary ? Accent:Color.White, ForeColor=primary ? Color.White:Ink };
        b.SetBounds(left,top,width,36);
        b.FlatAppearance.BorderSize=0;
        // Flat buttons otherwise draw a contrasting default edge when the form loses focus.
        b.FlatAppearance.BorderColor=b.BackColor;
        b.BackColorChanged+=delegate { b.FlatAppearance.BorderColor=b.BackColor; };
        Soften(b,primary ? 13:17);
        b.FlatAppearance.MouseOverBackColor=primary ? Color.FromArgb(18,89,82):Paper;
        b.FlatAppearance.MouseDownBackColor=primary ? Color.FromArgb(14,73,67):Leaf;
        return b;
    }
    public static Form Dialog(string title,int height)
    {
        var f=new Sheet { Text="日笺", StartPosition=FormStartPosition.CenterParent,
            MaximizeBox=false, MinimizeBox=false, ShowInTaskbar=false };
        f.ClientSize=new Size(424,height);
        f.Controls.Add(new Label { Text=title, Font=Subheading, AutoSize=true, Left=20, Top=18 });
        return f;
    }
    public static bool Prompt(Form owner,string title,string message,bool confirm=false)
    {
        int height=Math.Min(216,Math.Max(36,TextRenderer.MeasureText(message,Body,new Size(372,0),TextFormatFlags.WordBreak).Height+10));
        using(var f=Dialog(title,138+height)) {
            if(owner==null) f.StartPosition=FormStartPosition.CenterScreen;
            var body=new TextBox { Text=message, BorderStyle=BorderStyle.None, Multiline=true, ReadOnly=true, TabStop=false,
                BackColor=Color.White, ForeColor=Muted, ScrollBars=height==216 ? ScrollBars.Vertical:ScrollBars.None };
            body.SetBounds(24,58,376,height);
            var ok=ActionButton(confirm ? "删除":"知道了",316,height+80,84,true);
            ok.DialogResult=DialogResult.OK; f.Controls.AddRange(new Control[]{body,ok});
            if(confirm) {
                ok.BackColor=Danger; ok.FlatAppearance.MouseOverBackColor=ok.FlatAppearance.MouseDownBackColor=Color.DarkRed;
                var cancel=ActionButton("取消",224,ok.Top,84); cancel.DialogResult=DialogResult.Cancel;
                f.Controls.Add(cancel); f.AcceptButton=cancel; f.CancelButton=cancel; f.ActiveControl=cancel;
            } else { f.AcceptButton=ok; f.CancelButton=ok; f.ActiveControl=ok; }
            return f.ShowDialog(owner)==DialogResult.OK;
        }
    }
}
