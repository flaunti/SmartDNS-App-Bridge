using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartDNS {
    // A window of our own, never a native BUTTON/CheckBox. One renderer owns
    // background, caption, focus and checked state in both WM_PAINT and WM_PRINT.
    class SoftCheckBox : Control {
        bool value,spacePressed,hover;
        public event EventHandler CheckedChanged;
        public bool Checked {
            get {return value;}
            set {
                if(this.value==value)return;
                this.value=value;Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.StateChange,-1);
                var handler=CheckedChanged;if(handler!=null)handler(this,EventArgs.Empty);
            }
        }
        public SoftCheckBox() {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|
                ControlStyles.Selectable|ControlStyles.StandardClick,true);
            Font=new Font("Segoe UI",10); BackColor=Theme.Bg; ForeColor=Theme.Text;
            Cursor=Cursors.Hand; TabStop=true;AccessibleRole=AccessibleRole.CheckButton;
        }
        public void PerformClick() {if(Enabled&&Visible)OnClick(EventArgs.Empty);}
        protected override void OnClick(EventArgs e) {if(!Enabled)return;Checked=!Checked;base.OnClick(e);}
        protected override bool IsInputKey(Keys keyData) {return (keyData&Keys.KeyCode)==Keys.Space||base.IsInputKey(keyData);}
        protected override void OnKeyDown(KeyEventArgs e) {
            if(e.KeyCode==Keys.Space&&!e.Alt&&!e.Control){spacePressed=true;e.Handled=true;e.SuppressKeyPress=true;}
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) {
            if(e.KeyCode==Keys.Space&&spacePressed){spacePressed=false;PerformClick();e.Handled=true;}
            base.OnKeyUp(e);
        }
        protected override void OnMouseDown(MouseEventArgs e) {if(Enabled&&e.Button==MouseButtons.Left)Focus();base.OnMouseDown(e);}
        protected override void OnMouseEnter(EventArgs e) {hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e) {hover=false;Invalidate();base.OnMouseLeave(e);}
        const TextFormatFlags CaptionFlags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.WordBreak;
        int Unit(float n){return Math.Max(1,(int)Math.Round(n*DeviceDpi/96f));}
        public override Size GetPreferredSize(Size proposed) {
            int prefix=Unit(32),w=proposed.Width>prefix?proposed.Width-prefix:10000;
            var size=TextRenderer.MeasureText(Text,Font,new Size(w,0),CaptionFlags);
            return new Size(prefix+Math.Max(1,size.Width)+Unit(2),Math.Max(Unit(34),size.Height+Unit(8)));
        }
        protected override void OnPaintBackground(PaintEventArgs e) {e.Graphics.Clear(BackColor);}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float edge=Unit(18);
            float x=2,y=(Height-edge)/2;
            Color border=(Enabled&&((Focused&&ShowFocusCues)||hover))||Checked?Theme.Purple:Theme.Muted;
            Theme.Box(g,new RectangleF(x,y,edge,edge),Checked?Color.FromArgb(43,34,66):Theme.Card,3,border);
            if(Checked)using(var pen=new Pen(Enabled?Theme.Purple:Theme.ReadOnlyText,Math.Max(1.6f,edge/9))) {
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                g.DrawLines(pen,new[]{new PointF(x+edge*.23f,y+edge*.50f),new PointF(x+edge*.43f,y+edge*.70f),new PointF(x+edge*.79f,y+edge*.29f)});
            }
            int prefix=Unit(32),width=Math.Max(1,Width-prefix-Unit(2));
            int h=TextRenderer.MeasureText(g,Text,Font,new Size(width,0),CaptionFlags).Height;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(prefix,Math.Max(0,(Height-h)/2),width,h),Enabled?ForeColor:Theme.ReadOnlyText,CaptionFlags);
        }
        protected override void OnEnabledChanged(EventArgs e) {spacePressed=false;Invalidate();base.OnEnabledChanged(e);}
        protected override void OnGotFocus(EventArgs e) {Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e) {spacePressed=false;Invalidate();base.OnLostFocus(e);}
        protected override void OnTextChanged(EventArgs e) {Invalidate();base.OnTextChanged(e);}
        protected override AccessibleObject CreateAccessibilityInstance() {return new CheckAccessible(this);}
        class CheckAccessible : ControlAccessibleObject {
            readonly SoftCheckBox owner;
            public CheckAccessible(SoftCheckBox owner):base(owner) {this.owner=owner;}
            public override AccessibleRole Role {get {return AccessibleRole.CheckButton;}}
            public override string Name {get {return owner.AccessibleName??owner.Text;}set {owner.AccessibleName=value;}}
            public override string DefaultAction {get {return owner.Checked?"Снять флажок":"Установить флажок";}}
            public override AccessibleStates State {get {return base.State|AccessibleStates.Focusable|
                (owner.Checked?AccessibleStates.Checked:0)|(owner.Focused?AccessibleStates.Focused:0)|(!owner.Enabled?AccessibleStates.Unavailable:0);}}
            public override void DoDefaultAction() {owner.PerformClick();}
        }
    }
}
