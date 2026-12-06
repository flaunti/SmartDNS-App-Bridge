using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartDNS {
    // Keep CheckBox keyboard, focus and accessibility semantics; paint every state ourselves.
    class SoftCheckBox : CheckBox {
        public SoftCheckBox() {
            FlatStyle=FlatStyle.Flat; AutoSize=false; UseVisualStyleBackColor=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            Font=new Font("Segoe UI",10); BackColor=Theme.Bg; ForeColor=Theme.Text;
            Cursor=Cursors.Hand; TabStop=true;
        }
        protected override void OnPaintBackground(PaintEventArgs e) {e.Graphics.Clear(BackColor);}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float edge=Math.Min(Height-6,Math.Max(12,Font.GetHeight(g)));
            float x=2,y=(Height-edge)/2;
            Color border=Focused&&ShowFocusCues?Theme.Purple:Checked?Theme.Purple:Theme.Muted;
            Theme.Box(g,new RectangleF(x,y,edge,edge),Checked?Color.FromArgb(43,34,66):Theme.Card,3,border);
            if(Checked)using(var pen=new Pen(Enabled?Theme.Purple:Theme.ReadOnlyText,Math.Max(1.6f,edge/9))) {
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                g.DrawLines(pen,new[]{new PointF(x+edge*.23f,y+edge*.50f),new PointF(x+edge*.43f,y+edge*.70f),new PointF(x+edge*.79f,y+edge*.29f)});
            }
            using(var brush=new SolidBrush(Enabled?ForeColor:Theme.ReadOnlyText))
            using(var format=new StringFormat {LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(Text,Font,brush,new RectangleF(edge+12,0,Math.Max(1,Width-edge-14),Height),format);
        }
        protected override void OnCheckedChanged(EventArgs e) {Invalidate();base.OnCheckedChanged(e);}
        protected override void OnEnabledChanged(EventArgs e) {Invalidate();base.OnEnabledChanged(e);}
        protected override void OnGotFocus(EventArgs e) {Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e) {Invalidate();base.OnLostFocus(e);}
    }
}
