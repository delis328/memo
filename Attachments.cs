using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

sealed class Picture
{
    internal const int MaxCount=5, MaxBytes=12*1024*1024;
    internal string Id;
    internal byte[] Thumbnail,Data;

    static void CheckSize(Image image)
    {
        if(image.Width>16384 || image.Height>16384 || (long)image.Width*image.Height>20000000)
            throw new InvalidDataException("图片尺寸过大，请裁剪至 2000 万像素以内，单边不超过 16384 像素。");
    }
    internal static Image Decode(Stream stream)
    {
        Image image;
        try { image=Image.FromStream(stream,false,false); }
        catch(ArgumentException ex) { throw new InvalidDataException("图片损坏或格式不支持。",ex); }
        try {
            var format=image.RawFormat.Guid;
            if(format!=ImageFormat.Jpeg.Guid && format!=ImageFormat.Png.Guid && format!=ImageFormat.Bmp.Guid)
                throw new InvalidDataException("请选择 PNG、JPEG 或 BMP 图片。");
            CheckSize(image);
            return image;
        } catch { image.Dispose(); throw; }
    }
    internal static Picture Import(string path)
    {
        using(var file=File.OpenRead(path)) {
            if(file.Length>MaxBytes) throw new InvalidDataException("单张图片不能超过 12 MB。");
            using(var reader=new BinaryReader(file)) return Import(reader.ReadBytes((int)file.Length));
        }
    }
    internal static Picture Import(byte[] data)
    {
        if(data.Length>MaxBytes) throw new InvalidDataException("单张图片不能超过 12 MB。");
        using(var stream=new MemoryStream(data,false)) using(var image=Decode(stream)) return Create(image,data);
    }
    static byte[] Png(Image image)
    {
        using(var stream=new MemoryStream()) {
            image.Save(stream,ImageFormat.Png);
            if(stream.Length>MaxBytes) throw new InvalidDataException("单张图片不能超过 12 MB。");
            return stream.ToArray();
        }
    }
    internal static Picture FromImage(Image image)
    {
        CheckSize(image);
        return Create(image,Png(image));
    }
    static Picture Create(Image image,byte[] data)
    {
        float scale=Math.Min(1f,Math.Min(70f/image.Width,50f/image.Height));
        using(var thumb=new Bitmap(Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale)))) {
            using(var g=Graphics.FromImage(thumb)) {
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(image,new Rectangle(0,0,thumb.Width,thumb.Height));
            }
            return new Picture { Data=data,Thumbnail=Png(thumb) };
        }
    }
}

sealed class PictureStrip : Panel
{
    readonly Store store;
    internal readonly List<Picture> Items=new List<Picture>();
    internal readonly List<string> Removed=new List<string>();
    internal PictureStrip(Store store,Form editor,Button add)
    {
        this.store=store; Name="pictures"; Visible=false;
        editor.AllowDrop=true;
        editor.DragEnter+=delegate(object sender,DragEventArgs e) {
            e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy:DragDropEffects.None;
        };
        editor.DragDrop+=delegate(object sender,DragEventArgs e) { ImportFiles(e.Data); };
        editor.KeyPreview=true;
        editor.KeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.KeyData!=(Keys.Control|Keys.V)) return;
            try {
                var data=Clipboard.GetDataObject();
                if(data!=null && (data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DataFormats.Bitmap))) {
                    e.SuppressKeyPress=true; ImportFiles(data);
                }
            } catch(Exception ex) { Ui.Prompt(editor,"无法粘贴图片",ex.Message); }
        };
        add.Click+=delegate {
            using(var picker=new OpenFileDialog { Title="添加图片",Multiselect=true,Filter="图片|*.png;*.jpg;*.jpeg;*.bmp" })
                if(picker.ShowDialog(editor)==DialogResult.OK) AddFiles(picker.FileNames);
        };
        ControlAdded+=delegate { Visible=true; add.Enabled=Controls.Count<Picture.MaxCount; };
        ControlRemoved+=delegate {
            if(Disposing || editor.Disposing) return;
            for(int i=0;i<Controls.Count;i++) Controls[i].Left=i*85;
            Visible=Controls.Count>0; add.Enabled=true;
        };
    }
    internal void ImportFiles(IDataObject data)
    {
        try {
            if(data.GetDataPresent(DataFormats.FileDrop)) AddFiles((string[])data.GetData(DataFormats.FileDrop));
            else if(data.GetDataPresent(DataFormats.Bitmap)) {
                CheckLimit(1);
                using(var image=(Image)data.GetData(DataFormats.Bitmap)) Add(Picture.FromImage(image));
            }
        } catch(Exception ex) { Ui.Prompt(FindForm(),"无法添加图片",ex.Message); }
    }
    void CheckLimit(int count)
    {
        if(Items.Count+count>Picture.MaxCount) throw new InvalidDataException("每条记录最多添加 5 张图片。");
    }
    void AddFiles(string[] files)
    {
        try {
            CheckLimit(files.Length);
            foreach(string file in files) Add(Picture.Import(file));
        } catch(Exception ex) { Ui.Prompt(FindForm(),"无法添加图片",ex.Message); }
    }
    internal void Add(Picture picture)
    {
        CheckLimit(1);
        var tile=Ui.ActionButton("",Items.Count*85,0,76);
        tile.Height=64; tile.BackColor=Ui.Paper; tile.AccessibleName="预览图片";
        try {
            using(var stream=new MemoryStream(picture.Thumbnail,false)) using(var thumb=Picture.Decode(stream))
                tile.Image=new Bitmap(thumb);
            tile.Disposed+=delegate { tile.Image.Dispose(); };
        } catch { tile.Text="无预览"; tile.Font=Ui.Small; }
        var remove=Ui.ActionButton("×",54,0,22); remove.Height=22; remove.AccessibleName="移除图片";
        remove.ForeColor=Ui.Muted; remove.FlatAppearance.MouseOverBackColor=Ui.Leaf;
        remove.Click+=delegate {
            if(picture.Id!=null) Removed.Add(picture.Id);
            Items.Remove(picture); tile.Dispose();
        };
        tile.Click+=delegate {
            try { PictureView.ShowImage(FindForm(),picture.Data ?? store.Original(picture.Id)); }
            catch(Exception ex) { Ui.Prompt(FindForm(),"无法打开图片",ex.Message); }
        };
        tile.Controls.Add(remove); Items.Add(picture); Controls.Add(tile);
    }
}

sealed class PictureView : Control
{
    readonly Image image;
    float zoom;
    PointF origin;
    Point last;
    PictureView(Image image)
    {
        this.image=image; DoubleBuffered=true; BackColor=Ui.Paper;
    }
    float Fit { get { return Math.Min(1f,Math.Min((float)Width/image.Width,(float)Height/image.Height)); } }
    internal void ScaleTo(float value,Point anchor)
    {
        float next=Math.Max(Fit,Math.Min(8,value));
        if(zoom>0) origin=new PointF(anchor.X-(anchor.X-origin.X)*next/zoom,anchor.Y-(anchor.Y-origin.Y)*next/zoom);
        zoom=next; Reposition();
    }
    void Reposition()
    {
        float dx=Width-image.Width*zoom,dy=Height-image.Height*zoom;
        origin.X=dx>=0 ? dx/2:Math.Max(dx,Math.Min(0,origin.X));
        origin.Y=dy>=0 ? dy/2:Math.Max(dy,Math.Min(0,origin.Y));
        Cursor=dx<0 || dy<0 ? Cursors.Hand:Cursors.Default;
        Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs e) { ScaleTo(zoom*(e.Delta>0 ? 1.25f:0.8f),e.Location); }
    protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left) { Focus(); last=e.Location; Capture=true; } }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(!Capture || e.Button!=MouseButtons.Left) return;
        origin.X+=e.X-last.X; origin.Y+=e.Y-last.Y; last=e.Location; Reposition();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.InterpolationMode=zoom>=1 ? InterpolationMode.NearestNeighbor:InterpolationMode.Bilinear;
        e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
        e.Graphics.DrawImage(image,new RectangleF(origin.X,origin.Y,image.Width*zoom,image.Height*zoom));
    }
    internal static void ShowImage(Form owner,byte[] data)
    {
        if(data==null) throw new InvalidDataException("图片不存在或已损坏。");
        var area=Screen.FromControl(owner).WorkingArea;
        using(var stream=new MemoryStream(data,false)) using(var image=Picture.Decode(stream))
        using(var dialog=Ui.Dialog("图片预览",Math.Min(area.Height-36,740))) {
            dialog.Width=Math.Min(area.Width-36,1040);
            var view=new PictureView(image); view.SetBounds(16,60,dialog.Width-32,dialog.Height-76);
            var center=new Point(view.Width/2,view.Height/2);
            var close=Ui.ActionButton("关闭",dialog.Width-96,12,76,true); close.DialogResult=DialogResult.Cancel;
            var fit=Ui.ActionButton("适应窗口",close.Left-104,12,96);
            var actual=Ui.ActionButton("100%",fit.Left-72,12,68);
            var plus=Ui.ActionButton("＋",actual.Left-42,12,38);
            var minus=Ui.ActionButton("－",plus.Left-40,12,38);
            minus.Click+=delegate { view.ScaleTo(view.zoom/1.25f,center); };
            plus.Click+=delegate { view.ScaleTo(view.zoom*1.25f,center); };
            actual.Click+=delegate { view.ScaleTo(1,center); };
            fit.Click+=delegate { view.ScaleTo(view.Fit,center); };
            dialog.Controls.AddRange(new Control[]{view,minus,plus,actual,fit,close}); dialog.CancelButton=close;
            view.ScaleTo(view.Fit,center); dialog.ActiveControl=view;
            dialog.ShowDialog(owner);
        }
    }
}
