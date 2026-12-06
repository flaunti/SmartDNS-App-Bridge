// SmartDNS App Bridge desktop shell. .NET Framework 4.8 / C# 5.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DesktopTests")]
[assembly: AssemblyTitle("SmartDNS App Bridge")]
[assembly: AssemblyDescription("Selective application routing for SmartDNS AI Gateway")]
[assembly: AssemblyCompany("Flaunti")]
[assembly: AssemblyProduct("SmartDNS App Bridge")]
[assembly: AssemblyVersion("0.1.8.0")]
[assembly: AssemblyFileVersion("0.1.8.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8",FrameworkDisplayName=".NET Framework 4.8")]

namespace SmartDNS {
    static class Theme {
        public static readonly Color Bg = Color.FromArgb(15,17,24), Card = Color.FromArgb(24,27,38),
            Border = Color.FromArgb(41,45,61), Text = Color.FromArgb(238,240,248),
            Muted = Color.FromArgb(143,151,172), ReadOnlyText = Color.FromArgb(184,190,207), Purple = Color.FromArgb(157,128,255),
            PurpleFill = Color.FromArgb(115,82,220), Green = Color.FromArgb(100,216,168),
            Amber = Color.FromArgb(239,188,103), Red = Color.FromArgb(242,133,144);
        public static GraphicsPath Round(RectangleF r, float radius) {
            float d = radius*2; var p = new GraphicsPath();
            p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p;
        }
        public static void Box(Graphics g, RectangleF r, Color color, float radius, Color? border=null) {
            using(var p=Round(r,radius)) { using(var b=new SolidBrush(color)) g.FillPath(b,p);
                if(border.HasValue) using(var pen=new Pen(border.Value)) g.DrawPath(pen,p); }
        }
        public static void TextAt(Graphics g,string text,float size,Color color,float x,float y,float width=700,float height=36,bool bold=false) {
            using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(color))
            using(var format=new StringFormat { Trimming=StringTrimming.EllipsisCharacter, FormatFlags=StringFormatFlags.NoWrap })
                g.DrawString(text,f,b,new RectangleF(x,y,width,height),format);
        }
        public static void Dot(Graphics g,float x,float y,Color color,float size=7) { using(var b=new SolidBrush(color)) g.FillEllipse(b,x,y,size,size); }
        public static void BridgeMark(Graphics g,float x,float y,float size) {
            using(var pen=new Pen(Purple,Math.Max(2,size/13))) {
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawLine(pen,x+size*.2f,y+size*.72f,x+size*.2f,y+size*.4f);
                g.DrawBezier(pen,x+size*.2f,y+size*.42f,x+size*.2f,y+size*.08f,x+size*.8f,y+size*.08f,x+size*.8f,y+size*.42f);
                g.DrawLine(pen,x+size*.8f,y+size*.4f,x+size*.8f,y+size*.72f);
                g.DrawLine(pen,x+size*.5f,y+size*.38f,x+size*.5f,y+size*.76f);
            }
            Dot(g,x+size*.12f,y+size*.7f,Purple,size*.16f); Dot(g,x+size*.42f,y+size*.7f,Purple,size*.16f); Dot(g,x+size*.72f,y+size*.7f,Purple,size*.16f);
        }
    }
    // A complete custom control: no native BUTTON window/theme participates in painting.
    class SoftButton : Control, IButtonControl {
        public bool Primary, Selected, Quiet; public string Glyph=""; bool hover,pressed,isDefault;
        public DialogResult DialogResult {get;set;}
        public SoftButton() {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
                     ControlStyles.ResizeRedraw|ControlStyles.Selectable|ControlStyles.StandardClick,true);
            Font=new Font("Segoe UI",10); BackColor=Theme.Bg; ForeColor=Theme.Text;
            Cursor=Cursors.Hand;TabStop=true;AccessibleRole=AccessibleRole.PushButton;
        }
        public void NotifyDefault(bool value) {isDefault=value;Invalidate();}
        public void PerformClick() {if(!Enabled||!Visible)return;OnClick(EventArgs.Empty);if(DialogResult!=DialogResult.None&&FindForm()!=null)FindForm().DialogResult=DialogResult;}
        protected override void OnMouseEnter(EventArgs e) {hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e) {hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e) {if(Enabled&&e.Button==MouseButtons.Left){Focus();pressed=true;Invalidate();}base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e) {pressed=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnGotFocus(EventArgs e) {Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e) {pressed=false;Invalidate();base.OnLostFocus(e);}
        protected override void OnEnabledChanged(EventArgs e) {pressed=false;Invalidate();base.OnEnabledChanged(e);}
        protected override void OnTextChanged(EventArgs e) {Invalidate();base.OnTextChanged(e);}
        protected override bool IsInputKey(Keys keyData) {return keyData==Keys.Space||keyData==Keys.Enter||base.IsInputKey(keyData);}
        protected override void OnKeyDown(KeyEventArgs e) {
            if(e.KeyCode==Keys.Space){pressed=true;Invalidate();e.Handled=true;}
            else if(e.KeyCode==Keys.Enter){PerformClick();e.Handled=true;}
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) {
            if(e.KeyCode==Keys.Space&&pressed){pressed=false;Invalidate();PerformClick();e.Handled=true;}
            base.OnKeyUp(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e) {e.Graphics.Clear(Parent is Overview?Theme.Card:Theme.Bg);}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Color fill=Primary?Theme.PurpleFill:(Selected?Color.FromArgb(40,34,62):(Quiet?(Parent is Overview?Theme.Card:Theme.Bg):Theme.Card));
            if(hover&&Enabled)fill=Primary?Color.FromArgb(133,99,239):Color.FromArgb(44,43,63);
            if(pressed&&Enabled)fill=Primary?Color.FromArgb(92,62,188):Color.FromArgb(52,48,73);
            if(!Enabled)fill=Color.FromArgb(36,37,48);
            float scale=g.DpiX/96f;
            Theme.Box(g,new RectangleF(.5f,.5f,Width-1,Height-1),fill,Math.Min(9*scale,(Height-1)/2),((Focused&&ShowFocusCues)||isDefault)?(Color?)Theme.Purple:(Quiet?null:(Color?)Theme.Border));
            Color text=!Enabled?Theme.Muted:(Selected?Theme.Purple:Theme.Text);
            if(Glyph.Length>0) {
                float cx=Width/2f,cy=Height/2f,d=Math.Min(Width,Height)*.15f;
                using(var pen=new Pen(text,Math.Max(1.2f,scale*1.35f))){pen.StartCap=pen.EndCap=LineCap.Round;
                    if(Glyph=="close"){g.DrawLine(pen,cx-d,cy-d,cx+d,cy+d);g.DrawLine(pen,cx+d,cy-d,cx-d,cy+d);}
                    else g.DrawLine(pen,cx-d,cy,cx+d,cy);
                }
            } else using(var brush=new SolidBrush(text)) using(var format=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(Text,Font,brush,new RectangleF(8,0,Math.Max(1,Width-16),Height),format);
        }
        protected override AccessibleObject CreateAccessibilityInstance(){return new ButtonAccessible(this);}
        class ButtonAccessible : ControlAccessibleObject {
            readonly SoftButton owner;public ButtonAccessible(SoftButton button):base(button){owner=button;}
            public override AccessibleRole Role {get{return AccessibleRole.PushButton;}}
            public override string DefaultAction {get{return "Нажать";}}
            public override string Name {get{return owner.AccessibleName??owner.Text;}set{owner.AccessibleName=value;}}
            public override void DoDefaultAction(){owner.PerformClick();}
        }
    }
    class SmoothLabel : Label {
        public bool Wrap;
        public SmoothLabel(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using(var brush=new SolidBrush(ForeColor))using(var format=new StringFormat {Trimming=StringTrimming.EllipsisCharacter,FormatFlags=Wrap?0:StringFormatFlags.NoWrap})
                g.DrawString(Text,Font,brush,ClientRectangle,format);
        }
    }
    class Overview : Control {
        public string AppNotice="";
        public string State="stopped", Message="", Gateway="", ServerStatus="Сервер не проверен";
        public bool Zapret; public int Active, ViaServer, Direct, Errors, Resets; public int Phase;
        public List<Dictionary<string,object>> Recent=new List<Dictionary<string,object>>();
        public Dictionary<string,int> Apps=new Dictionary<string,int>();
        public Overview() { DoubleBuffered=true; BackColor=Theme.Bg; AccessibleName="Состояние App Bridge"; }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e); var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(Width/804f,Height/510f);
            bool running=State=="running", external=State=="external", busy=State=="starting"||State=="stopping", error=State=="error"||State=="unresponsive";
            Color accent=running?Theme.Green:(error?Theme.Amber:(busy?Theme.Purple:Theme.Muted));
            Theme.Box(g,new RectangleF(0,0,803,179),Theme.Card,16,Theme.Border);
            Theme.Dot(g,25,24,accent,7);
            Theme.TextAt(g,"ПОДКЛЮЧЕНИЕ",11,Theme.Muted,41,17,270);
            string heading=external?"Другая копия запущена":running?"Мост включён":State=="starting"?"Запускаем мост":State=="stopping"?"Отключаем мост":error?"Нужно внимание":"Мост выключен";
            Theme.TextAt(g,heading,28,Theme.Text,24,43,490,42,true);
            string description=external?"Остановите другую копию, чтобы включить эту версию.":running?"Выбранные приложения используют ваш сервер.":State=="starting"?"Подготавливаем подключение…":State=="stopping"?"Завершаем соединения…":error?"Откройте журнал, чтобы посмотреть подробности.":"Включите, чтобы направить AI-сервисы через SmartDNS.";
            Theme.TextAt(g,running&&AppNotice.Length>0?AppNotice:description,13,Theme.Muted,25,90,540,24);
            using(var p=new Pen(Theme.Border)) g.DrawLine(p,24,127,779,127);
            Theme.TextAt(g,"СЕРВЕР",10,Theme.Muted,25,146,68);
            Theme.TextAt(g,Gateway.Length==0?"Не настроен":Gateway,13,Theme.Text,94,142,220);
            Theme.TextAt(g,ServerStatus,12,Theme.Muted,452,143,325);
            var labels=new[]{"Активные соединения","Через сервер","Напрямую"}; var values=new[]{Active,ViaServer,Direct};
            for(int i=0;i<3;i++) { float x=i*273;
                Theme.Box(g,new RectangleF(x,195,257,81),Theme.Card,12,Theme.Border);
                Theme.TextAt(g,values[i].ToString("N0"),26,i==1?Theme.Purple:Theme.Text,x+20,204,200,36,true);
                Theme.TextAt(g,labels[i],12,Theme.Muted,x+20,247,220,20);
            }
            Theme.Box(g,new RectangleF(0,292,803,88),Theme.Card,12,Theme.Border);
            Theme.TextAt(g,"ПРИЛОЖЕНИЯ",10,Theme.Muted,20,306,200);
            int n=0;
            foreach(var app in Apps.Take(3)) {
                float x=20+n*(Apps.Count>2?258:388);
                Theme.Dot(g,x,346,app.Value>0?Theme.Green:Color.FromArgb(82,89,109),7);
                string name=app.Key.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?app.Key.Substring(0,app.Key.Length-4):app.Key;
                Theme.TextAt(g,name,14,Theme.Text,x+17,335,Apps.Count>2?118:180,25,true);
                Theme.TextAt(g,app.Value>0?"Запущен":"Не запущен",11,Theme.Muted,x+(Apps.Count>2?140:209),339,130,20);
                n++;
            }
            Theme.Box(g,new RectangleF(0,396,803,112),Theme.Card,12,Theme.Border);
            Theme.TextAt(g,"ПОСЛЕДНИЕ СОЕДИНЕНИЯ",10,Theme.Muted,20,410,480);
            if(Recent.Count==0) Theme.TextAt(g,running?"Откройте ChatGPT или Codex — соединения появятся здесь.":"Здесь появятся соединения после включения моста.",13,Theme.Muted,20,450,750,30);
            int row=0;
            foreach(var item in Recent.Where(x=>Value.Str(x,"result")!="canceled").Take(2)) {
                float y=438+row*28; string route=Value.Str(item,"route"), host=Value.Str(item,"host"), result=Value.Str(item,"result");
                bool via=route=="GATEWAY", failed=result=="error";
                Theme.Dot(g,22,y+7,failed?Theme.Amber:(via?Theme.Purple:Theme.Muted),5);
                Theme.TextAt(g,host.Length>0?host:"Соединение без SNI",12,Theme.Text,36,y,475,24);
                Theme.TextAt(g,failed?"Ошибка":via?"Через сервер":route=="DIRECT"?"Напрямую":"Сброс",11,failed?Theme.Amber:(via?Theme.Purple:Theme.Muted),560,y+1,140,22);
                double epoch=Value.Num(item,"time");
                Theme.TextAt(g,epoch>0?Value.LocalTime(epoch).ToString("HH:mm:ss"):"",11,Theme.Muted,711,y+1,75,22); row++;
            }
        }
    }
    static class Value {
        public static string Str(Dictionary<string,object> d,string k) { object x; return d!=null&&d.TryGetValue(k,out x)&&x!=null?Convert.ToString(x,CultureInfo.InvariantCulture):""; }
        public static double Num(Dictionary<string,object> d,string k) { double n; return Double.TryParse(Str(d,k),NumberStyles.Any,CultureInfo.InvariantCulture,out n)?n:0; }
        public static DateTime LocalTime(double epoch) { return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(epoch).ToLocalTime(); }
        public static IEnumerable<object> Array(object o) { return o is IEnumerable&&!(o is string)?((IEnumerable)o).Cast<object>():Enumerable.Empty<object>(); }
    }
    class CommandResult { public int Code; public string Output; }
    class AppForm : Form {
        const string StopEvent=@"Global\SmartDNS.AppBridge.v0.1.Stop", BackendMutex=@"Global\SmartDNS.AppBridge.v0.1.Mutex";
        readonly string root=AppDomain.CurrentDomain.BaseDirectory;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        readonly bool preview; readonly string previewDir;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        NotifyIcon tray; Icon iconOn,iconOff;
        SoftButton connect,diagnostic,navHome,navSettings,navLogs,save,logsFilter,copyLogs;
        Overview overview; Panel home,settings,logsPage; Label footer,statusNotice,settingsNotice,diagnosticOutput;
        TextBox server,processes,domains,logBox; SoftCheckBox quic,launchChatGPT,startWithWindows; Process child;
        bool loadingStartup,startupBusy; string startupError="",startupFeedback="";
        Dictionary<string,object> config,status; bool busy,exiting,showErrorsOnly,probeOK,saving,stopping; int tick; string actionError="",page="home",state="stopped",settingsFeedback="",probeDetails="";
        DateTime pendingUntil=DateTime.MinValue; Task<CommandResult> probeTask;
        Task<string> childOutput,childError;
        readonly LaunchGate chatgptGate=new LaunchGate();
        CancellationTokenSource chatgptCancel;
        void DesktopLog(string message) {
            try {Directory.CreateDirectory(Path.Combine(root,"logs"));File.AppendAllText(Path.Combine(root,"logs","desktop.log"),DateTime.Now.ToString("s")+" "+message+Environment.NewLine,Encoding.UTF8);}catch{}
        }
        string ChildFailure() {
            string detail="";
            if(childOutput!=null&&childOutput.Status==TaskStatus.RanToCompletion)detail=childOutput.Result.Trim();
            if(childError!=null&&childError.Status==TaskStatus.RanToCompletion)detail=(detail+Environment.NewLine+childError.Result.Trim()).Trim();
            string message="Мост завершился при запуске"+(child!=null&&child.HasExited?" (код "+child.ExitCode+")":"")+".";
            if(detail.Length>0) {
                DesktopLog("ERROR Backend output:"+Environment.NewLine+detail);
                string last=detail.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Last();
                message+=" "+(last.Length>2000?last.Substring(last.Length-2000):last);
            }
            else message+=" Проверьте logs/bridge.log; если он пуст, проверьте наличие файлов runtime и блокировку антивирусом.";
            return message;
        }
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,int w,int l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int size);
        public AppForm(bool previewMode,string output,bool autoStart=false,bool capturePreview=true) {
            preview=previewMode; previewDir=output;
            Text="SmartDNS App Bridge"; Font=new Font("Segoe UI",9); ForeColor=Theme.Text; BackColor=Theme.Bg;
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(860,720); FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.CenterScreen;
            DoubleBuffered=true; MaximizeBox=false; MinimizeBox=true; KeyPreview=true;
            iconOn=LoadIcon("AppBridge.ico"); iconOff=LoadIcon("AppBridgeOff.ico"); if(iconOn!=null) Icon=iconOn;
            Build(); LoadSettings(); LoadStartup();
            if(!preview) SetupTray();
            timer.Interval=500; timer.Tick+=delegate { RefreshState(); }; timer.Start();
            Shown+=delegate { FitToScreen(); if(preview) {if(capturePreview){var capture=new System.Windows.Forms.Timer();capture.Interval=250;capture.Tick+=delegate{capture.Stop();CapturePreview();capture.Dispose();};capture.Start();}} else { RefreshState(); if(autoStart)Hide(); else if(!IsBackendRunning()&&actionError.Length==0)RequireGateway(); try { int v=2; DwmSetWindowAttribute(Handle,33,ref v,4); } catch { } } };
            FormClosing+=OnClosing; FormClosed+=delegate { CancelChatGPT();timer.Stop(); if(tray!=null) { tray.Visible=false; tray.Dispose(); } if(iconOn!=null)iconOn.Dispose(); if(iconOff!=null)iconOff.Dispose(); };
            KeyDown+=delegate(object sender,KeyEventArgs e) { if(e.KeyCode==Keys.Escape) { if(!preview)Hide(); } };
        }
        void FitToScreen() {
            var area=Screen.FromControl(this).WorkingArea;
            // Windows can cap the outer form BEFORE Shown while DPI-scaled children
            // retain their full size. Measure the layout, not the already-capped form.
            float layoutScale=footer.Top/688f;
            float contentWidth=860f*layoutScale,contentHeight=720f*layoutScale;
            float factor=Math.Min(1f,Math.Min((area.Width-32f)/contentWidth,(area.Height-32f)/contentHeight));
            if(factor<1f) {Scale(new SizeF(factor,factor));ScaleFonts(this,factor);}
            ClientSize=new Size((int)Math.Round(contentWidth*factor),(int)Math.Round(contentHeight*factor));
            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        }
        void ScaleFonts(Control parent,float factor) {
            foreach(Control c in parent.Controls) {c.Font=new Font(c.Font.FontFamily,c.Font.Size*factor,c.Font.Style);ScaleFonts(c,factor);}
        }
        Icon LoadIcon(string name) { using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) { if(stream==null)return null; using(var icon=new Icon(stream)) return (Icon)icon.Clone(); } }
        Label LabelAt(Control parent,string text,int x,int y,int w,int h,int points=10,bool bold=false,Color? color=null) {
            var l=new SmoothLabel { Text=text,Location=new Point(x,y),Size=new Size(w,h),ForeColor=color??Theme.Text,BackColor=Theme.Bg,
                Font=new Font("Segoe UI",points,bold?FontStyle.Bold:FontStyle.Regular),UseMnemonic=false }; parent.Controls.Add(l); return l;
        }
        SoftButton ButtonAt(Control p,string text,int x,int y,int w,int h,bool primary=false) {
            var b=new SoftButton {Text=text,Location=new Point(x,y),Size=new Size(w,h),Primary=primary}; p.Controls.Add(b); return b;
        }
        TextBox Field(Control p,int x,int y,int w,int h,bool multi=false) {
            var frame=new Panel {Location=new Point(x,y),Size=new Size(w,h),BackColor=Theme.Card,Padding=new Padding(1)};
            var box=new TextBox {BorderStyle=BorderStyle.None,BackColor=Theme.Card,ForeColor=Theme.Text,Font=new Font("Segoe UI",10),Multiline=multi,
                Location=new Point(12,10),Size=new Size(w-24,h-20),ScrollBars=ScrollBars.None,AcceptsReturn=multi};
            frame.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Theme.Border))e.Graphics.DrawRectangle(pen,0,0,frame.Width-1,frame.Height-1);};
            frame.Controls.Add(box); p.Controls.Add(frame); return box;
        }
        void Build() {
            var titleBar=new Panel {Location=new Point(1,1),Size=new Size(858,78),BackColor=Theme.Bg}; Controls.Add(titleBar);
            titleBar.Paint+=delegate(object sender,PaintEventArgs e){var state=e.Graphics.Save();e.Graphics.ScaleTransform(titleBar.Width/858f,titleBar.Height/78f);Theme.BridgeMark(e.Graphics,28,20,34);e.Graphics.Restore(state);};
            titleBar.MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left&&Environment.OSVersion.Platform==PlatformID.Win32NT){ReleaseCapture();SendMessage(Handle,0xA1,2,0);}};
            var brand=LabelAt(titleBar,"SmartDNS",76,19,300,27,16,true); brand.MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left&&Environment.OSVersion.Platform==PlatformID.Win32NT){ReleaseCapture();SendMessage(Handle,0xA1,2,0);}};
            LabelAt(titleBar,"APP BRIDGE",77,49,300,20,8,false,Theme.Muted);
            var min=ButtonAt(titleBar,"—",754,18,38,34); min.Glyph="minimize";min.Text="";min.Quiet=true; min.TabStop=false; min.AccessibleName="Свернуть"; min.Click+=delegate { WindowState=FormWindowState.Minimized; };
            var close=ButtonAt(titleBar,"×",800,18,38,34); close.Glyph="close";close.Text="";close.Quiet=true; close.TabStop=false; close.Font=new Font("Segoe UI",15); close.AccessibleName="Свернуть в трей"; close.Click+=delegate { Close(); };
            navHome=ButtonAt(this,"Подключение",28,94,158,36); navHome.Quiet=true; navHome.Click+=delegate { ShowPage("home"); };
            navSettings=ButtonAt(this,"Настройки",194,94,138,36); navSettings.Quiet=true; navSettings.Click+=delegate { ShowPage("settings"); };
            navLogs=ButtonAt(this,"Журнал",340,94,120,36); navLogs.Quiet=true; navLogs.Click+=delegate { ShowPage("logs"); };
            home=new Panel {Location=new Point(28,150),Size=new Size(804,510),BackColor=Theme.Bg}; Controls.Add(home);
            overview=new Overview {Location=Point.Empty,Size=home.Size}; home.Controls.Add(overview);
            connect=ButtonAt(overview,"Включить",584,52,194,49,true); connect.Click+=async delegate { await Toggle(); };
            var journal=ButtonAt(overview,"Открыть →",664,403,118,25); journal.Quiet=true; journal.Font=new Font("Segoe UI",8); journal.Click+=delegate { ShowPage("logs"); };
            settings=new Panel {Location=home.Location,Size=home.Size,BackColor=Theme.Bg,Visible=false}; Controls.Add(settings);
            LabelAt(settings,"Настройки подключения",0,0,650,35,19,true);
            LabelAt(settings,"Изменения применяются при следующем включении моста.",0,42,790,25,9,false,Theme.Muted);
            LabelAt(settings,"Адрес сервера",0,85,300,24,10,true); server=Field(settings,0,114,350,43);
            quic=new SoftCheckBox {Text="Предпочитать TCP",Location=new Point(388,119),Size=new Size(390,25),Font=new Font("Segoe UI",10),ForeColor=Theme.Text,BackColor=Theme.Bg}; settings.Controls.Add(quic);
            LabelAt(settings,"Отключать QUIC только для выбранных приложений",388,150,410,24,8,false,Theme.Muted);
            LabelAt(settings,"Приложения",0,180,350,26,10,true); LabelAt(settings,"Домены через сервер",388,180,400,26,10,true);
            processes=Field(settings,0,214,350,119,true); domains=Field(settings,388,214,415,119,true);
            LabelAt(settings,"По одному имени .exe на строку",0,344,350,24,8,false,Theme.Muted);
            LabelAt(settings,"Домены должны быть разрешены и на VPS",388,344,410,24,8,false,Theme.Muted);
            startWithWindows=new SoftCheckBox {Text="Запускать с Windows",Location=new Point(0,378),Size=new Size(350,28)};settings.Controls.Add(startWithWindows);
            LabelAt(settings,"Сохраняется сразу · запуск в трей",0,412,350,23,8,false,Theme.Muted);
            startWithWindows.CheckedChanged+=async delegate {if(!loadingStartup)await ChangeStartup();};
            launchChatGPT=new SoftCheckBox {Text="Запускать ChatGPT при подключении",Location=new Point(388,378),Size=new Size(415,28)};settings.Controls.Add(launchChatGPT);
            LabelAt(settings,"После готовности моста, без повторного запуска.",388,412,415,23,8,false,Theme.Muted);
            settingsNotice=LabelAt(settings,"",0,452,565,43,9,false,Theme.Muted);((SmoothLabel)settingsNotice).Wrap=true;
            save=ButtonAt(settings,"Сохранить",614,449,189,46,true); save.Click+=async delegate { await SaveSettings(); };
            logsPage=new Panel {Location=home.Location,Size=home.Size,BackColor=Theme.Bg,Visible=false}; Controls.Add(logsPage);
            LabelAt(logsPage,"Журнал и диагностика",0,0,680,34,19,true);
            LabelAt(logsPage,"Ошибки подключения и маршруты приложений — в одном месте.",0,42,790,25,9,false,Theme.Muted);
            diagnostic=ButtonAt(logsPage,"Проверить сервер",0,83,202,38); diagnostic.Click+=async delegate { await Probe(); };
            logsFilter=ButtonAt(logsPage,"Все события",214,83,168,38); logsFilter.Click+=delegate { showErrorsOnly=!showErrorsOnly; logsFilter.Text=showErrorsOnly?"Только ошибки":"Все события"; RefreshLog(); };
            copyLogs=ButtonAt(logsPage,"Копировать",394,83,156,38); copyLogs.Click+=delegate { try { Clipboard.SetText(logBox.Text.Length>0?logBox.Text:"Журнал пока пуст."); copyLogs.Text="Скопировано"; } catch(Exception e) { statusNotice.Text=e.Message; } };
            var folder=ButtonAt(logsPage,"Папка логов",562,83,241,38); folder.Click+=delegate { try { Directory.CreateDirectory(Path.Combine(root,"logs")); Process.Start(new ProcessStartInfo(Path.Combine(root,"logs")) {UseShellExecute=true}); } catch(Exception e){statusNotice.Text=e.Message;} };
            diagnosticOutput=LabelAt(logsPage,"Сервер пока не проверен",0,139,803,40,9,false,Theme.Muted);((SmoothLabel)diagnosticOutput).Wrap=true;
            logBox=new TextBox {Location=new Point(0,188),Size=new Size(803,281),Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,
                BorderStyle=BorderStyle.FixedSingle,BackColor=Theme.Card,ForeColor=Theme.Muted,Font=new Font("Consolas",8),MaxLength=0}; logsPage.Controls.Add(logBox);
            statusNotice=LabelAt(logsPage,"",0,481,803,29,9,false,Theme.Amber);
            footer=LabelAt(this,"",28,688,690,22,8,false,Theme.Muted);
            LabelAt(this,"v0.1.8",771,688,65,22,8,false,Theme.Muted);
            ShowPage("home");
        }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using(var p=new Pen(Theme.Border)) e.Graphics.DrawRectangle(p,0,0,Width-1,Height-1); }
        void ShowPage(string selected) { page=selected; home.Visible=selected=="home"; settings.Visible=selected=="settings"; logsPage.Visible=selected=="logs";
            navHome.Selected=selected=="home"; navSettings.Selected=selected=="settings"; navLogs.Selected=selected=="logs";
            navHome.Invalidate();navSettings.Invalidate();navLogs.Invalidate(); if(selected=="logs")RefreshLog();if(selected!="settings")startupFeedback=""; }
        string ReadShared(string path) { using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) using(var r=new StreamReader(s,Encoding.UTF8,true)) return r.ReadToEnd(); }
        Dictionary<string,object> ReadJson(string path) { return json.DeserializeObject(ReadShared(path)) as Dictionary<string,object>; }
        void LoadSettings() {
            try { config=ReadJson(Path.Combine(root,"config.json")); server.Text=Value.Str(config,"gateway_ipv4");
                processes.Text=String.Join(Environment.NewLine,Value.Array(config["processes"]).Select(Convert.ToString).ToArray());
                domains.Text=String.Join(Environment.NewLine,ReadShared(Path.Combine(root,Value.Str(config,"domain_file").Length>0?Value.Str(config,"domain_file"):"domains.txt")).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split(new[]{'#'})[0].Trim()).Where(x=>x.Length>0).ToArray());
                quic.Checked=config.ContainsKey("block_quic")&&Convert.ToBoolean(config["block_quic"]);
                launchChatGPT.Checked=config.ContainsKey("launch_chatgpt")&&Convert.ToBoolean(config["launch_chatgpt"]);
                overview.Gateway=server.Text; UpdateApps();
            } catch(Exception e){try{Directory.CreateDirectory(Path.Combine(root,"logs"));File.AppendAllText(Path.Combine(root,"logs","desktop.log"),DateTime.Now.ToString("s")+" ERROR settings: "+e+Environment.NewLine,Encoding.UTF8);}catch{}actionError="Не удалось прочитать настройки: "+e.Message; settingsNotice.Text=actionError;}
        }
        void LoadStartup() {
            loadingStartup=true;
            try { startWithWindows.Checked=!preview&&StartupManager.IsEnabled(Application.ExecutablePath); }
            catch(Exception e) {startupError="Не удалось прочитать автозапуск: "+e.Message;DesktopLog("WARNING Startup: "+e.Message);}
            finally {loadingStartup=false;}
        }
        async Task ChangeStartup() {
            if(preview||startupBusy)return;
            bool requested=startWithWindows.Checked;
            startupBusy=true;startWithWindows.Enabled=false;
            try {
                await Task.Run(delegate {StartupManager.SetEnabled(Application.ExecutablePath,requested);});
                startupFeedback=requested?"Автозапуск включён. Bridge откроется в трее при входе в Windows.":"Автозапуск Windows отключён.";
                settingsNotice.ForeColor=Theme.Green;
            } catch(Exception e) {
                loadingStartup=true;startWithWindows.Checked=!requested;loadingStartup=false;
                startupFeedback="Не удалось изменить автозапуск: "+e.Message;settingsNotice.ForeColor=Theme.Amber;
                DesktopLog("WARNING Startup: "+e.Message);
            } finally {startupBusy=false;RefreshState();}
        }
        bool IsBackendRunning() {
            if(preview) return state=="running";
            try { using(var mutex=Mutex.OpenExisting(BackendMutex))return true; } catch(WaitHandleCannotBeOpenedException){return false;} catch(UnauthorizedAccessException){return true;}
        }
        bool ValidStatus(Dictionary<string,object> data) {
            if(data==null||Value.Num(data,"pid")<=0)return false;
            try { var p=Process.GetProcessById((int)Value.Num(data,"pid")); string exe=p.MainModule.FileName;
                return !p.HasExited && (String.Equals(exe,Path.Combine(root,"runtime","pythonw.exe"),StringComparison.OrdinalIgnoreCase)||String.Equals(exe,Path.Combine(root,"runtime","python.exe"),StringComparison.OrdinalIgnoreCase));
            } catch{return false;}
        }
        void UpdateApps() {
            if(preview) return;
            var apps=new Dictionary<string,int>();
            if(config!=null&&config.ContainsKey("processes")) foreach(var name in Value.Array(config["processes"]).Select(Convert.ToString)) {
                int count=0; try { var found=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(name)); count=found.Length; foreach(var p in found)p.Dispose(); } catch { }
                apps[name]=count;
            }
            overview.Apps=apps;
            try { var p=Process.GetProcessesByName("winws").Concat(Process.GetProcessesByName("winws2")).ToArray(); overview.Zapret=p.Length>0; foreach(var x in p)x.Dispose(); } catch { }
        }
        void RefreshState() {
            if(preview||saving)return; tick++;
            bool running=IsBackendRunning(); bool valid=false;
            try { status=ReadJson(Path.Combine(root,"logs","status.json")); valid=ValidStatus(status); } catch {status=null;}
            if(stopping) { state="stopping"; }
            else if(running) {
                if(valid) { state=Value.Str(status,"state"); if(Value.Num(status,"heartbeat")<(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds-8&&state!="stopping")state="unresponsive"; }
                else { state="external"; overview.Message="Остановите другую копию, чтобы включить эту версию."; }
            } else if(busy&&DateTime.Now<pendingUntil&&(child==null||!child.HasExited||
                      (childOutput!=null&&!childOutput.IsCompleted)||(childError!=null&&!childError.IsCompleted))) {state="starting";}
            else {
                if(busy){busy=false;actionError=child!=null&&child.HasExited?ChildFailure():"Мост не подтвердил запуск за 45 секунд. Проверьте журнал.";DesktopLog("ERROR "+actionError);ShowPage("logs");}
                if(actionError.Length==0&&status!=null&&Value.Str(status,"state")=="error"&&Value.Str(status,"message").Length>0)actionError=Value.Str(status,"message");
                state=actionError.Length>0?"error":"stopped";
            }
            if(valid&&state=="running"&&!stopping)busy=false;
            bool own=child!=null&&!child.HasExited&&status!=null&&Value.Num(status,"pid")==child.Id;
            if(chatgptGate.Take(valid&&state=="running"&&!stopping,own)) {
                LaunchChatGPT();
            }
            if(!running&&state!="starting")CancelChatGPT();
            if(valid) {
                var counts=status.ContainsKey("counts")?status["counts"] as Dictionary<string,object>:null;
                overview.Active=(int)Value.Num(status,"active_connections");overview.ViaServer=(int)Value.Num(counts,"gateway");overview.Direct=(int)Value.Num(counts,"direct");
                overview.Errors=(int)Value.Num(counts,"errors");overview.Resets=(int)Value.Num(counts,"resets");
                overview.Recent=status.ContainsKey("recent")?Value.Array(status["recent"]).OfType<Dictionary<string,object>>().ToList():new List<Dictionary<string,object>>();
                overview.Gateway=Value.Str(status,"gateway");
                if(Value.Str(status,"message").Length>0)overview.Message=Value.Str(status,"message");
            } else if(!running)overview.Active=0;
            if(actionError.Length>0)overview.Message=actionError;
            overview.State=state; overview.Phase++; overview.ServerStatus=probeOK?"TLS до сервера работает":"Сервер не проверен";
            connect.Text=state=="starting"?"Запуск…":state=="stopping"?"Остановка…":running?"Отключить":"Включить";
            connect.Enabled=!busy&&state!="stopping"; connect.Primary=!running; connect.Invalidate(); overview.Invalidate();
            UpdateSettingsState(running);
            footer.Text=(overview.Zapret?"zapret обнаружен":"zapret не обнаружен")+"   ·   Закрытие окна сворачивает приложение в трей";
            if(tray!=null) {tray.Text="SmartDNS App Bridge — "+(state=="running"?"включён":state=="starting"?"запускается":state=="stopping"?"останавливается":"выключен");tray.Icon=state=="running"?iconOn:iconOff;}
            if(tick%10==0)UpdateApps(); if(page=="logs"&&tick%2==0)RefreshLog();
        }
        void UpdateSettingsState(bool running) {
            bool locked=running||busy||saving;
            server.ReadOnly=processes.ReadOnly=domains.ReadOnly=locked;
            server.ForeColor=processes.ForeColor=domains.ForeColor=locked?Theme.ReadOnlyText:Theme.Text;
            quic.Enabled=launchChatGPT.Enabled=save.Enabled=!locked;
            startWithWindows.Enabled=!startupBusy&&startupError.Length==0;
            settingsNotice.Text=startupError.Length>0?startupError:startupFeedback.Length>0?startupFeedback:running?"Мост включён. Автозапуск Windows можно менять; для остальных настроек отключите мост.":settingsFeedback.Length>0?settingsFeedback:"Поддомены учитываются автоматически.";
        }
        async Task<CommandResult> Command(string args,string input=null,int timeout=30000) {
            return await Task.Run(delegate {
                var start=new ProcessStartInfo(Path.Combine(root,"runtime","python.exe"),"-X utf8 \""+Path.Combine(root,"engine","bridge.py")+"\" "+args) {
                    WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,RedirectStandardInput=input!=null};
                using(var p=new Process {StartInfo=start}) {
                    p.Start(); var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
                    if(input!=null){var ascii=new StringBuilder();foreach(char c in input){if(c>127)ascii.Append("\\u").Append(((int)c).ToString("x4"));else ascii.Append(c);}p.StandardInput.Write(ascii.ToString());p.StandardInput.Close();}
                    if(!p.WaitForExit(timeout)) {p.Kill();throw new TimeoutException("Команда не завершилась за отведённое время.");}
                    Task.WaitAll(stdout,stderr); return new CommandResult {Code=p.ExitCode,Output=(stdout.Result+stderr.Result).Trim()};
                }
            });
        }
        async Task Toggle() {
            if(busy||saving)return;
            if(IsBackendRunning()){await StopBackend(false);return;}
            if(!RequireGateway())return;
            CancelChatGPT();overview.AppNotice="";
            actionError="";busy=true;pendingUntil=DateTime.Now.AddSeconds(45);state="starting";connect.Enabled=false;overview.State=state;overview.Invalidate();
            try {
                var check=await Command("--check");if(check.Code!=0)throw new Exception(check.Output);
                if(child!=null){child.Dispose();child=null;}
                var info=new ProcessStartInfo(Path.Combine(root,"runtime","python.exe"),"-X utf8 \""+Path.Combine(root,"engine","bridge.py")+"\" --background") {
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
                chatgptCancel=new CancellationTokenSource();
                chatgptGate.Arm(config!=null&&config.ContainsKey("launch_chatgpt")&&Convert.ToBoolean(config["launch_chatgpt"]));
                StartChild(info);
            } catch(Exception e) {CancelChatGPT();actionError=e.Message;DesktopLog("ERROR Startup: "+e);busy=false;pendingUntil=DateTime.MinValue;ShowPage("logs");statusNotice.Text=actionError;}
            RefreshState();
        }
        void CancelChatGPT() {
            chatgptGate.Cancel();
            if(chatgptCancel!=null){chatgptCancel.Cancel();chatgptCancel.Dispose();chatgptCancel=null;}
        }
        async void LaunchChatGPT() {
            var source=chatgptCancel;if(source==null)return;var token=source.Token;
            overview.AppNotice="Запускаем ChatGPT…";overview.Invalidate();
            try {
                if(!Value.Array(config["processes"]).Select(Convert.ToString).Any(x=>String.Equals(x,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Добавьте ChatGPT.exe в приложения моста или отключите его автозапуск.");
                var launch=ChatGPTLauncher.LaunchAsync(token);
                if(await Task.WhenAny(launch,Task.Delay(20000,token))!=launch) {
                    source.Cancel();throw new TimeoutException("Windows не ответила на запрос запуска ChatGPT. Откройте его вручную.");
                }
                string result=await launch;token.ThrowIfCancellationRequested();
                DesktopLog("INFO "+result);
                if(result!=ChatGPTLauncher.AlreadyRunning) {
                    for(int i=0;i<30&&!ChatGPTLauncher.IsRunning();i++)await Task.Delay(500,token);
                    result=ChatGPTLauncher.IsRunning()?"ChatGPT запущен.":"ChatGPT не появился. Откройте его вручную; мост работает.";
                }
                if(!IsDisposed&&!token.IsCancellationRequested){overview.AppNotice=result;DesktopLog((result.StartsWith("ChatGPT не появился",StringComparison.Ordinal)?"WARNING ":"INFO ")+result);UpdateApps();overview.Invalidate();}
            } catch(OperationCanceledException) { }
            catch(Exception e) {
                if(!IsDisposed&&!token.IsCancellationRequested){overview.AppNotice="ChatGPT не запустился — подробности в журнале.";DesktopLog("WARNING ChatGPT: "+e.Message);overview.Invalidate();}
                else if(e is TimeoutException&&!IsDisposed){overview.AppNotice=e.Message;DesktopLog("WARNING ChatGPT: "+e.Message);overview.Invalidate();}
            }
        }
        void StartChild(ProcessStartInfo info) {
            child=Process.Start(info);childOutput=child.StandardOutput.ReadToEndAsync();childError=child.StandardError.ReadToEndAsync();
            DesktopLog("INFO Backend started, PID "+child.Id);
        }
        async Task<bool> StopBackend(bool forExit) {
            CancelChatGPT();overview.AppNotice="";
            busy=true; stopping=true; state="stopping";overview.State=state;connect.Text="Остановка…";connect.Enabled=false;overview.Invalidate();
            try {
                using(var stop=EventWaitHandle.OpenExisting(StopEvent,System.Security.AccessControl.EventWaitHandleRights.Modify))stop.Set();
                for(int i=0;i<80;i++) {if(!IsBackendRunning()){busy=false;stopping=false;actionError="";if(child!=null){child.Dispose();child=null;}return true;} await Task.Delay(500);}
                actionError="Мост ещё завершает работу. Повторите отключение через несколько секунд.";
            } catch(Exception e){actionError="Не удалось остановить мост: "+e.Message;}
            busy=false;stopping=false;RefreshState(); ShowPage("logs");statusNotice.Text=actionError;return false;
        }
        async Task SaveSettings() {
            if(busy||IsBackendRunning())return;
            saving=true;save.Enabled=false;settingsNotice.Text="Сохраняем…";
            try {
                var payload=SettingsPayload();
                var result=await Command("--save-settings",json.Serialize(payload));
                if(result.Code!=0)throw new Exception(result.Output);
                LoadSettings();probeOK=false;actionError="";settingsFeedback="Настройки сохранены.";settingsNotice.Text=settingsFeedback;settingsNotice.ForeColor=Theme.Green;
            } catch(Exception e){settingsFeedback=e.Message;settingsNotice.Text=settingsFeedback;settingsNotice.ForeColor=Theme.Amber;}
            finally{saving=false;save.Enabled=true;}
        }
        Dictionary<string,object> SettingsPayload() {
            return new Dictionary<string,object> { {"gateway_ipv4",server.Text.Trim()}, {"block_quic",quic.Checked}, {"launch_chatgpt",launchChatGPT.Checked},
                {"processes",processes.Lines.Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray()},
                {"domains",domains.Lines.Select(x=>x.Split(new[]{'#'})[0].Trim()).Where(x=>x.Length>0).ToArray()} };
        }
        bool RequireGateway() {
            if(!String.IsNullOrWhiteSpace(Value.Str(config,"gateway_ipv4")))return true;
            settingsFeedback="Укажите публичный IPv4 своего сервера и нажмите «Сохранить».";
            settingsNotice.ForeColor=Theme.Amber;
            settingsNotice.Text=settingsFeedback;
            ShowPage("settings");server.Focus();return false;
        }
        async Task Probe() {
            if(!RequireGateway())return;
            if(probeTask!=null&&!probeTask.IsCompleted)return;
            diagnostic.Enabled=false;diagnostic.Text="Проверяем…";diagnosticOutput.Text="Проверка TLS-соединения с сервером…";
            try { probeTask=Command("--diagnose",null,20000);var result=await probeTask;probeOK=result.Code==0;probeDetails=result.Output;
                diagnosticOutput.Text=probeOK?"Сервер доступен. TLS-сертификат chatgpt.com проверен.":"Сервер недоступен. Подробности проверки — ниже.";
                diagnosticOutput.ForeColor=probeOK?Theme.Green:Theme.Amber;
                if(!probeOK) {logBox.Text=result.Output+Environment.NewLine+Environment.NewLine+ReadLog();statusNotice.Text="Проверка сервера завершилась ошибкой.";}
            } catch(Exception e){probeOK=false;diagnosticOutput.Text=e.Message;diagnosticOutput.ForeColor=Theme.Amber;}
            finally{diagnostic.Enabled=true;diagnostic.Text="Проверить сервер";overview.ServerStatus=probeOK?"TLS до сервера работает":"Сервер не проверен";overview.Invalidate();}
        }
        string ReadLog() {
            string desktop="";
            try{string path=Path.Combine(root,"logs","desktop.log");if(File.Exists(path))desktop=ReadShared(path)+Environment.NewLine;}catch{}
            return desktop+ReadEngineLog();
        }
        string ReadEngineLog() {
            try {
                string path=Path.Combine(root,"logs","bridge.log"); using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                    bool truncated=stream.Length>96000; if(truncated)stream.Seek(-96000,SeekOrigin.End);
                    using(var reader=new StreamReader(stream,Encoding.UTF8,true)){ if(truncated)reader.ReadLine(); return reader.ReadToEnd(); }
                }
            }catch(FileNotFoundException){return "Журнал пока пуст. Включите мост, чтобы появились события.";}catch(DirectoryNotFoundException){return "Журнал пока пуст. Включите мост, чтобы появились события.";}catch(Exception e){return "Не удалось прочитать журнал: "+e.Message;}
        }
        void RefreshLog() {
            string text=(probeDetails.Length>0?probeDetails+Environment.NewLine+Environment.NewLine:"")+ReadLog();if(showErrorsOnly)text=String.Join(Environment.NewLine,text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Contains("WARNING")||x.Contains("ERROR")).ToArray());
            if(text.Length==0)text="Ошибок подключения в последних событиях нет.";
            if(logBox.Text!=text) {bool bottom=logBox.SelectionStart+logBox.SelectionLength>=logBox.Text.Length-2;logBox.Text=text;if(bottom){logBox.SelectionStart=logBox.Text.Length;logBox.ScrollToCaret();}}
            statusNotice.Text=actionError.Length>0?actionError:(overview.Errors>0||overview.Resets>0?String.Format("Ошибки подключения: {0}   ·   Сбросы после подключения: {1}",overview.Errors,overview.Resets):"");
        }
        void SetupTray() {
            tray=new NotifyIcon {Icon=iconOff??SystemIcons.Application,Text="SmartDNS App Bridge",Visible=true};
            var menu=new ContextMenuStrip {BackColor=Theme.Card,ForeColor=Theme.Text,ShowImageMargin=false};
            menu.Items.Add("Открыть",null,delegate {Restore();});
            menu.Items.Add("Включить / отключить",null,async delegate {Restore();await Toggle();});
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Выход",null,async delegate {await ExitApp();});
            tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate {Restore();};
        }
        void Restore() {Show();WindowState=FormWindowState.Normal;Activate();}
        void OnClosing(object sender,FormClosingEventArgs e) {if(preview||exiting||e.CloseReason==CloseReason.WindowsShutDown)return;e.Cancel=true;Hide();}
        async Task ExitApp() {
            if(saving||busy||startupBusy){Restore();return;}
            if(IsBackendRunning()) {Restore();if(!await StopBackend(true))return;}
            CancelChatGPT();exiting=true;Close();
        }
        void CapturePreview() {
            if(actionError.Length>0)throw new InvalidOperationException("Settings regression: "+actionError);
            if(processes.Text.Length==0||domains.Text.Length==0)throw new InvalidOperationException("Settings fields did not load");
            // Exercise input/accessibility without calling any bridge action.
            using(var button=new SoftButton {Text="Test",Location=new Point(-500,-500),Size=new Size(80,32),TabStop=false}) {
                Controls.Add(button);int clicks=0;button.Click+=delegate{clicks++;};
                button.PerformClick();button.Enabled=false;button.PerformClick();button.Enabled=true;
                var keyDown=typeof(SoftButton).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic);
                var keyUp=typeof(SoftButton).GetMethod("OnKeyUp",BindingFlags.Instance|BindingFlags.NonPublic);
                keyDown.Invoke(button,new object[]{new KeyEventArgs(Keys.Space)});keyUp.Invoke(button,new object[]{new KeyEventArgs(Keys.Space)});
                keyDown.Invoke(button,new object[]{new KeyEventArgs(Keys.Enter)});button.AccessibilityObject.DoDefaultAction();
                if(clicks!=4)throw new InvalidOperationException("Button input regression: "+clicks);
                Controls.Remove(button);
            }
            timer.Stop();overview.State="running";state="running";overview.Gateway="203.0.113.42";overview.ServerStatus="TLS до сервера работает";
            overview.Active=8;overview.ViaServer=126;overview.Direct=41;overview.Apps=new Dictionary<string,int>{{"ChatGPT.exe",5},{"codex.exe",1}};
            overview.Recent=new List<Dictionary<string,object>> {new Dictionary<string,object>{{"host","chatgpt.com"},{"route","GATEWAY"},{"result","ok"},{"time",1792080000}},new Dictionary<string,object>{{"host","auth.openai.com"},{"route","GATEWAY"},{"result","ok"},{"time",1792079997}}};
            connect.Text="Отключить";connect.Primary=false;footer.Text="zapret обнаружен   ·   Закрытие окна сворачивает приложение в трей";
            UpdateSettingsState(true);
            Directory.CreateDirectory(previewDir);ShowPage("home");Render("AppBridge-dashboard.png");
            server.Text="203.0.113.42";ShowPage("settings");Render("AppBridge-settings.png");
            ShowPage("logs");diagnosticOutput.Text="Сервер доступен. TLS-сертификат chatgpt.com проверен.";diagnosticOutput.ForeColor=Theme.Green;
            logBox.Text="2026-10-16 03:42:01 INFO READY v0.1.8\r\n2026-10-16 03:42:03 INFO GATEWAY | host=chatgpt.com\r\n2026-10-16 03:42:04 INFO GATEWAY | host=auth.openai.com\r\n2026-10-16 03:42:05 INFO DIRECT | host=example.com";
            Render("AppBridge-journal.png");exiting=true;Close();
        }
        void Render(string name) {overview.Refresh();Invalidate(true);Update();Application.DoEvents();using(var bitmap=new Bitmap(Width,Height)) {using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(PointToScreen(Point.Empty),Point.Empty,Size);bitmap.Save(Path.Combine(previewDir,name),System.Drawing.Imaging.ImageFormat.Png);}}

    }
    static class Program {
        static bool IsAdministrator() {
            using(var identity=WindowsIdentity.GetCurrent())return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        [STAThread] public static int Main(string[] args) {
            bool preview=args.Length==2&&args[0]=="--preview";
            if(!preview&&Environment.OSVersion.Platform!=PlatformID.Win32NT){Console.Error.WriteLine("Windows x64 required.");return 1;}
            Mutex single=null;
            try {
                if(!preview&&!IsAdministrator()) {
                    if(args.Contains("--elevated"))throw new InvalidOperationException("Windows не предоставила права администратора. Для запуска WinDivert нужны повышенные права.");
                    try {
                        using(var elevated=Process.Start(new ProcessStartInfo(Application.ExecutablePath,args.Contains("--autostart")?"--elevated --autostart":"--elevated") {
                            UseShellExecute=true,Verb="runas",WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory})){}
                        return 0;
                    } catch(System.ComponentModel.Win32Exception e) {
                        if(e.NativeErrorCode!=1223)throw;
                        MessageBox.Show("Запуск отменён. App Bridge нужны права администратора для работы WinDivert.","SmartDNS App Bridge",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        return 1;
                    }
                }
                if(!preview) {bool created;single=new Mutex(false,@"Global\SmartDNS.AppBridge.Desktop.v01",out created);if(!created){if(args.Contains("--autostart"))return 0;MessageBox.Show("App Bridge уже открыт. Найдите значок в трее.","SmartDNS App Bridge",MessageBoxButtons.OK,MessageBoxIcon.Information);return 0;}}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AppForm(preview,preview?args[1]:null,args.Contains("--autostart")));return 0;
            } catch(Exception e){if(preview){Console.Error.WriteLine(e);return 1;}MessageBox.Show("Не удалось открыть App Bridge.\n\n"+e.Message,"SmartDNS App Bridge",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
            finally{if(single!=null)single.Dispose();}
        }
    }
}
